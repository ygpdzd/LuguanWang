using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SixLabors.ImageSharp.Processing;
using System.Windows;
using System.Windows.Threading;
using LuguanWang.Art;
using LuguanWang.Data;
using LuguanWang.Diag;
using LuguanWang.Game;
using LuguanWang.Ui;
using LuguanWang.Ui.Codex;
using LuguanWang.Ui.Match;

namespace LuguanWang
{
    /// <summary>
    /// Entry point. Five modes, one exe:
    ///
    ///   (no arguments)  live overlay: tray icon, hotkeys, follows the game when it appears
    ///   --codex         the card codex in a window of its own
    ///   --preview       the demo panels alone, for looking at them without a game
    ///   --shot file.png render the demo panels to a PNG (build machines, design review)
    ///   --help          the list above
    ///
    /// Codex options: --art &lt;dir&gt; (card art root), --data &lt;file&gt; (card snapshot),
    /// --tab all|minion|tavernspell|spell|darkmoon|darkgift|timewarp|trinket|buddy|summon|anomaly|hero|other,
    /// --kind &lt;key&gt;, --turn &lt;N&gt; (the Dark Gift wall), --mode solo|duo,
    /// --keyword &lt;战吼|亡语|回合结束时|…&gt;, --tribe &lt;type&gt;,
    /// --query &lt;text&gt;, --offline (no fetching of missing Chinese art), and --shot &lt;file.png&gt; to
    /// draw it once and exit. The window is positioned off-screen in shot mode so a check never
    /// flashes a window over whatever the user is doing.
    ///
    /// <para>--detail &lt;name&gt; and --hover &lt;name&gt; drive the two layers that otherwise need a
    /// pointer: the card sheet, and the golden preview beside a tile. They are for screenshot
    /// checks (and later for "open from search"), and only mean something together with --shot.</para>
    /// </summary>
    internal static class Program
    {
        private const string MutexName = @"Local\LuguanWang.Single";

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0)
            {
                switch (args[0])
                {
                    case "--codex": break;   // handled below, with the bare exe too
                    case "--shot": return Shooter.Run(args);
                    case "--preview": return RunPreview();
                    case "--playlog-test": return RunPlayLogTest();
                    case "--help":
                    case "-h":
                        Console.WriteLine("LuguanWang [--codex | --preview | --shot <file.png> [w] [h]]");
                        Console.WriteLine("  --codex [--art <dir>] [--data <file>] [--tab <set>] [--kind <key>] [--turn N]");
                        Console.WriteLine("          [--mode solo|duo] [--keyword <word>] [--tribe <type>]");
                        Console.WriteLine("          [--query <text>] [--shot <png>] [--w N --h N --wait ms --scroll px]");
                        Console.WriteLine("          [--detail <name>] [--hover <name>]   (both need --shot)");
                        Console.WriteLine("  sets: all minion tavernspell spell darkmoon darkgift timewarp trinket");
                        Console.WriteLine("        buddy summon anomaly hero other");
                        Console.WriteLine("  kinds: 1-7 | none | lesser | greater | buddy | alone | minion | spell | token |");
                        Console.WriteLine("         power | quest | reward   (buddy/alone are the hero wall's 有伙伴/没伙伴)");
                        Console.WriteLine("  keywords: 战吼 亡语 回合结束时 战斗开始时 回合开始时 嘲讽 圣盾 复生 风怒 剧毒 磁力 进击 …");
                        Console.WriteLine("  tribes: 野兽 恶魔 龙 元素 机械 鱼人 纳迦 海盗 野猪人 亡灵 畸变怪 中立 全能");
                        Console.WriteLine("  --offline  never fetch a missing Chinese render from hsbg.cards");
                        Console.WriteLine("  --nofloat  the codex as a plain window only, without the floating HUD blocks");
                        Console.WriteLine("             (default: 英雄/名次/计数/图鉴 four blocks pinned over the game)");
                        return 0;
                }
            }

