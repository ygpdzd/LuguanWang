using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TantrumsOverlay.Data;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using TantrumsOverlay.Diag;

namespace TantrumsOverlay.Art
{
    /// <summary>
    /// Turns a card id into a small, frozen bitmap, off the UI thread.
    ///
    /// Three rules, learned the hard way in the old toolkit, are what this class is:
    ///
    ///   never decode on the UI thread — a 300px WebP takes 5–20ms, and a screen of them is a
    ///   visibly stalled scroll. Decoding runs on the thread pool behind a 4-slot gate, so a fast
    ///   scroll queues work instead of freezing.
    ///   decode at the size it will be drawn — the source files are full-size (one is 65MB); a
    ///   downscale in the decoder is far cheaper than downscaling four hundred of them in WPF's
    ///   layout pass, and it is what keeps the cache small enough to be worth having.
    ///   an LRU, not a dictionary — decoding is idempotent, so the only decision is what to forget.
    ///   Bounded at 72 tiles the cache sits under 30MB and a tab switch never re-decodes the screen
    ///   the user just left.
    ///
    /// WPF has no WebP decoder of its own, hence ImageSharp — the one dependency in this project.
    /// </summary>
    internal sealed class ArtLoader
    {
        /// <summary>Where a Chinese render fetched from the site is kept — one file per card, so the
        /// second visit is a disk read like any other card.</summary>
        private const string SiteBase = "https://hsbg.cards";

        /// <summary>The frameless original-art pool, keyed by the card's external id — the source
        /// the list view's thumbs prefer over cropping the framed render.</summary>
        private const string OrigArtBase = "https://art.hearthstonejson.com/v1/orig";

        /// <summary>An LRU, not a dictionary — decoding is idempotent, so the only decision is what
        /// to forget. Bounded at 96 tiles the cache sits under 40MB; the extra two dozen over one
        /// screen's worth are for the golden preview, which must not evict the wall it floats over.</summary>
        private const int CacheCap = 96;
        private static readonly int GateSlots = Math.Clamp(Environment.ProcessorCount / 2, 2, 6);
        private const long MaxFileBytes = 12L * 1024 * 1024;   // one card in the set is 65MB; skip it

        private readonly string _root;
        private readonly string _fetched;
        private readonly string _origDir;
        private readonly bool _offline;
        private static readonly HttpClient Http = CreateHttp();
        private readonly HashSet<int> _unfetchable = new HashSet<int>();
        private readonly HashSet<int> _fetching = new HashSet<int>();
        private readonly Dictionary<int, (string Path, bool Chinese)> _paths =
            new Dictionary<int, (string Path, bool Chinese)>();
        private readonly Dictionary<int, string> _goldPaths = new Dictionary<int, string>();
        private readonly HashSet<int> _goldFetching = new HashSet<int>();
        private readonly HashSet<int> _goldUnfetchable = new HashSet<int>();
        private readonly Dictionary<int, string> _origPaths = new Dictionary<int, string>();
        private readonly HashSet<int> _origUnfetchable = new HashSet<int>();
        private readonly HashSet<int> _origFetching = new HashSet<int>();
        private int _origFailed;
        private readonly Dictionary<string, BitmapSource> _cache = new Dictionary<string, BitmapSource>();
        private readonly LinkedList<string> _lru = new LinkedList<string>();
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(GateSlots);
        private readonly object _lock = new object();
        private int _failed;

        // Warm-up keeps its own, smaller gates: eight downloads in flight so the network wait is
        // paid once, but only two decodes so it never competes with the tiles on screen or spikes
        // the CPU. Queued ids stop repeated rebuilds (typing, resizing) from starting the same job.
        private readonly SemaphoreSlim _warmNet = new SemaphoreSlim(8);
        private readonly SemaphoreSlim _warmCpu = new SemaphoreSlim(2);
        private readonly HashSet<int> _warmQueued = new HashSet<int>();
        private readonly ConcurrentDictionary<string, SixLabors.ImageSharp.Rectangle> _painted =
            new ConcurrentDictionary<string, SixLabors.ImageSharp.Rectangle>();
        private const int MaxWarmPerCall = 120;

