using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LuguanWang.Data;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using LuguanWang.Diag;

namespace LuguanWang.Art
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
        private readonly Dictionary<int, (string Path, bool Chinese)> _paths =
            new Dictionary<int, (string Path, bool Chinese)>();
        private readonly Dictionary<int, string> _goldPaths = new Dictionary<int, string>();
        private readonly Dictionary<int, string> _origPaths = new Dictionary<int, string>();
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
        private readonly ConcurrentDictionary<string, Card> _artOnlyCards = new(StringComparer.OrdinalIgnoreCase);
        private int _nextArtOnlyId;

        public Card ArtOnlyCard(string externalId)
        {
            if (string.IsNullOrEmpty(externalId) || !System.Text.RegularExpressions.Regex.IsMatch(externalId, @"\A[A-Za-z0-9_]+\z"))
                return null;
            return _artOnlyCards.GetOrAdd(externalId, id => new Card
            {
                Id = Interlocked.Decrement(ref _nextArtOnlyId), ExternalId = id
            });
        }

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
                    "LuguanWang", "art-orig");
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
                ConnectTimeout = TimeSpan.FromSeconds(8),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LuguanWang/0.9");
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

        // Full renders have baked-in text. For changed cards, use only their painting and
        // compose the face with current client data. Never substitute a normal face for gold.
        public async Task<(BitmapSource Bitmap, bool Illustrated)> GetFaceAsync(Card card, int width,
            bool golden, CancellationToken cancel)
        {
            if (!card.UseLiveText && (!golden || card.OfficialImageGold != null || card.GoldenText == null))
            {
                var face = await GetCoreAsync(card, width, golden, cancel).ConfigureAwait(false);
                if (face != null) return (face, false);
            }
            return (await GetArtAsync(card, width, cancel).ConfigureAwait(false), true);
        }

        /// <summary>Whether the pack carries a golden render for this card — the hover preview
        /// asks before it promises a 金色 pane. Uses the same cached path probe the golden decode
        /// does, so the answer never disagrees with what GetGoldenAsync returns.</summary>
        public bool HasGolden(Card card) => card.GoldenText != null || card.GoldenAttack != null || GoldenPathOf(card) != null
            || (!_offline && (!string.IsNullOrEmpty(card.OfficialImageGold) || !string.IsNullOrEmpty(card.ImageGold)));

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
                    if (CoolingDown(card.Id, Kind.Original) || !_warmQueued.Add(card.Id)) continue;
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
            bool cropArt = false, bool warm = false, bool retry = true)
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
                string local = _fetched == null ? null : Path.Combine(_fetched, card.Id + "_full_g.webp");
                string official = OfficialRenderPath(card, golden: true);
                if (path == null || (path != official && (path != local || (official != null && CanTryOfficial(card.OfficialImageGold)))))
                    _ = FetchAsync(card, Kind.Gold);
                // Show any cached Chinese render while the newer render downloads.
                if (path == null || (path != official && path != local)) return null;
            }
            else if (cropArt)
            {
                path = OrigPathOf(card);
                if (path == null)
                {
                    string fallback = PathOf(card, out _) ?? GoldenPathOf(card);
                    if (!_offline && !string.IsNullOrEmpty(card.ExternalId))
                    {
                        var download = FetchAsync(card, Kind.Original);
                        if (fallback == null || warm)
                            path = await download.WaitAsync(cancel).ConfigureAwait(false);
                    }
                    if (path == null)
                    {
                        cropped = true;
                        path = fallback ?? await FetchAsync(card, Kind.Face).WaitAsync(cancel).ConfigureAwait(false);
                    }
                }
                origArt = !cropped;
            }
            else
            {
                // The card face contains printed language. Keep the Chinese text placeholder
                // visible until the Chinese render is ready, including when offline.
                path = PathOf(card, out bool chinese);
                if (!chinese || NeedsOfficialRender(card, path)) _ = FetchAsync(card, Kind.Face);
                if (!chinese) return null;
            }
            if (path == null) return null;

            // The key comes from the file actually chosen, not from what happened to be on disk
            // when the request started. Resolving the path first means a warm-up job and the tile
            // it serves always share one cache entry, and a tile that swaps from the framed
            // fallback to the original never keeps decoding under the fallback's key.
            // "g" separates the golden render; "a"/"ao" separate cropped art from the original.
            string key = id + (golden ? "g@" : cropArt ? (origArt ? "ao@" : "a@") : "@") + width
                + "|" + path;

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
                var bitmap = await Task.Run(() => Decode(path, width, cropped, origArt, card.Tier == 7, card.IsCodexSpell), cancel).ConfigureAwait(false);
                if (bitmap == null)
                {
                    // Ignore a broken cache entry without deleting the user's art pack. A
                    // successful download makes that path eligible again, even in this session.
                    _invalid[path] = 0;
                    lock (_lock)
                    {
                        _paths.Remove(id);
                        _goldPaths.Remove(id);
                        _origPaths.Remove(id);
                    }
                }
                else lock (_lock)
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
                if (bitmap != null) return bitmap;
            }
            finally
            {
                gate.Release();
            }
            return retry ? await GetCoreAsync(card, pixelWidth, golden, cancel, cropArt, warm, false)
                .ConfigureAwait(false) : null;
        }

        private string OfficialRenderPath(Card card, bool golden = false)
        {
            string url = golden ? card.OfficialImageGold : card.OfficialImage;
            if (string.IsNullOrEmpty(_fetched) || string.IsNullOrEmpty(url)) return null;
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)).AsSpan(0, 8));
            return Path.Combine(_fetched, card.Id + (golden ? "_gold_" : "_card_") + hash + ".png");
        }

        private readonly ConcurrentDictionary<string, DateTime> _officialFailed = new(StringComparer.Ordinal);

        private bool NeedsOfficialRender(Card card, string path) => !_offline && !string.IsNullOrEmpty(card.OfficialImage)
            && path != OfficialRenderPath(card) && CanTryOfficial(card.OfficialImage);

        private bool CanTryOfficial(string url) => !_officialFailed.TryGetValue(url, out var failed)
            || DateTime.UtcNow - failed >= TimeSpan.FromMinutes(10);

        private string UsableRender(string path)
        {
            if (path == null || _invalid.ContainsKey(path)) return null;
            try
            {
                var file = new FileInfo(path);
                if (file.Exists && file.Length > 0 && file.Length <= MaxFileBytes) return path;
            }
            catch { }
            return null;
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
            if (OfficialRenderPath(card) is string official) candidates.Add((official, true));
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
                if (UsableRender(candidate.Path) == null) continue;
                found = candidate.Path;
                chinese = candidate.Chinese;
                break;
            }

            lock (_lock)
            {
                if (_paths.TryGetValue(id, out var resolved))
                {
                    chinese = resolved.Chinese;
                    return resolved.Path;
                }
                _paths[id] = (found, chinese);
            }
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

            string found = UsableRender(OfficialRenderPath(card, golden: true));
            if (found == null && _fetched != null)
                found = UsableRender(Path.Combine(_fetched, card.Id + "_full_g.webp"));

            if (found == null && HasRoot)
                found = UsableRender(Path.Combine(_root, card.Id + "_full_g.webp"));

            lock (_lock) return _goldPaths.TryGetValue(card.Id, out var resolved) ? resolved : _goldPaths[card.Id] = found;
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
                if (card == null || (string.IsNullOrEmpty(card.ImageGold) && string.IsNullOrEmpty(card.OfficialImageGold))) continue;
                lock (_lock) if (CoolingDown(card.Id, Kind.Gold)) continue;
                try
                {
                    if (UsableRender(OfficialRenderPath(card, golden: true)
                        ?? Path.Combine(_fetched, card.Id + "_full_g.webp")) != null) continue;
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
                    _ = FetchAsync(card, Kind.Gold).ContinueWith(_ => gate.Release());
                }
            });
        }

        // Callers hold _lock. A transient failure must not blacklist a card until restart.
        private bool CoolingDown(int id, Kind kind) =>
            _retryAfter.TryGetValue((id, kind), out var until) && DateTime.UtcNow < until;

        // Warm-up, wall, detail and hover can all ask for one file. Scrolling away
        // cancels that tile's wait, not the download another view is depending on.
        private Task<string> FetchAsync(Card card, Kind kind)
        {
            bool gold = kind == Kind.Gold;
            string url = gold ? card.ImageGold : card.Image;
            string official = gold ? card.OfficialImageGold : card.OfficialImage;
            if (_offline || (kind == Kind.Original ? string.IsNullOrEmpty(card.ExternalId)
                : string.IsNullOrEmpty(url) && string.IsNullOrEmpty(official))) return Task.FromResult<string>(null);
            var key = (card.Id, kind);
            lock (_lock)
            {
                if (_downloads.TryGetValue(key, out var existing)) return existing;
                if (CoolingDown(card.Id, kind)) return Task.FromResult<string>(null);
                return _downloads[key] = Task.Run(async () =>
                {
                    try
                    {
                        for (int attempt = 0; ; attempt++)
                        {
                            try { return await FetchCoreAsync(card, kind).ConfigureAwait(false); }
                            catch (Exception ex)
                            {
                                bool missing = ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound };
                                if (!missing && attempt == 0)
                                {
                                    await Task.Delay(600).ConfigureAwait(false);
                                    continue;
                                }
                                lock (_lock) _retryAfter[key] = DateTime.UtcNow.AddSeconds(missing ? 600 : 20);
                                if (Interlocked.Increment(ref _fetchFailed) <= 6)
                                    Log.Write($"{kind} fetch failed {card.Id}: {ex.Message}");
                                return null;
                            }
                        }
                    }
                    finally { lock (_lock) _downloads.Remove(key); }
                });
            }
        }

        private async Task DownloadRenderAsync(string url, string target)
        {
            string temp = target + ".part";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var cancel = timeout.Token;
            bool official = url.StartsWith("https://d15f34w2p8l1cc.cloudfront.net/", StringComparison.Ordinal);
            if (official && _officialFailed.TryGetValue(url, out var failed) && DateTime.UtcNow - failed < TimeSpan.FromMinutes(10))
                throw new IOException("official image temporarily unavailable");
            try
            {
                using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > MaxFileBytes) throw new IOException("large card image");
                await response.Content.LoadIntoBufferAsync(MaxFileBytes, cancel).ConfigureAwait(false);
                byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
                if (bytes.Length < 512 || Image.DetectFormat(bytes) == null) throw new IOException("invalid card image");
                // A truncated image can still have a valid header. Do not publish a failed
                // replacement over and over through Fetched when repairing a broken file.
                if (_invalid.ContainsKey(target)) { using var check = Image.Load<Rgba32>(bytes); }
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, target, overwrite: true);
                _invalid.TryRemove(target, out _);
                if (official) _officialFailed.TryRemove(url, out _);
            }
            catch
            {
                if (official && !cancel.IsCancellationRequested) _officialFailed[url] = DateTime.UtcNow;
                throw;
            }
            finally { try { File.Delete(temp); } catch { } }
        }

        private async Task<string> FetchCoreAsync(Card card, Kind kind)
        {
            string target;
            if (kind == Kind.Original)
            {
                target = OrigCachePath(card);
                if (UsableRender(target) != null)
                {
                    lock (_lock) _origPaths[card.Id] = target;
                    return target;
                }
                await DownloadRenderAsync(OrigArtBase + "/" + card.ExternalId + ".png", target).ConfigureAwait(false);
            }
            else
            {
                bool gold = kind == Kind.Gold;
                string url = gold ? card.ImageGold : card.Image;
                string official = gold ? card.OfficialImageGold : card.OfficialImage;
                target = OfficialRenderPath(card, gold);
                if (target != null)
                {
                    try { await DownloadRenderAsync(official, target).ConfigureAwait(false); }
                    catch (Exception) when (!string.IsNullOrEmpty(url)) { target = null; }
                }
                if (target == null)
                {
                    target = Path.Combine(_fetched, card.Id + (gold ? "_full_g.webp" : "_full.webp"));
                    if (UsableRender(target) == null)
                        await DownloadRenderAsync(SiteBase + url, target).ConfigureAwait(false);
                }
            }
            Interlocked.Increment(ref _fetches);
            lock (_lock)
            {
                _retryAfter.Remove((card.Id, kind));
                if (kind == Kind.Gold) _goldPaths[card.Id] = target;
                else if (kind == Kind.Original) _origPaths[card.Id] = target;
                else _paths[card.Id] = (target, true);
            }
            try { Fetched?.Invoke(card.Id); } catch { }
            return target;
        }

        private int _fetches;
        private int _fetchFailed;
        private enum Kind { Face, Gold, Original }
        private readonly Dictionary<(int, Kind), Task<string>> _downloads = new();
        private readonly Dictionary<(int, Kind), DateTime> _retryAfter = new();
        private readonly ConcurrentDictionary<string, byte> _invalid = new(StringComparer.OrdinalIgnoreCase);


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
        private string OrigCachePath(Card card) => Path.Combine(_origDir,
            (card.Id < 0 ? "external_" + card.ExternalId : card.Id.ToString()) + "_orig.png");

        private string OrigPathOf(Card card)
        {
            lock (_lock)
            {
                if (_origPaths.TryGetValue(card.Id, out var known)) return known;
            }

            string found = UsableRender(OrigCachePath(card));
            lock (_lock) return _origPaths.TryGetValue(card.Id, out var resolved) ? resolved : _origPaths[card.Id] = found;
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

        private BitmapSource Decode(string path, int targetWidth, bool cropArt = false, bool origArt = false, bool tierSeven = false, bool spell = false)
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
                        // Tier seven renders have a wider decorative rim around the portrait.
                        var window = spell ? new SixLabors.ImageSharp.Rectangle(155, 141, 240, 170)
                            : tierSeven ? new SixLabors.ImageSharp.Rectangle(102, 108, 308, 223) : ArtWindow;
                        int x = Math.Max(0, (int)Math.Round(image.Width * (double)window.X / 512));
                        int y = Math.Max(0, (int)Math.Round(image.Height * (double)window.Y / 672));
                        int w = Math.Min(image.Width - x, (int)Math.Round(image.Width * (double)window.Width / 512));
                        int h = Math.Min(image.Height - y, (int)Math.Round(image.Height * (double)window.Height / 672));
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