            // One instance only: two overlays means two hotkey registrations fighting for F3 and
            // two surfaces stacked on the board, with the top one's clicks invisible to the bottom.
            using (var single = new Mutex(true, MutexName, out bool first))
            {
                if (!first) return 0;

                // --zoom: a design-check loupe — crop a screenshot region and blow it up, so the
                // small surfaces (the bare pill, the tier chips) can be judged without a human
                // squinting at a full-desktop capture.
                string zoom = Value(args, "--zoom");
                if (zoom != null)
                {
                    Zoom(zoom, Value(args, "--crop"), Value(args, "--out") ?? "shots/zoom.png",
                        Value(args, "--patch"), keyout: true);
                    return 0;
                }

                // The bare exe IS the floating HUD now: double-click must land on the 图鉴 pill,
                // not on the legacy Shell overlay (which shows nothing without a game and used
                // to swallow plain launches). --live still reaches the old shell on purpose.
                if (Array.IndexOf(args, "--live") < 0) return RunCodex(args);

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Shell shell = null;

                app.Startup += (s, e) =>
                {
                    shell = new Shell(app);
                    shell.BootLive();
                };
                app.Exit += (s, e) => shell?.Dispose();

                return app.Run();
            }
        }

        private static int RunPreview()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Run(new PreviewWindow());
            return 0;
        }

        /// <summary>Feed the play recorder a synthetic game — buy into hand, then over two shop
        /// turns play one, sell one, cast one, upgrade one to golden; finish second — and print
        /// the file it wrote. No Hearthstone needed.</summary>
        private static int RunPlayLogTest()
        {
            var recorder = new Game.PlayRecorder(Console.WriteLine);

            MatchState Live(int turn, bool combat)
            {
                var s = new LuguanWang.Game.MatchState { Live = true, Turn = turn, Combat = combat, Duos = false };
                s.Players.Add(new Game.PlayerInfo { Local = true, HeroCardId = "TB_BaconShop_HERO_Barber", Place = 0, Tier = turn });
                return s;
            }

            void Hand(MatchState s, params (int Id, string Card, int Cost, bool Spell)[] cards)
            {
                foreach (var c in cards)
                {
                    s.Hand.Add(new LuguanWang.Game.MatchState.HandCard { EntityId = c.Id, CardId = c.Card, Cost = c.Cost, Spell = c.Spell });
                    s.LocalZones[c.Id] = 3;                                            // zone HAND
                }
            }

            var t1 = Live(1, false);
            Hand(t1, (11, "BGS_001", 1, false), (12, "BGS_002", 2, false),
                      (13, "BGS_003", 3, false), (14, "BGS_004", 4, false), (17, "BGS_507", 2, true));
            recorder.Feed(t1);

            // one played to the board (id 11 now sits in play), one sold (id 12 in the graveyard)
            var t1b = Live(1, false);
            Hand(t1b, (13, "BGS_003", 3, false), (14, "BGS_004", 4, false), (17, "BGS_507", 2, true));
            t1b.LocalZones[13] = 3; t1b.LocalZones[14] = 3; t1b.LocalZones[17] = 3;
            t1b.LocalZones[11] = 1;        // zone PLAY — played
            t1b.LocalZones[12] = 4;        // zone GRAVEYARD — sold
            recorder.Feed(t1b);

            // the fight, then a second shop turn: snapshot first, then the spell is cast
            // (setaside), a pair goes golden
            recorder.Feed(Live(1, true));
            var t2 = Live(2, false);
            Hand(t2, (14, "BGS_004", 4, false), (13, "BGS_003", 3, false), (17, "BGS_507", 2, true));
            recorder.Feed(t2);

            // later the same shop turn: id 17 gone to setaside (cast), id 13 gone everywhere
            // while a fresh same-card entity (18) is in hand — golden
            var t2b = Live(2, false);
            Hand(t2b, (14, "BGS_004", 4, false), (18, "BGS_003", 3, false));
            t2b.LocalZones[14] = 3; t2b.LocalZones[18] = 3;
            t2b.LocalZones[17] = 5;        // zone SETASIDE — the spell settled there after casting
            recorder.Feed(t2b);

            // game over: second place
            var over = new LuguanWang.Game.MatchState { Live = true, Turn = 2, Combat = false };
            over.Players.Add(new Game.PlayerInfo { Local = true, HeroCardId = "TB_BaconShop_HERO_Barber", Place = 2, Tier = 3 });
            recorder.Feed(over);
            recorder.Feed(null);   // client closed / back to menu: writes the final file

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "LuguanWang", "games");
            var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json") : Array.Empty<string>();
            if (files.Length == 0) { Console.WriteLine("playlog test: no file written"); return 1; }
            string last = files[files.Length - 1];
            Console.WriteLine("playlog test: " + last);
            Console.WriteLine(File.ReadAllText(last));
            return 0;
        }

        private static int RunCodex(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            string dataPath = Value(args, "--data") ?? Path.Combine(AppContext.BaseDirectory, "data", "cards.json");
            var store = CardStore.Load(dataPath);
            var art = new ArtLoader(
                Value(args, "--art") ?? DefaultArtRoot(),
                Value(args, "--art-cache") ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "LuguanWang", "art"),
                Array.IndexOf(args, "--offline") >= 0);

            string shot = Value(args, "--shot");
            bool hudMode = shot == null && Array.IndexOf(args, "--nofloat") < 0;

            // ── docked mode: --nofloat, and every --shot run (a render capture needs a plain
            //    window it can measure off-screen, and the blocks would only photobomb it).
            if (!hudMode)
            {
                // --compact renders the panel in its HUD-strip form (the only form the card view
                // uses) inside a plain window, so a shot can check the strip without a game.
                var window = new CodexWindow(store, art, compact: Array.IndexOf(args, "--compact") >= 0);

                if (int.TryParse(Value(args, "--w"), out int width) && width > 320) window.Width = width;
                if (int.TryParse(Value(args, "--h"), out int height) && height > 360) window.Height = height;

                // Order matters: a set change clears the narrowings, so the narrowings are applied after it.
                ApplyPanelArgs(args, window.Panel);

                // A synthetic match for screenshots and design checks: the 对局 row, the banned
                // types and the turn, without a running client. Given, the live reader's reports
                // are ignored.
                string fake = Value(args, "--fake-match");
                if (int.TryParse(fake, out int fakeTurn)) window.Panel.SetFakeMatch(fakeTurn, Value(args, "--banned"));

                if (shot != null)
                {
                    window.WindowStartupLocation = WindowStartupLocation.Manual;
                    window.Left = -8000;
                    window.Top = 0;

                    // Long enough for the rows to be realised and their art decoded: 1.8s covers a
                    // four-column wall at ~20 tiles, which is what one screen holds.
                    int wait = int.TryParse(Value(args, "--wait"), out int wms) ? wms : 1800;
                    double scrollTo = double.TryParse(Value(args, "--scroll"), out double sv) ? sv : 0;
                    bool scrolled = false;

                    // The two layers that normally need a pointer, driven from the command line so a
                    // design check can see them: --detail opens a card's sheet, --hover shows the
                    // golden preview beside a named card.
                    string detail = Value(args, "--detail");
                    string hover = Value(args, "--hover");
                    bool layered = detail == null && hover == null;

                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wait) };
                    timer.Tick += (s, e) =>
                    {
                        timer.Stop();

                        // A scroll is applied first and then given its own moment: the pump decodes
                        // for the rows that just arrived, and the picture has to be taken after that.
                        if (scrollTo > 0 && !scrolled)
                        {
                            scrolled = true;
                            try { window.Panel.ScrollTo(scrollTo); } catch (Exception ex) { Log.Write("codex scroll failed: " + ex); }
                            timer.Interval = TimeSpan.FromMilliseconds(500);
                            timer.Start();
                            return;
                        }

                        if (!layered)
                        {
                            layered = true;
                            try
                            {
                                if (detail != null && !window.Panel.ShowDetailFor(detail)) Log.Write("codex detail: no card matched " + detail);
                                if (hover != null && !window.Panel.PreviewGolden(hover)) Log.Write("codex hover: no tile matched " + hover);
                            }
                            catch (Exception ex) { Log.Write("codex overlay failed: " + ex); }
                            timer.Interval = TimeSpan.FromMilliseconds(700);   // the big render has to decode
                            timer.Start();
                            return;
                        }

                        try { window.SaveShot(shot); }
                        catch (Exception ex) { Log.Write("codex shot failed: " + ex); }
                        finally { app.Shutdown(); }
                    };
                    timer.Start();
                }

                app.Run(window);
                return 0;
            }

            // ── HUD mode: the match split into floating blocks over the game — 英雄 left, 名次
            //    bottom-left, 计数 bottom-right, 图鉴 top-right. The codex itself is not a window:
            //    the pill unfolds it over the game's right column and folds it back.
            var panel = new CodexPanel(store, art, compact: true);
            panel.ShowRivals = false;   // the left strip already carries the lobby's heroes
            ApplyPanelArgs(args, panel);
            var hud = new MatchHud(store, art, panel);
            app.Exit += (s, e) => hud.Dispose();

            if (int.TryParse(Value(args, "--fake-match"), out int turn))
            {
                panel.SetFakeMatch(turn, Value(args, "--banned"));
                hud.UseFake = true;
                if (Array.IndexOf(args, "--demo") >= 0) hud.Demo = true;   // blocks on the desktop
                string hudShot = Value(args, "--hud-shot");
                if (hudShot != null && hud.Demo) hud.ShotPath = hudShot;   // demo self-check: screenshot and quit
            }
            else
            {
                string idleShot = Value(args, "--idle-shot");
                if (idleShot != null) hud.IdleShotPath = idleShot;         // idle self-check: screenshot and quit
                Console.WriteLine("悬浮块已启动：非对局模式下「图鉴」按钮停在屏幕右上角（不开游戏也能看图鉴）；找到炉石窗口后自动贴上；点「图鉴」块展开图鉴；右键任一块可退出，托盘可开关非对局模式。");
            }

            // Self-check for the borderless hover preview: the desktop copy is the only way to
            // see a window that is not a child of the codex.
            string ghostShot = Value(args, "--ghost-shot");
            if (ghostShot != null) hud.GhostShotPath = ghostShot;

            hud.Start();
            app.Run();
            return 0;
        }

        /// <summary>--zoom: crop `l,t,r,b` out of the image and scale it up 4x (nearest — pixels,
        /// not smoothing), so a self-check can actually see the small surfaces it is proving.
        /// `--patch sx,sy,rx,ry,w,h` clones the clean rect at (sx,sy) over the one at (rx,ry)
        /// first — the watermark eraser: a good neighbour pasted over the corner that has one.</summary>
        private static void Zoom(string image, string crop, string output, string patch = null, bool keyout = false)
        {
            if (crop == null)
            {
                Console.WriteLine("zoom: --crop l,t,r,b required");
                return;
            }
            var parts = crop.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
            using var src = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(image);
            if (patch != null)
            {
                var p = patch.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
                bool mirror = p.Length > 6 && p[6] == 1;   // flip the stamp horizontally first
                using var stamp = src.Clone(c =>
                {
                    c.Crop(new SixLabors.ImageSharp.Rectangle(p[0], p[1], p[4], p[5]));
                    if (mirror) c.Flip(SixLabors.ImageSharp.Processing.FlipMode.Horizontal);
                });
                src.Mutate(c => c.DrawImage(stamp, new SixLabors.ImageSharp.Point(p[2], p[3]), 1f));
            }
            if (keyout)
                KeyoutCorners(src);   // flood the near-white corners away: a round-cornered tile
                                      // pasted on white shows white horns at the four corners
            var region = new SixLabors.ImageSharp.Rectangle(
                parts[0], parts[1], parts[2] - parts[0], parts[3] - parts[1]);
            bool fullCanvas = region.X == 0 && region.Y == 0
                && region.Width == src.Width && region.Height == src.Height;
            SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32> zoomed;
            if (fullCanvas)
            {
                // The loupe doubles as the logo doctor: when the crop is the whole image the
                // point was keyout/patch, not magnification — hand back the untouched pixels.
                zoomed = src.Clone();
            }
            else
            {
                zoomed = src.Clone(
                    c => c.Crop(region).Resize(region.Width * 4, region.Height * 4,
                        SixLabors.ImageSharp.Processing.KnownResamplers.NearestNeighbor));
            }
            using (zoomed)
            using (var fs = File.Create(output))
                zoomed.Save(fs, new SixLabors.ImageSharp.Formats.Png.PngEncoder
                {
                    // Keyout lives and dies on the alpha channel: without this the encoder's
                    // own deduction wrote fully-cleared backgrounds back as flat RGB, and the
                    // logo returned wearing its white card again.
                    ColorType = SixLabors.ImageSharp.Formats.Png.PngColorType.RgbWithAlpha
                });
            Console.WriteLine("zoom: " + Path.GetFullPath(output));
            string probe = Environment.GetEnvironmentVariable("PROBE");
            if (probe != null)
            {
                var pp = probe.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
                var px = src[pp[0], pp[1]];
                Console.WriteLine($"probe({pp[0]},{pp[1]}): A={px.A} R={px.R} G={px.G} B={px.B}");
            }
        }

        /// <summary>Flood-fills from the image's four corners, turning every connected pixel that
        /// is near-white fully transparent. A generated icon is a rounded square; the generator
        /// fills the corners outside the rounding with white, and those white horns show against
        /// any dark backdrop. BFS from the corners only touches the outside, so the icon's own
        /// light pixels are never reached.</summary>
        private static void KeyoutCorners(SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32> image)
        {
            int w = image.Width, h = image.Height;
            bool NearWhite(in SixLabors.ImageSharp.PixelFormats.Rgba32 p) =>
                p.A < 40
                || (p.R > 222 && p.G > 214 && p.B > 200 && p.R - p.B < 32);   // warm white counts too

            var visited = new bool[w, h];
            var queue = new Queue<(int x, int y)>();
            foreach (var (x, y) in new[] { (0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1) })
            {
                if (NearWhite(image[x, y])) { visited[x, y] = true; queue.Enqueue((x, y)); }
            }

            while (queue.Count > 0)
            {
                var (x, y) = queue.Dequeue();
                var p = image[x, y];
                image[x, y] = new SixLabors.ImageSharp.PixelFormats.Rgba32(p.R, p.G, p.B, 0);
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || visited[nx, ny]) continue;
                    if (NearWhite(image[nx, ny])) { visited[nx, ny] = true; queue.Enqueue((nx, ny)); }
                    else visited[nx, ny] = true;   // border pixel: don't revisit, don't clear
                }
            }
        }

        /// <summary>The narrowings, in the order the panel expects: sets first, then the rest.</summary>
        private static void ApplyPanelArgs(string[] args, CodexPanel panel)        {
            string tab = Value(args, "--tab");
            if (tab != null) panel.ShowTab(tab);
            string mode = Value(args, "--mode");
            if (mode != null) panel.ShowMode(mode);
            string kind = Value(args, "--kind");
            if (kind != null) panel.ShowKind(kind);
            string turn = Value(args, "--turn");
            if (turn != null) panel.ShowTurn(turn);
            string keyword = Value(args, "--keyword");
            if (keyword != null) panel.ShowKeyword(keyword);
            string tribe = Value(args, "--tribe");
            if (tribe != null) panel.ShowTribe(tribe);
            string query = Value(args, "--query");
            if (query != null) panel.Search(query);
            string detail = Value(args, "--detail");
            if (detail != null) panel.ShowDetailFor(detail);   // self-check: the reading sheet, without a mouse
        }

        /// <summary>The plugin's own art cache under %APPDATA%, seeded from the folder the
        /// previous tool kept — this project replaces that tool without losing the thousands of
        /// pictures it already downloaded.</summary>
        private static string DefaultArtRoot()
        {
            string cache = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "LuguanWang", "art-cache");
            if (Directory.Exists(cache)) return cache;
            return Path.Combine(AppContext.BaseDirectory, "data", "art");
        }

        private static string Value(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