        public ArtLoader(string root, string fetched = null, bool offline = false)
        {
            _root = root;
            _fetched = fetched;
            _offline = offline || string.IsNullOrEmpty(fetched);

            // The frameless originals live beside the fetched renders, one file per card, so a
            // thumb never waits on the network twice for the same picture.
            _origDir = !string.IsNullOrEmpty(_fetched)
                ? Path.Combine(Path.GetDirectoryName(_fetched), "art-orig")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "TantrumsOverlay", "art-orig");
            try { if (!_offline) Directory.CreateDirectory(_origDir); } catch { }

            try { if (!_offline) Directory.CreateDirectory(_fetched); } catch { }
            Log.Write("art root: " + (string.IsNullOrEmpty(root) ? "(none)" : root)
                + (_offline ? " (offline)" : "; fetching Chinese renders into " + _fetched));
        }

        private static HttpClient CreateHttp()
        {
            // Twelve connections to the one host: the warm-up fetches eight originals at once and
            // a default-sized pool would quietly serialise them again. A short connect timeout and
            // pooled-connection lifetime keep a stalled host from pinning the whole batch.
            var handler = new SocketsHttpHandler
            {
                MaxConnectionsPerServer = 12,
                ConnectTimeout = TimeSpan.FromSeconds(4),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(7) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TantrumsOverlay/0.9");
            return client;
        }

        private int _decodes;

        /// <summary>Decodes performed so far — logged, so "it feels slow" has a number. Interlocked
        /// because it is written on decoder threads and read on the UI thread; a plain int read was
        /// measurably stale.</summary>
        public int Decodes => Volatile.Read(ref _decodes);

        public int CachedCount
        {
            get { lock (_lock) return _cache.Count; }
        }

        public bool HasRoot => !string.IsNullOrEmpty(_root) && Directory.Exists(_root);

        /// <summary>Null when the card has no art on disk and none could be fetched — the tile then
        /// draws its own paper.</summary>
        public Task<BitmapSource> GetAsync(Card card, int pixelWidth, CancellationToken cancel) =>
            GetCoreAsync(card, pixelWidth, false, cancel);

        /// <summary>
        /// The golden render, for the hover preview beside a tile. The pack has one for 689 of the
        /// 1496 pictures — every buddy, almost every shop minion, most of the echoes — and none at
        /// all for the spell families. Null is a normal answer: the panel then shows no preview
        /// rather than a second copy of the same picture under a golden label.
        /// </summary>
        public Task<BitmapSource> GetGoldenAsync(Card card, int pixelWidth, CancellationToken cancel) =>
            GetCoreAsync(card, pixelWidth, true, cancel);

        /// <summary>Whether the pack carries a golden render for this card — the hover preview
        /// asks before it promises a 金色 pane. Uses the same cached path probe the golden decode
        /// does, so the answer never disagrees with what GetGoldenAsync returns.</summary>
        public bool HasGolden(Card card) => GoldenPathOf(card) != null;

        /// <summary>
        /// The inner art of the card — the illustration only, no frame, no printed text — for the
        /// list view's thumbnails. The frameless texture comes from the HearthstoneJSON original
        /// art pool, keyed by external id; when that has nothing for a card the full render is
        /// cropped to its art window instead, so every thumb shows a picture either way.
        /// </summary>
        public Task<BitmapSource> GetArtAsync(Card card, int pixelWidth, CancellationToken cancel) =>
            GetCoreAsync(card, pixelWidth, false, cancel, cropArt: true);

        /// <summary>
        /// Prepares every picture a wall is about to show before its tiles ask for one: missing
        /// frameless originals are downloaded eight at a time and decoded at the wall's size into
        /// the LRU on a separate two-slot gate. A tile's Load() then hits the cache instead of
        /// waiting on the network — the difference between a wall that fills in as the pointer
        /// moves and one that is already there when the codex opens.
        ///
        /// <para>Bounded so it stays cheap: at most 120 cards per call, eight downloads and two
        /// decodes in flight, each card queued once, nothing re-fetched once it is on disk. The
        /// panel calls it on every rebuild, including while the codex is folded away behind the
        /// HUD pill, so the pictures are usually local before the first hover.</para>
        /// </summary>
        public void WarmAsync(IEnumerable<Card> cards, int pixelWidth)
        {
            if (_offline || cards == null) return;

            var queue = new List<Card>();
            lock (_lock)
            {
                foreach (var card in cards)
                {
                    if (card == null || string.IsNullOrEmpty(card.ExternalId)) continue;
                    if (_origPaths.TryGetValue(card.Id, out var known) && known != null) continue;
                    if (_origUnfetchable.Contains(card.Id) || !_warmQueued.Add(card.Id)) continue;
                    queue.Add(card);
                    if (queue.Count >= MaxWarmPerCall) break;
                }
            }
            if (queue.Count == 0) return;
            Diag.Log.Write("art warm: " + queue.Count + " originals queued, " + _warmQueued.Count + " in flight");

            _ = Task.Run(async () =>
            {
                try
                {
                    var jobs = new List<Task>(queue.Count);
                    foreach (var card in queue) jobs.Add(WarmOneAsync(card, pixelWidth));
                    await Task.WhenAll(jobs).ConfigureAwait(false);
                }
                catch { }
                finally
                {
                    lock (_lock) foreach (var card in queue) _warmQueued.Remove(card.Id);
                }
            });
        }

        private async Task WarmOneAsync(Card card, int pixelWidth)
        {
            await _warmNet.WaitAsync().ConfigureAwait(false);
            try
            {
                // The same pipeline a tile uses, so the cache key is identical and the warm-up's
                // decode is the one the tile will find. `warm` only redirects the decode gate.
                await GetCoreAsync(card, pixelWidth, false, CancellationToken.None,
                    cropArt: true, warm: true).ConfigureAwait(false);
            }
            catch (Exception) { }
            finally { _warmNet.Release(); }
        }

        private async Task<BitmapSource> GetCoreAsync(Card card, int pixelWidth, bool golden, CancellationToken cancel,
            bool cropArt = false, bool warm = false)
        {
            int id = card.Id;
            // Quantised to 32px: layout hands out widths like 301.6 and 302.0 for the same screen,
            // and without this each rebuild decodes the whole wall a second time under a new key.
            int width = Math.Clamp((int)(Math.Ceiling(pixelWidth / 32.0) * 32), 64, 640);

            string path;
            bool cropped = false, origArt = false;
            if (golden)
            {
                path = GoldenPathOf(card);
                if (path == null) return null;
                // Only the pack's English golden on disk? Ask for the Chinese one in the back­
                // ground; this decode still shows the English print rather than an empty pane.
                string zh = Path.Combine(_fetched, card.Id + "_full_g.webp");
                if (!string.Equals(path, zh, StringComparison.OrdinalIgnoreCase) &&
                    !_goldUnfetchable.Contains(card.Id) && File.Exists(zh) == false)
                    _ = FetchGoldenAsync(card);
            }
            else if (cropArt)
            {
                // Frameless original first: the illustration texture, exactly as the game drew it.
                path = OrigPathOf(card);
                if (path == null && !_offline && !string.IsNullOrEmpty(card.ExternalId))
                    path = await FetchOrigAsync(card, cancel).ConfigureAwait(false);
                if (path != null)
                {
                    // A frameless original is already the illustration: no card frame to crop
                    // away. Without this, Decode would apply ArtWindow to the 512x512 painting
                    // and keep only the middle third of it — which looked like a different,
                    // "half" picture in the oval.
                    origArt = true;
                }
                else
                {
                    // No original for this card: fall back to cropping the art window out of the
                    // framed render, so the thumb still shows a picture.
                    cropped = true;
                    path = PathOf(card, out bool chinese);
                    if (!chinese) _ = FetchAsync(card, CancellationToken.None);
                }
            }
            else
            {
                // English art on disk is a fallback, not the answer: what is on disk is drawn now,
                // and the Chinese render is fetched in the background — waiting for it would leave
                // the first visit to a set as a wall of empty paper for as long as the site takes.
                // When it lands, Fetched tells the panel to swap the picture in place.
                path = PathOf(card, out bool chinese);
                if (!chinese) _ = FetchAsync(card, CancellationToken.None);
            }
            if (path == null) return null;

            // The key comes from the file actually chosen, not from what happened to be on disk
            // when the request started. Resolving the path first means a warm-up job and the tile
            // it serves always share one cache entry, and a tile that swaps from the framed
            // fallback to the original never keeps decoding under the fallback's key.
            // "g" separates the golden render; "a"/"ao" separate cropped art from the original.
            string key = id + (golden ? "g@" : cropArt ? (origArt ? "ao@" : "a@") : "@") + width;

            lock (_lock)
            {
                if (_cache.TryGetValue(key, out var hit))
                {
                    _lru.Remove(key);
                    _lru.AddFirst(key);   // most recently used at the head
                    return hit;
                }
            }

            // Warm-up decodes on its own two-slot gate: it must never contend with the tiles the
            // user is looking at, and eight parallel ImageSharp decodes would spike the CPU.
            SemaphoreSlim gate = warm ? _warmCpu : _gate;
            await gate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                if (cancel.IsCancellationRequested) return null;

                // Decode off the UI thread and off the caller's context: this is pure CPU work over
                // bytes, and it is the only part of the pipeline that can take milliseconds.
                var bitmap = await Task.Run(() => Decode(path, width, cropped, origArt), cancel).ConfigureAwait(false);
                if (bitmap == null) return null;

                lock (_lock)
                {
                    if (_cache.TryGetValue(key, out var raced)) return raced;   // someone else finished first

                    _cache[key] = bitmap;
                    _lru.AddFirst(key);
                    while (_lru.Count > CacheCap)
                    {
                        var oldest = _lru.Last.Value;
                        _lru.RemoveLast();
                        _cache.Remove(oldest);
                    }
                }
                return bitmap;
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>
        /// The file for a card already on disk, in preference order: the fetched Chinese render, the
        /// cache's Chinese render, the English pack. Resolved once per card and remembered — a stat
        /// per tile per scroll is a surprising amount of filesystem traffic.
        ///
        /// <para>The pack's <c>_full_g</c> pictures are not in this list: they are the golden
        /// renders, and only 689 cards have one, so using it as a fallback could never help (a card
        /// with no plain file has no golden one either) and would sometimes put gold on the wall as
        /// if it were the normal card. <see cref="GoldenPathOf"/> is where they belong.</para>
        /// </summary>
        /// <param name="chinese">Whether the file found is a Chinese render. English art is a
        /// fallback: the caller then tries to fetch the Chinese one before using it.</param>
        private string PathOf(Card card, out bool chinese)
        {
            int id = card.Id;
            lock (_lock)
            {
                if (_paths.TryGetValue(id, out var known))
                {
                    chinese = known.Chinese;
                    return known.Path;
                }
            }

            var candidates = new List<(string Path, bool Chinese)>();
            // The downloaded renders are read even when the session is offline: offline means "do not
            // fetch", not "forget what was fetched" — the old order made every offline run fall back
            // to the English pack for cards it had already downloaded in Chinese.
            if (!string.IsNullOrEmpty(_fetched)) candidates.Add((Path.Combine(_fetched, id + "_full.webp"), true));
            if (HasRoot)
            {
                candidates.Add((Path.Combine(_root, "locales", "zh-cn", id + "_full.webp"), true));
                candidates.Add((Path.Combine(_root, id + "_full.webp"), false));
            }

            string found = null;
            chinese = false;
            foreach (var candidate in candidates)
            {
                try
                {
                    var info = new FileInfo(candidate.Path);
                    if (info.Exists && info.Length <= MaxFileBytes && info.Length > 0)
                    {
                        found = candidate.Path;
                        chinese = candidate.Chinese;
                        break;
                    }
                }
                catch { }
            }

            lock (_lock) _paths[id] = (found, chinese);
            return found;
        }

        /// <summary>
        /// The golden picture for a card, or null when the pack has none. Resolved once and
        /// remembered, like <see cref="PathOf"/>: a hover that probes the filesystem again on every
        /// pass of the mouse would be a surprising amount of IO for a preview.
        /// </summary>
        private string GoldenPathOf(Card card)
        {
            lock (_lock)
            {
                if (_goldPaths.TryGetValue(card.Id, out var known)) return known;
            }

            string found = null;
            // A fetched Chinese golden render wins: the pack's _full_g files are English prints,
            // and the preview's 金色 pane should read like the game the player is running.
            try
            {
                string fetched = Path.Combine(_fetched, card.Id + "_full_g.webp");
                var zh = new FileInfo(fetched);
                if (zh.Exists && zh.Length > 0 && zh.Length <= MaxFileBytes) found = fetched;
            }
            catch { }

            if (found == null && HasRoot)
            {
                try
                {
                    string candidate = Path.Combine(_root, card.Id + "_full_g.webp");
                    var info = new FileInfo(candidate);
                    if (info.Exists && info.Length > 0 && info.Length <= MaxFileBytes) found = candidate;
                }
                catch { }
            }

            lock (_lock) _goldPaths[card.Id] = found;
            return found;
        }

        /// <summary>
        /// Fetches every Chinese golden render the pack lacks, six at a time, before anyone asks:
        /// the pack's <c>_full_g</c> prints are English, and a hover that must trigger the fetch
        /// itself shows English first and stays English until the next hover. Warmed at startup,
        /// the whole set is Chinese on disk within a few minutes and every later hover hits it.
        /// </summary>
        public void WarmGoldensAsync(IEnumerable<Card> cards)
        {
            if (_offline) return;

            var queue = new List<Card>();
            foreach (var card in cards)
            {
                if (card == null || string.IsNullOrEmpty(card.ImageGold)) continue;
                lock (_lock) if (_goldUnfetchable.Contains(card.Id)) continue;
                try
                {
                    if (File.Exists(Path.Combine(_fetched, card.Id + "_full_g.webp"))) continue;
                }
                catch { }
                queue.Add(card);
            }
            if (queue.Count == 0) return;
            Log.Write("gold warm: " + queue.Count + " chinese golden renders queued");

            _ = Task.Run(async () =>
            {
                var gate = new SemaphoreSlim(6, 6);
                foreach (var card in queue)
                {
                    await gate.WaitAsync().ConfigureAwait(false);
                    _ = FetchGoldenAsync(card).ContinueWith(_ => gate.Release());
                }
            });
        }

        /// <summary>
        /// Fetches the Chinese golden render the pack lacks. Fired in the background the first
        /// time a hover falls back to the English golden file; when it lands the cached key is
        /// dropped and the next hover shows the Chinese print.
        /// </summary>
        private async Task FetchGoldenAsync(Card card)
        {
            if (_offline || string.IsNullOrEmpty(card.ImageGold)) return;

            lock (_lock)
            {
                if (_goldUnfetchable.Contains(card.Id) || !_goldFetching.Add(card.Id)) return;
            }

            string target = Path.Combine(_fetched, card.Id + "_full_g.webp");
            string temp = target + ".part";
            try
            {
                using (var response = await Http.GetAsync(SiteBase + card.ImageGold,
                    HttpCompletionOption.ResponseHeadersRead, CancellationToken.None).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException(response.StatusCode.ToString());

                    byte[] bytes = await response.Content.ReadAsByteArrayAsync(CancellationToken.None).ConfigureAwait(false);
                    if (bytes == null || bytes.Length < 512) throw new InvalidOperationException("short body");

                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                }

                Interlocked.Increment(ref _fetches);
                lock (_lock)
                {
                    _goldPaths[card.Id] = target;
                    // The English golden is in the LRU under g@ keys: drop every size, or the next
                    // hover would be handed the old picture and never see the Chinese one.
                    var stale = _lru.Where(k => k.StartsWith(card.Id + "g@", StringComparison.Ordinal)).ToList();
                    foreach (var key in stale)
                    {
                        _lru.Remove(key);
                        _cache.Remove(key);
                    }
                }
                try { Fetched?.Invoke(card.Id); } catch { }
            }
            catch (Exception ex)
            {
                // A timeout or a dead connection is a "try again later", not a "never": only a
                // real 404 bans the card, or one slow fetch would sentence it to English forever.
                bool notFound = ex is InvalidOperationException ioe && ioe.Message.Contains("NotFound");
                if (notFound)
                    lock (_lock) _goldUnfetchable.Add(card.Id);
                else if (Interlocked.Increment(ref _fetchFailed) <= 3)
                    Log.Write("gold fetch failed " + card.Id + ": " + ex.Message);
                try { File.Delete(temp); } catch { }
            }
            finally
            {
                lock (_lock) _goldFetching.Remove(card.Id);
            }
        }

        /// <summary>
        /// Fetches the Chinese render the cache does not have. The snapshot already carries the
        /// site's path for it, so this is one GET and one file write; a card that fails is remembered
        /// as unfetchable and falls back to whatever English art is on disk, which is what the wall
        /// showed before this existed.
        /// </summary>
        private async Task<string> FetchAsync(Card card, CancellationToken cancel)
        {
            if (_offline || string.IsNullOrEmpty(card.Image)) return null;

            lock (_lock)
            {
                if (_unfetchable.Contains(card.Id) || !_fetching.Add(card.Id)) return null;
            }

            try
            {
                return await FetchCoreAsync(card, cancel).ConfigureAwait(false);
            }
            finally
            {
                lock (_lock) _fetching.Remove(card.Id);
            }
        }

        private async Task<string> FetchCoreAsync(Card card, CancellationToken cancel)
        {

            string target = Path.Combine(_fetched, card.Id + "_full.webp");
            string temp = target + ".part";
            try
            {
                using (var response = await Http.GetAsync(SiteBase + card.Image,
                    HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException(response.StatusCode.ToString());

                    byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
                    if (bytes == null || bytes.Length < 512) throw new InvalidOperationException("short body");

                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                }

                Interlocked.Increment(ref _fetches);
                lock (_lock)
                {
                    _paths[card.Id] = (target, true);
                    // The English render is already in the LRU under the same key, so a tile asking
                    // again would be handed the old picture and never update. Drop every size of it.
                    var stale = _lru.Where(k => k.StartsWith(card.Id + "@", StringComparison.Ordinal)).ToList();
                    foreach (var key in stale)
                    {
                        _lru.Remove(key);
                        _cache.Remove(key);
                    }
                }
                try { Fetched?.Invoke(card.Id); } catch { }
                return target;
            }
            catch (OperationCanceledException)
            {
                return null;   // scrolling away is not a failure; try again when it comes back
            }
            catch (Exception ex)
            {
                if (Interlocked.Increment(ref _fetchFailed) <= 3) Log.Write("art fetch failed " + card.Id + ": " + ex.Message);
                lock (_lock) _unfetchable.Add(card.Id);
                try { File.Delete(temp); } catch { }
                return null;
            }
        }

        private int _fetches;
        private int _fetchFailed;

        /// <summary>Renders downloaded from the site this run — logged with the decode count.</summary>
        public int Fetches => Volatile.Read(ref _fetches);

        /// <summary>Raised on a pool thread when a card's Chinese render has been written to disk.
        /// The panel listens so a tile showing the English fallback can swap in place, without
        /// waiting for the next rebuild.</summary>
        public event Action<int> Fetched;

        /// <summary>The illustration window on a 512×672 full render, as fractions of the image:
        /// the frame and the printed text around it are the part a list thumbnail must not carry.</summary>
        private static readonly SixLabors.ImageSharp.Rectangle ArtWindow =
            new SixLabors.ImageSharp.Rectangle(28, 40, 456, 340);

        /// <summary>
        /// The frameless original-art file for a card, or null when nothing is cached. Resolved
        /// once per card and remembered, like <see cref="PathOf"/> — a screen of thumbs probing the
        /// filesystem again on every pump pass would be a surprising amount of IO.
        /// </summary>
        private string OrigPathOf(Card card)
        {
            lock (_lock)
            {
                if (_origPaths.TryGetValue(card.Id, out var known)) return known;
            }

            string found = null;
            try
            {
                string candidate = Path.Combine(_origDir, card.Id + "_orig.png");
                var info = new FileInfo(candidate);
                if (info.Exists && info.Length > 0 && info.Length <= MaxFileBytes) found = candidate;
            }
            catch { }

            lock (_lock) _origPaths[card.Id] = found;
            return found;
        }

        /// <summary>
        /// Fetches the frameless original from the HearthstoneJSON art pool by external id. A card
        /// the pool has no art for is remembered as unfetchable, and the thumb falls back to the
        /// cropped render — one 404 per card ever, not one per scroll.
        /// </summary>
        private async Task<string> FetchOrigAsync(Card card, CancellationToken cancel)
        {
            lock (_lock)
            {
                if (_origUnfetchable.Contains(card.Id) || !_origFetching.Add(card.Id)) return null;
            }

            string temp = null;
            try
            {
                string target = Path.Combine(_origDir, card.Id + "_orig.png");
                temp = target + ".part";
                using (var response = await Http.GetAsync(OrigArtBase + "/" + card.ExternalId + ".png",
                    HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException(response.StatusCode.ToString());

                    byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
                    if (bytes == null || bytes.Length < 512) throw new InvalidOperationException("short body");
                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                }

                lock (_lock) _origPaths[card.Id] = target;
                try { Fetched?.Invoke(card.Id); } catch { }
                return target;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                if (Interlocked.Increment(ref _origFailed) <= 3) Log.Write("orig art fetch failed " + card.Id + ": " + ex.Message);
                lock (_lock)
                {
                    _origUnfetchable.Add(card.Id);
                    _origPaths[card.Id] = null;
                }
                try { if (temp != null) File.Delete(temp); } catch { }
                return null;
            }
            finally
            {
                lock (_lock) _origFetching.Remove(card.Id);
            }
        }

        /// <summary>
        /// The bounding box of the actual painting inside a letterboxed original: the first/last
        /// row and column that carry a painted pixel — anything opaque enough to see and not
        /// pure white. A painting that bleeds to the canvas edge trims to nothing and the file
        /// is used as it is.
        /// </summary>
        private static SixLabors.ImageSharp.Rectangle PaintedBounds(Image<Rgba32> image)
        {
            int minx = image.Width, maxx = -1, miny = image.Height, maxy = -1;
            bool Bar(Rgba32 p) => p.A < 32 || (p.R > 248 && p.G > 248 && p.B > 248);
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                {
                    var row = rows.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        if (Bar(row[x])) continue;
                        if (x < minx) minx = x;
                        if (x > maxx) maxx = x;
                        if (y < miny) miny = y;
                        if (y > maxy) maxy = y;
                    }
                }
            });
            if (maxx < minx || maxy < miny) return new SixLabors.ImageSharp.Rectangle(0, 0, image.Width, image.Height);
            return new SixLabors.ImageSharp.Rectangle(minx, miny, maxx - minx + 1, maxy - miny + 1);
        }

        /// <summary>Widens (or trims) a box until its ratio is the printed card's 512:672, keeping
        /// it inside the canvas. Widening takes from the transparent margins the bbox left behind;
        /// when those run out — a render drawn edge to edge — the box shrinks in height instead,
        /// a compromise that costs a hair of one edge rather than the whole bottom of the card.
        /// The point: the tile draws with UniformToFill at a fixed ratio, so the box it is given
        /// must already have that ratio or the fit shears the card.</summary>
        private static SixLabors.ImageSharp.Rectangle FittedToCardRatio(SixLabors.ImageSharp.Rectangle box, int canvasW, int canvasH)
        {
            const double ratio = 512.0 / 672.0;
            int x = box.X, y = box.Y, w = box.Width, h = box.Height;

            int wantedW = (int)Math.Round(h * ratio);
            if (wantedW > w)
            {
                int grow = wantedW - w;
                int left = Math.Min(grow, x);                                  // margin available on the left
                int right = Math.Min(grow - left, canvasW - x - w);            // then on the right
                x -= left;
                w += left + right;
                if (w < wantedW)                                               // margins exhausted: give back height
                {
                    int shrink = (int)Math.Round((wantedW - w) / ratio);
                    int top = shrink / 2;
                    y += top;
                    h = Math.Max(32, h - (shrink - top));
                    w = Math.Min(canvasW, (int)Math.Round(h * ratio));
                    x = Math.Max(0, Math.Min(x, canvasW - w));
                }
            }
            else if (wantedW < w)
            {
                // A box wider than the card ratio is odd for a card render; trim the sides.
                int cut = w - wantedW;
                x += cut / 2;
                w = wantedW;
            }
            return new SixLabors.ImageSharp.Rectangle(x, y, Math.Min(w, canvasW - x), h);
        }

        /// <summary>The bounding box of the actually-visible pixels — anything with alpha worth
        /// seeing. The full-card renders carry a few percent of baked-in transparent padding
        /// around the printed card, which on a gap-free wall showed as fake gutters between
        /// tiles; trimming it makes the printed card fill its tile edge to edge.</summary>
        private static SixLabors.ImageSharp.Rectangle OpaqueBounds(Image<Rgba32> image)
        {
            int minx = image.Width, maxx = -1, miny = image.Height, maxy = -1;
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height; y++)
                {
                    var row = rows.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        if (row[x].A < 32) continue;
                        if (x < minx) minx = x;
                        if (x > maxx) maxx = x;
                        if (y < miny) miny = y;
                        if (y > maxy) maxy = y;
                    }
                }
            });
            if (maxx < minx || maxy < miny) return new SixLabors.ImageSharp.Rectangle(0, 0, image.Width, image.Height);
            return new SixLabors.ImageSharp.Rectangle(minx, miny, maxx - minx + 1, maxy - miny + 1);
        }

        /// <summary>The letterbox scan is a full pass over a 512×512 image (262k pixels). A cached
        /// original never changes, so remember its painted box instead of rescanning it on every
        /// decode — a wall rebuild otherwise pays the same scan dozens of times.</summary>
        private SixLabors.ImageSharp.Rectangle PaintedBoundsFor(string path, Image<Rgba32> image, bool alpha = false)
        {
            string key = (alpha ? "a|" : "") + path;
            try
            {
                var info = new FileInfo(path);
                key += "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
            }
            catch { }
            return _painted.GetOrAdd(key, _ => alpha ? OpaqueBounds(image) : PaintedBounds(image));
        }

        private BitmapSource Decode(string path, int targetWidth, bool cropArt = false, bool origArt = false)
        {
            try
            {
                using (var image = Image.Load<Rgba32>(path))
                {
                    if (origArt)
                    {
                        // HearthstoneJSON originals letterbox the painting on a square canvas:
                        // pure-white (or transparent) bars on the sides. Trim them so the
                        // painting alone — the complete artwork, nothing else — fills the oval.
                        var box = PaintedBoundsFor(path, image);
                        if (box.Width > 32 && box.Height > 32)
                            image.Mutate(op => op.Crop(box));
                    }
                    if (cropArt)
                    {
                        // Frame coordinates scale with whatever the file actually is, so a
                        // differently-sized render still crops to its own art window.
                        int x = Math.Max(0, (int)Math.Round(image.Width * (double)ArtWindow.X / 512));
                        int y = Math.Max(0, (int)Math.Round(image.Height * (double)ArtWindow.Y / 672));
                        int w = Math.Min(image.Width - x, (int)Math.Round(image.Width * (double)ArtWindow.Width / 512));
                        int h = Math.Min(image.Height - y, (int)Math.Round(image.Height * (double)ArtWindow.Height / 672));
                        if (w > 8 && h > 8)
                            image.Mutate(op => op.Crop(new SixLabors.ImageSharp.Rectangle(x, y, w, h)));
                    }
                    else if (!origArt)
                    {
                        // The full-card render: trim its baked-in transparent padding so the
                        // printed card fills its tile. But the tile is fixed at the card's
                        // 512:672 ratio and draws with UniformToFill, so a bare bbox — whose
                        // ratio the render's own padding happens to break — gets its top and
                        // bottom sheared off by the cover fit. The trimmed box is widened back
                        // out to the card ratio first (centered, using the transparent margins
                        // that were just found): no distortion, and nothing left for the fit
                        // to crop.
                        var box = PaintedBoundsFor(path, image, alpha: true);
                        if (box.Width > 32 && box.Height > 32
                            && (box.X > 0 || box.Y > 0 || box.Width < image.Width || box.Height < image.Height))
                        {
                            box = FittedToCardRatio(box, image.Width, image.Height);
                            image.Mutate(op => op.Crop(box));
                        }
                    }
                    if (targetWidth > 0 && image.Width > targetWidth)
                    {
                        double k = (double)targetWidth / image.Width;
                        int h = Math.Max(1, (int)Math.Round(image.Height * k));
                        // Bicubic, not Lanczos: at a 4× downscale the difference is invisible on a
                        // 200dip tile and Lanczos costs about twice the time per card.
                        image.Mutate(x => x.Resize(targetWidth, h, KnownResamplers.Bicubic));
                    }

                    using (var bgra = image.CloneAs<Bgra32>())
                    {
                        int stride = bgra.Width * 4;
                        var pixels = new byte[stride * bgra.Height];
                        bgra.CopyPixelDataTo(pixels);

                        var bitmap = BitmapSource.Create(bgra.Width, bgra.Height, 96, 96,
                            System.Windows.Media.PixelFormats.Bgra32, null, pixels, stride);
                        bitmap.Freeze();   // shareable across threads once frozen
                        Interlocked.Increment(ref _decodes);
                        return bitmap;
                    }
                }
            }
            catch (Exception ex)
            {
                // A corrupt or unsupported file costs one tile, not the panel.
                if (Interlocked.Increment(ref _failed) <= 3) Log.Write("art decode failed " + path + ": " + ex.Message);
                return null;
            }
        }
    }
}
