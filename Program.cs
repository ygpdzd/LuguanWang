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
    /// --query &lt;text&gt;, --offline (no art downloads), and --shot &lt;file.png&gt; to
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
                    case "--powerlog-replay": return RunPowerLogReplay(Value(args, "--in"));
                    case "--index-rounds": return StatsWindow.IndexRounds(Value(args, "--in"), Value(args, "--out"));
                    case "--playlog-test": return RunPlayLogTest();
                    case "--control-test": return RunControlTest();
                    case "--hover-example-shot": return RunHoverExampleShot(Value(args, "--hover-example-shot"));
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
                        Console.WriteLine("  --offline  use local card data and art only");
                        Console.WriteLine("  --nofloat  the codex as a plain window only, without the floating HUD blocks");
                        Console.WriteLine("             (default: 英雄/名次/计数/图鉴 four blocks pinned over the game)");
                        return 0;
                }
            }

            // One instance only: two overlays means two hotkey registrations fighting for F3 and
            // two surfaces stacked on the board, with the top one's clicks invisible to the bottom.
            using (var single = new Mutex(true, MutexName, out bool first))
            {
                if (!first)
                {
                    if (args.Length == 0)
                        System.Windows.MessageBox.Show("炉管王已在运行。切换版本请先右键托盘图标，选择「退出悬浮块」，再打开新版。", "炉管王");
                    return 0;
                }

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

        /// <summary>Render the production minion hover with synthetic match data for review.
        /// This captures only the WPF visual, never the user's desktop.</summary>
        private static int RunHoverExampleShot(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return 1;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var store = CardStore.Load(Path.Combine(AppContext.BaseDirectory, "data", "cards.json"));
            var card = store.ByExternalId("BG26_802") ?? store.ShopMinions().FirstOrDefault();
            if (card == null) return 1;
            var art = new ArtLoader(DefaultArtRoot(), null, offline: true);
            var minion = new MinionInfo { CardId = card.ExternalId, Attack = 17, Health = 22 };
            minion.Keywords.Add("嘲讽");
            minion.Keywords.Add("圣盾");
            minion.Buffs.Add(new BuffInfo { EntityId = 1, SourceCardId = "BG20_GEM", Attack = 3, Health = 3 });
            minion.Buffs.Add(new BuffInfo { EntityId = 2, SourceCardId = "BG_EX1_014t", Attack = 1, Health = 1 });
            var tip = MinionHover.Build(minion, store);
            var body = (FrameworkElement)tip.Content;
            tip.Content = null;
            var surface = new System.Windows.Controls.Border
            {
                Child = body,
                Background = tip.Background,
                BorderBrush = tip.BorderBrush,
                BorderThickness = tip.BorderThickness,
                Padding = tip.Padding
            };
            var window = new Window
            {
                Content = surface,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -8000,
                Top = 0,
                ShowInTaskbar = false
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                surface.UpdateLayout();
                int w = (int)Math.Ceiling(surface.ActualWidth);
                int h = (int)Math.Ceiling(surface.ActualHeight);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(surface);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                string full = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                using (var stream = File.Create(full)) encoder.Save(stream);
                Console.WriteLine("hover example: " + full + " (" + w + "x" + h + ")");
                app.Shutdown();
            };
            timer.Start();
            app.Run(window);
            return 0;
        }

        private static int RunPreview()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Run(new PreviewWindow());
            return 0;
        }

        private static int RunControlTest()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            CodexSettings.Load();
            var store = CardStore.Load(Path.Combine(AppContext.BaseDirectory, "data", "cards.json"));
            var art = new ArtLoader(DefaultArtRoot(), null, offline: true);
            var panel = new CodexPanel(store, art, compact: true, watchMatch: false);
            try
            {
                Game.OpponentMemory.CheckForTest();
                Game.CombatContributions.CheckForTest();
                Game.CombatLog.CheckAttachmentOrigins(store);
                Game.CombatLog.CheckLiveReveals(store);
                foreach (int width in new[] { 800, 1280, 1920 })
                {
                    var layout = MatchHud.FixedPositions(width, 720, new System.Windows.Size(48, 60),
                        new System.Windows.Size(95, 42), new System.Windows.Size(52, 55));
                    if (layout.History.Y + 30 != 360 || layout.History.X > 10 ||
                        layout.Lineup.X + 95 >= layout.Book.X || layout.Book.X + 52 > width ||
                        layout.Lineup.Y != layout.Book.Y || layout.Book.Y > 10)
                        throw new InvalidOperationException("固定布局位置异常");
                }
                WatchPanel.CheckForTest();
                RecruitShortcuts.CheckForTest();
                TrackingSlot.CheckForTest();
                SettingsWindow.SmokeTest(panel);
                StatsWindow.CheckGoldenNameForTest(panel);
                StatsWindow.CheckPlaybackStepsForTest();
                Console.WriteLine("control test: overview, codex, history, settings, account OK");
                return 0;
            }
            finally
            {
                panel.Dispose();
                app.Shutdown();
            }
        }

        /// <summary>Replay a real Power.log through the production tailer and print every
        /// action it saw — the honest check that the parser reads the game's own dialect.</summary>
        private static int RunPowerLogReplay(string path)
        {
            if (path == null || !File.Exists(path)) { Console.WriteLine("need --in <Power.log>"); return 1; }
            var tailer = new Game.PowerLogTailer(Console.WriteLine);
            tailer.AttachFile(path);
            long last = -1;
            while (true)
            {
                tailer.Pump();
                var fi = new FileInfo(path);
                if (fi.Length == last) break;               // the whole file has been parsed
                last = fi.Length;
            }
            var counts = new Dictionary<string, int>();
            while (tailer.Events.Count > 0)
            {
                var ev = tailer.Events.Dequeue();
                counts.TryGetValue(ev.Kind, out int n);
                counts[ev.Kind] = n + 1;
                if (counts[ev.Kind] <= 4)
                    Console.WriteLine($"{ev.Kind,-8} player={ev.Player} {ev.CardId}");
            }
            Console.WriteLine("--- totals ---");
            foreach (var kv in counts) Console.WriteLine($"{kv.Key,-8} {kv.Value}");
            return 0;
        }

        // Exercise the HUD interlock with recorded state transitions, never a real disconnect.
        private static void CheckReconnectGuard()
        {
            var state = new MatchState { Live = true, LocalPlayerId = 5, Turn = 7, SceneVersion = 1,
                GameStateTag = 2, PlayStateTag = 1 };
            state.Players.Add(new PlayerInfo { PlayerId = 5, Local = true, Place = 4 });
            MatchSample Sample(long at, int turn = 13) => MatchSample.Capture(state, 123, 1, turn, at);
            var guard = new ReconnectGuard();
            state.Combat = state.Duos = true;
            if (!guard.Begin(Sample(100, 14), 101) || !guard.Confirm(Sample(1100, 14), 1351))
                throw new InvalidOperationException("Stable duos combat was blocked");
            guard = new ReconnectGuard();
            state.Combat = false;
            if (!guard.Begin(Sample(100), 101)) throw new InvalidOperationException("Missing pending confirmation");
            guard.CancelPending();
            if (guard.Confirm(Sample(1200), 1251)) throw new InvalidOperationException("Hidden control still active");
            if (guard.Begin(Sample(0), 3000))
                throw new InvalidOperationException("Stale match sample accepted");
            if (!guard.Begin(Sample(3000, 14), 3000))
                throw new InvalidOperationException("Combat phase transition left the control disabled");
            guard.CancelPending();
            if (!guard.Begin(Sample(3000), 3001))
                throw new InvalidOperationException("Stable shop state was blocked");
            state.PlayStateTag = 3; // LOSING arrives before the placement screen.
            if (guard.Confirm(Sample(4100), 4251) || guard.Begin(Sample(7000), 7001))
                throw new InvalidOperationException("Elimination did not cancel pending action");
            state.PlayStateTag = 1;
            if (!guard.Begin(Sample(8000), 8001) || !guard.Confirm(Sample(9000), 9251) ||
                guard.Confirm(Sample(9300), 9350) || guard.Begin(Sample(15000), 15001) ||
                guard.Label(null, 30000) != "重连未恢复" || guard.Begin(Sample(31000), 31001))
                throw new InvalidOperationException("Duplicate action allowed before a fresh scene");
            state.SceneVersion++;
            if (guard.Label(Sample(31500) with { Blocked = "炉石无响应" }, 31501) != "重连未恢复")
                throw new InvalidOperationException("Hung client treated as a recovered match");
            if (guard.Begin(Sample(32000), 32001) || guard.Label(Sample(35000), 35001) != "已恢复对局" ||
                guard.Label(Sample(38000), 38001) != ReconnectGuard.Ready)
                throw new InvalidOperationException("Failed to confirm a stable return to the game");
            state.Settlement = (6000, 0);
            if (guard.Begin(Sample(39000), 39001)) throw new InvalidOperationException("Settlement was ignored");
        }

        private static void CheckShopRefreshParser()
        {
            using var parser = new Game.PowerLogTailer(null);
            void Line(string text) => parser.ReadLine(text, DateTime.Now);
            Line("CREATE_GAME");
            Line("GameEntity EntityID=13");
            Line("tag=TURN value=11");
            Line("FULL_ENTITY - Creating ID=7 CardID=BG37_232");
            Line("tag=CONTROLLER value=7");
            Line("tag=CARDTYPE value=MINION");
            Line("tag=ZONE value=PLAY");
            Line("BLOCK_START BlockType=TRIGGER Entity=[id=7 cardId=BG37_232 player=7]");
            foreach (var (id, card) in new[] { (301, "BG33_812"), (302, "BG28_GIL_836") })
            {
                Line($"FULL_ENTITY - Creating ID={id} CardID={card}");
                Line("tag=CARDTYPE value=BATTLEGROUND_SPELL");
                Line("tag=CONTROLLER value=15");
                Line("tag=COST value=1");
                if (id == 301) Line("tag=LAST_AFFECTED_BY value=7");
                Line("tag=ZONE value=PLAY");
                Line("tag=CREATOR value=7");
            }
            Line("FULL_ENTITY - Creating ID=303 CardID=BG32_860");
            Line("tag=CARDTYPE value=MINION");
            Line("tag=CONTROLLER value=15");
            Line("tag=ZONE value=PLAY");
            Line("tag=ATK value=3");
            Line("TAG_CHANGE Entity=[id=303 zone=PLAY cardId=BG32_860 player=15] tag=HAS_DRAG_TO_BUY value=1");
            Line("BLOCK_START BlockType=POWER Entity=[id=7 cardId=BG37_232 player=7]");
            Line("TAG_CHANGE Entity=[id=303 zone=PLAY cardId=BG32_860 player=15] tag=ATK value=4");
            Line("TAG_CHANGE Entity=[id=303 zone=PLAY cardId=BG32_860 player=15] tag=ZONE value=REMOVEDFROMGAME");
            Line("TAG_CHANGE Entity=[id=303 zone=PLAY cardId=BG32_860 player=15] tag=ATK value=0");
            Line("TAG_CHANGE Entity=[id=303 zone=PLAY cardId=BG32_860 player=15] tag=ATK value=4");
            Line("BLOCK_END");
            Line("BLOCK_END");
            var events = parser.Events.ToList();
            var activation = events.Single(e => e.Kind == "trigger" && e.CardId == "BG37_232");
            var statChanges = events.Where(e => e.Kind == "change").ToList();
            if (activation.Result?.Offers is not { Count: 1 } offers || offers[0].CardId != "BG33_812" || offers[0].Cost != 1 ||
                statChanges.Count != 1 || statChanges[0].OldValue != 3 || statChanges[0].NewValue != 4 || !statChanges[0].TargetShop ||
                Game.PlayRecorder.LoggedStep(statChanges[0], 7, false)?.TargetShop != true)
                throw new InvalidOperationException("Shop refresh reset leaked into history or the offer result was not captured");
            StatsWindow.CheckShopCleanupForTest();
        }

        /// <summary>Feed the play recorder a synthetic game — a synthetic Power.log with the
        /// game's real line formats (played, sold, cast, golden, an opponent's noise, a
        /// PowerTaskList echo) plus the walk's memory states — and print the file it wrote.
        /// No Hearthstone needed, and the parser is the production one.</summary>
        private static int RunPlayLogTest()
        {
            // ── the synthetic log: exact real formats from a live session ────────────────────
            string tmp = Path.Combine(Path.GetTempPath(), "luguanwang-playlog-test.log");
            string testGames = Path.Combine(Path.GetTempPath(), "luguanwang-playlog-games-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(tmp, "D 22:47:34.8970107 GameState.DebugPrintPower() - CREATE_GAME\n");
            var tailer = new Game.PowerLogTailer(Console.WriteLine);
            tailer.AttachFile(tmp);
            var recorder = new Game.PlayRecorder(Console.WriteLine, tailer, testGames);

            MatchState Live(int turn, bool combat)
            {
                var s = new LuguanWang.Game.MatchState { Live = true, Turn = turn, Combat = combat, Duos = false };
                s.LocalPlayerId = 2;
                s.Players.Add(new Game.PlayerInfo { PlayerId = 2, Local = true, HeroCardId = "TB_BaconShop_HERO_Barber", Place = 0, Tier = turn });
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

            void Log(params string[] lines)
            {
                File.AppendAllLines(tmp, lines);
                tailer.Pump();
            }

            string G = "GameState.DebugPrintPower() - ";
            string P = "PowerTaskList.DebugPrintPower() - ";   // the echo that must never count twice
            string[] Created(int id, string card, string type) => new[] {
                $"D 22:47:36.0000000 {G}FULL_ENTITY - Creating ID={id} CardID={card}",
                $"D 22:47:36.0000000 {G}    tag=CONTROLLER value=2",
                $"D 22:47:36.0000000 {G}    tag=CARDTYPE value={type}",
                $"D 22:47:36.0000000 {G}    tag=ZONE value=HAND",
                $"D 22:47:36.0000000 {G}    tag=ATK value=2"
            };

            var t1 = Live(1, false);
            t1.Gold = 3; t1.MaxGold = 3; t1.SpellAttack = 2;
            t1.Effects.Add(new Game.MatchEffectInfo { Id = "spell", Label = "法强", Text = "+2/+0" });
            Hand(t1, (11, "BGS_001", 1, false), (12, "BGS_002", 2, false),
                      (13, "BGS_003", 3, false), (17, "BGS_507", 2, true));
            recorder.Feed(t1);

            // shop turn 1 in the log: one played to the board, one sold, one opponent noise,
            // and a PowerTaskList echo of it all
            Log(Created(11, "BGS_001", "MINION"));
            Log(Created(12, "BGS_002", "MINION"));
            Log(Created(17, "BGS_507", "SPELL"));
            Log(
                $"D 22:47:39.9000000 {G}BLOCK_START BlockType=PLAY Entity=[entityName=甲 id=11 zone=HAND zonePos=1 cardId=BGS_001 player=2] EffectCardId=BGS_001 EffectIndex=0 Target=[entityName=乙 id=12 zone=PLAY zonePos=1 cardId=BGS_002 player=2]",
                $"D 22:47:40.0000000 {G}TAG_CHANGE Entity=[entityName=乙 id=12 zone=PLAY zonePos=1 cardId=BGS_002 player=2] tag=ATK value=4",
                $"D 22:47:40.1000000 {G}TAG_CHANGE Entity=[entityName=甲 id=11 zone=HAND zonePos=1 cardId=BGS_001 player=2] tag=ZONE value=PLAY",
                $"D 22:47:40.2000000 {G}BLOCK_END",
                $"D 22:47:40.3000000 {G}BLOCK_START BlockType=ATTACK Entity=[entityName=甲 id=11 zone=PLAY zonePos=1 cardId=BGS_001 player=2] Target=12",
                $"D 22:47:40.4000000 {G}BLOCK_END",
                $"D 22:47:40.5000000 {G}FULL_ENTITY - Creating ID=19 CardID=BGS_006",
                $"D 22:47:40.5000000 {G}    tag=CONTROLLER value=2",
                $"D 22:47:40.5000000 {G}    tag=CARDTYPE value=MINION",
                $"D 22:47:40.5000000 {G}    tag=ZONE value=DECK",
                $"D 22:47:40.6000000 {G}TAG_CHANGE Entity=[entityName=新随从 id=19 zone=DECK cardId=BGS_006 player=2] tag=ZONE value=PLAY",
                $"D 22:47:40.7000000 {G}FULL_ENTITY - Creating ID=20 CardID=BGS_009",
                $"D 22:47:40.7000000 {G}    tag=CONTROLLER value=7",
                $"D 22:47:40.7000000 {G}    tag=CARDTYPE value=MINION",
                $"D 22:47:40.7000000 {G}    tag=ZONE value=PLAY",
                $"D 22:47:40.8000000 {G}TAG_CHANGE Entity=[entityName=敌方随从 id=20 zone=PLAY cardId=BGS_009 player=7] tag=ZONE value=GRAVEYARD",
                $"D 22:47:41.2000000 {P}TAG_CHANGE Entity=[entityName=甲 id=11 zone=HAND zonePos=1 cardId=BGS_001 player=2] tag=ZONE value=PLAY",
                $"D 22:47:42.3000000 {G}TAG_CHANGE Entity=[entityName=乙 id=12 zone=HAND zonePos=2 cardId=BGS_002 player=2] tag=ZONE value=GRAVEYARD",
                $"D 22:47:43.4000000 {G}TAG_CHANGE Entity=[entityName=丙 id=99 zone=HAND zonePos=4 cardId=BGS_009 player=7] tag=ZONE value=GRAVEYARD");

            var t1b = Live(1, false);
            Hand(t1b, (13, "BGS_003", 3, false), (17, "BGS_507", 2, true));
            recorder.Feed(t1b);              // drains: played BGS_001, sold BGS_002 — nothing else

            // Two activations of our effect in combat. The PowerTaskList echo and an
            // opponent activation must not enter our turn's trigger count.
            Log(
                $"D 22:47:45.0000000 {G}BLOCK_START BlockType=TRIGGER Entity=[entityName=甲 id=11 zone=PLAY zonePos=1 cardId=BGS_001 player=2] EffectCardId=BGS_001 EffectIndex=0 Target=12",
                $"D 22:47:45.1000000 {P}BLOCK_START BlockType=TRIGGER Entity=[entityName=甲 id=11 zone=PLAY zonePos=1 cardId=BGS_001 player=2] EffectCardId=BGS_001 EffectIndex=0 Target=0",
                $"D 22:47:46.0000000 {G}BLOCK_START BlockType=TRIGGER Entity=[entityName=甲 id=11 zone=PLAY zonePos=1 cardId=BGS_001 player=2] EffectCardId=BGS_001 EffectIndex=0 Target=0",
                $"D 22:47:47.0000000 {G}BLOCK_START BlockType=TRIGGER Entity=[entityName=敌 id=99 zone=PLAY zonePos=1 cardId=BGS_009 player=7] EffectCardId=BGS_009 EffectIndex=0 Target=0",
                $"D 22:47:48.0000000 {G}BLOCK_START BlockType=TRIGGER Entity=[entityName=英雄技能 id=77 zone=PLAY zonePos=0 cardId=TB_BaconShop_HP_041 player=2] EffectCardId=TB_BaconShop_HP_041 EffectIndex=0 Target=0",
                $"D 22:47:49.0000000 {G}BLOCK_START BlockType=TRIGGER Entity=[entityName=英雄技能 id=77 zone=PLAY zonePos=0 cardId=TB_BaconShop_HP_041 player=2] EffectCardId=TB_BaconShop_HP_041 EffectIndex=0 Target=0");

            // the fight, then shop turn 2: the spell casts, an existing golden card is revealed
            var fight = Live(1, true);
            fight.Players.Add(new Game.PlayerInfo { PlayerId = 7, Name = "对手甲",
                HeroCardId = "BG37_HERO_300", Tier = 3, Triples = 2 });
            fight.CurrentFightBoards[7] = new List<Game.MinionInfo> {
                new Game.MinionInfo { CardId = "BGS_001", Attack = 4, Health = 5, Position = 1 }
            };
            fight.OpeningFightBoards[7] = fight.CurrentFightBoards[7];
            recorder.Feed(fight);
            fight.CurrentFightBoards[7] = new List<Game.MinionInfo>();
            recorder.Feed(fight);  // Losing the minion must not erase the opening board.
            fight.LogOpeningSeats.Add(7);
            fight.OpeningFightBoards[7]=new(fight.OpeningFightBoards[7])
            {
                new Game.MinionInfo { CardId="BGS_002",Attack=6,Health=8,Position=2 }
            };
            recorder.Feed(fight); // The full opening arrived after the first partial observation.
            var t2 = Live(2, false);
            Hand(t2, (13, "BGS_003", 3, false), (14, "BGS_004", 4, false));
            recorder.Feed(t2);               // snapshot only — no log lines yet

            Log(
                $"D 22:48:50.0000000 {G}TAG_CHANGE Entity=[entityName=法术 id=17 zone=HAND zonePos=3 cardId=BGS_507 player=2] tag=ZONE value=GRAVEYARD",
                $"D 22:48:51.0000000 {G}FULL_ENTITY - Creating ID=18 CardID=BGS_003_G",
                $"D 22:48:51.0000000 {G}    tag=CONTROLLER value=2",
                $"D 22:48:51.0000000 {G}    tag=CARDTYPE value=MINION",
                $"D 22:48:51.0000000 {G}    tag=ZONE value=HAND");

            var t2b = Live(2, false);
            Hand(t2b, (13, "BGS_003", 3, false), (14, "BGS_004", 4, false));
            recorder.Feed(t2b);              // BGS_003_G is a snapshot, not a new triple

            // game over: second place
            // No shop actions in turns 3–5: lastTurn must still reflect the final round.
            var over = new LuguanWang.Game.MatchState { Live = true, Turn = 5, Combat = false };
            over.LocalPlayerId = 2;
            over.Players.Add(new Game.PlayerInfo { PlayerId = 2, Local = true, HeroCardId = "TB_BaconShop_HERO_Barber", Place = 2, Tier = 3 });
            recorder.Feed(over);
            recorder.Feed(null);   // client closed / back to menu: writes the final file

            try { File.Delete(tmp); } catch { }
            var files = Directory.Exists(testGames) ? Directory.GetFiles(testGames, "*.json") : Array.Empty<string>();
            if (files.Length == 0) { Console.WriteLine("playlog test: no file written"); return 1; }
            string last = files[files.Length - 1];
            if (!recorder.ApplyRatingChange(6042, 42, DateTime.UtcNow.Ticks))
            { Console.WriteLine("playlog test: rating patch failed"); return 1; }
            using (var check = System.Text.Json.JsonDocument.Parse(File.ReadAllText(last)))
            {
                var root = check.RootElement;
                bool correct = root.GetProperty("lastTurn").GetInt32() == 5
                    && root.GetProperty("turns").EnumerateArray().All(t => t.GetProperty("Golden").GetArrayLength() == 0)
                    && root.GetProperty("ratingBefore").GetInt32() == 6000
                    && root.GetProperty("ratingAfter").GetInt32() == 6042
                    && root.GetProperty("ratingChange").GetInt32() == 42
                    && root.GetProperty("opponents")[0].GetProperty("players")[0]
                        .GetProperty("Board")[0].GetProperty("CardId").GetString() == "BGS_001"
                    && root.GetProperty("opponents")[0].GetProperty("players")[0]
                        .GetProperty("Board")[1].GetProperty("CardId").GetString() == "BGS_002"
                    && root.GetProperty("turns")[0].GetProperty("Triggered").GetArrayLength() == 4
                    && root.GetProperty("turns")[0].GetProperty("Snapshots")[0]
                        .GetProperty("SpellAttack").GetInt32() == 2
                    && root.GetProperty("turns")[0].GetProperty("Snapshots")[0]
                        .GetProperty("Effects")[0].GetProperty("Text").GetString() == "+2/+0"
                    && root.GetProperty("turns")[0].GetProperty("Steps").EnumerateArray()
                        .Count(step => step.GetProperty("Action").GetString() != "change"
                            && step.GetProperty("TargetEntityId").GetInt32() == 12) == 3
                    && root.GetProperty("turns")[0].GetProperty("Steps").EnumerateArray()
                        .Any(step => step.GetProperty("Action").GetString() == "change"
                            && step.GetProperty("Tag").GetString() == "ATK"
                            && step.GetProperty("OldValue").GetInt32() == 2
                            && step.GetProperty("NewValue").GetInt32() == 4)
                    && root.GetProperty("turns")[0].GetProperty("Steps").EnumerateArray()
                        .Any(step => step.GetProperty("Action").GetString() == "attack"
                            && step.GetProperty("TargetEntityId").GetInt32() == 12)
                    && root.GetProperty("turns")[0].GetProperty("Steps").EnumerateArray()
                        .Any(step => step.GetProperty("Action").GetString() == "summon"
                            && step.GetProperty("CardId").GetString() == "BGS_006")
                    && root.GetProperty("turns")[0].GetProperty("Steps").EnumerateArray()
                        .Any(step => step.GetProperty("Action").GetString() == "death"
                            && step.GetProperty("CardId").GetString() == "BGS_009")
                    && root.GetProperty("turns")[0].GetProperty("Triggered").EnumerateArray()
                        .Count(effect => effect.GetProperty("CardId").GetString() == "TB_BaconShop_HP_041") == 2;
                if (!correct) { Console.WriteLine("playlog test: last turn, opponent board or triggers mismatch"); return 1; }
            }
            // One read after a reconnect can contain a sale, shop cleanup, a sacrifice and
            // combat. Do not depend on the poll's final phase or count the attack animation twice.
            using var phaseLog = new Game.PowerLogTailer(null);
            void PhaseLine(string text) => phaseLog.ReadLine(text, DateTime.Now);
            PhaseLine("CREATE_GAME");
            PhaseLine("GameEntity EntityID=13");
            PhaseLine("tag=TURN value=9");
            PhaseLine("Player EntityID=14 PlayerID=2");
            PhaseLine("tag=TURN value=5");
            foreach (int id in new[] { 101, 102, 103, 104, 105 })
            {
                PhaseLine($"FULL_ENTITY - Creating ID={id} CardID=C{id}");
                PhaseLine("tag=CARDTYPE value=MINION");
                PhaseLine("tag=CONTROLLER value=" + (id == 102 || id == 105 ? 7 : 2));
                PhaseLine("tag=ZONE value=PLAY");
            }
            PhaseLine("BLOCK_START BlockType=PLAY Entity=[id=99 cardId=TB_BaconShop_DragSell player=2] Target=[id=101 cardId=C101 player=2]");
            PhaseLine("TAG_CHANGE Entity=[id=101 zone=PLAY cardId=C101 player=2] tag=ZONE value=SETASIDE");
            PhaseLine("BLOCK_END");
            PhaseLine("TAG_CHANGE Entity=[id=102 zone=PLAY cardId=C102 player=7] tag=ZONE value=SETASIDE");
            PhaseLine("BLOCK_START BlockType=POWER Entity=[id=104 cardId=BG37_870 player=2] Target=103");
            PhaseLine("BLOCK_START BlockType=DEATHS Entity=GameEntity Target=0");
            PhaseLine("TAG_CHANGE Entity=[id=103 zone=PLAY cardId=C103 player=2] tag=ZONE value=GRAVEYARD");
            PhaseLine("BLOCK_END");
            PhaseLine("BLOCK_END");
            PhaseLine("TAG_CHANGE Entity=GameEntity tag=TURN value=10");
            PhaseLine("BLOCK_START BlockType=ATTACK Entity=104 Target=0");
            PhaseLine("TAG_CHANGE Entity=GameEntity tag=PROPOSED_ATTACKER value=104");
            PhaseLine("TAG_CHANGE Entity=GameEntity tag=PROPOSED_DEFENDER value=105");
            var steps = phaseLog.Events.Select(e => Game.PlayRecorder.LoggedStep(e, 2, true)).ToList();
            if (steps.Count(s => s.Action == "death") != 1 ||
                !steps.Any(s => s is { Action: "death", Phase: "recruit", EntityId: 103, EffectCardId: "BG37_870" }) ||
                !steps.Any(s => s is { Action: "sold", Phase: "recruit", EntityId: 101 }) ||
                !steps.Any(s => s is { Action: "attack", Phase: "combat", EntityId: 104, TargetEntityId: 105 }))
            { Console.WriteLine("playlog test: shop/combat phase mismatch"); return 1; }
            // In a relay the friendly controller can show a teammate's entire board.
            // The final lineup must come from the player's shop, even if only the mate fought.
            var relayDirectory = Path.Combine(testGames, "relay");
            var relay = new Game.PlayRecorder(null, null, relayDirectory);
            var duo = Live(8, false);
            duo.Duos = true;
            duo.Players[0].TeammateId = 4;
            duo.Players[0].Place = 2;
            duo.Players.Add(new Game.PlayerInfo { PlayerId = 4, TeammateId = 2, HeroCardId = "ALLY" });
            duo.RecruitBoard = new() { new Game.MinionInfo { CardId = "OWN", Position = 1, Attack = 17, Health = 22 } };
            relay.Feed(duo);
            relay.ObserveRatings((2200, 5745), false, 1);
            duo.Combat = true;
            duo.CurrentFightBoards[2] = new() { new Game.MinionInfo { CardId = "PARTNER", Position = 1 } };
            relay.Feed(duo);  // Missing seat: ignore the ambiguous board.
            duo.CombatSeats[2] = 4;
            relay.Feed(duo);
            duo.CombatSeats[2] = 2;
            duo.CurrentFightBoards[2] = new() { new Game.MinionInfo { CardId = "OWN", Position = 1, Health = 1 } };
            relay.Feed(duo);
            relay.Feed(null);
            if (relay.ObserveRatings((2200, 5745), true, 1) || relay.ObserveRatings((2200, 5700), true, 2) ||
                relay.ObserveRatings((2210, 5745), true, 1) || !relay.ObserveRatings((2200, 5700), true, 1))
            { Console.WriteLine("playlog test: rating attributed to wrong game or mode"); return 1; }
            var ratings = new HistoryScoreboard().Read(relayDirectory);
            var score = ratings.Recent.Single();
            if (ratings.Solo != null || ratings.Duos != 5700 || score.Rating.Before != 5745 || score.Rating.Change != -45)
            { Console.WriteLine("playlog test: duos rating mismatch"); return 1; }
            var zeroDirectory = Path.Combine(testGames, "zero");
            var zero = new Game.PlayRecorder(null, null, zeroDirectory);
            over.Settlement = (6000, 0);
            zero.Feed(over);
            zero.Feed(null);
            if (zero.ObserveRatings((6050, 5745), true, 1) ||
                new HistoryScoreboard().Read(zeroDirectory).Recent.Single().Rating.Change != 0)
            { Console.WriteLine("playlog test: missing zero rating change"); return 1; }
            using (var file = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Directory.GetFiles(relayDirectory, "*.json").Single())))
            {
                var root = file.RootElement;
                var combat = root.GetProperty("turns")[0].GetProperty("Combat");
                if (score.Board.Count != 1 || score.Board[0].CardId != "OWN" || score.Board[0].Health != 22 ||
                    root.GetProperty("opponents")[0].GetProperty("players").GetArrayLength() != 0 || combat.GetArrayLength() != 2 ||
                    !combat[0].GetProperty("Players")[0].GetProperty("Teammate").GetBoolean() ||
                    combat[0].GetProperty("Players")[0].GetProperty("Local").GetBoolean() ||
                    !combat[1].GetProperty("Players")[0].GetProperty("Local").GetBoolean())
                { Console.WriteLine("playlog test: relay ownership mismatch"); return 1; }
            }
            // A spectator can leave without a placement. Even a misleading local flag must
            // never route their viewed game to the personal directory.
            var watchPath = Path.Combine(testGames, "spectated");
            var personalPath = Path.Combine(testGames, "personal");
            var logPath = Path.Combine(testGames, "watch.log");
            File.WriteAllText(logPath, "D 10:01:01.0000000 ================== Begin Spectating 1st player ==================\n" +
                "D 10:01:02.0000000 GameState.DebugPrintPower() - CREATE_GAME\n" +
                "D 10:01:03.0000000 GameState.DebugPrintGame() - PlayerID=2, PlayerName=测试好友\n");
            using (var log = new Game.PowerLogTailer(null))
            {
                log.AttachFile(logPath);
                log.Pump();
                if (!log.Spectating || log.WatchedSeat != 2 || log.WatchedName != "测试好友") throw new Exception("watch start");
                var personal = new Game.PlayRecorder(null, log, personalPath);
                var watch = new Game.PlayRecorder(null, log, watchPath, spectator:true);
                var watched = Live(6,false);
                watched.Spectating = true; watched.WatchedSeat = log.WatchedSeat; watched.WatchedName = log.WatchedName;
                log.Events.Enqueue(new Game.PowerLogTailer.Event { Kind="played", Player=2, CardId="BGS_018", GameTurn=11 });
                personal.Feed(watched); watch.Feed(watched);
                File.AppendAllText(logPath, "D 10:02:00.0000000 ================== End Spectator Game ==================\n");
                log.Pump();
                watch.Feed(null); personal.Feed(null);
                using var stored = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(watchPath,"*.json").Single()));
                var savedWatch=stored.RootElement;
                if (log.Spectating || !log.SpectatorEnded || Directory.Exists(personalPath) ||
                    !savedWatch.GetProperty("spectator").GetBoolean() || !savedWatch.GetProperty("final").GetBoolean() ||
                    savedWatch.GetProperty("watchedName").GetString()!="测试好友" ||
                    savedWatch.GetProperty("turns")[0].GetProperty("Played")[0].GetProperty("CardId").GetString()!="BGS_018")
                    throw new Exception("spectator isolation");
                File.AppendAllText(logPath, "D 10:03:00.0000000 GameState.DebugPrintPower() - CREATE_GAME\n");
                log.Pump();
                var mine=Live(1,false); mine.Players[0].Place=3;
                personal.Feed(mine); personal.Feed(null);
                if (log.SpectatorEnded || log.Spectating || Directory.GetFiles(personalPath,"*.json").Length!=1)
                    throw new Exception("spectator to personal transition");
            }
            StatsWindow.CheckReconnectForTest(Path.Combine(testGames, "reconnect"));
            CheckReconnectGuard();
            CheckShopRefreshParser();
            Console.WriteLine("playlog test: " + last);
            Console.WriteLine(File.ReadAllText(last));
            try { Directory.Delete(testGames, true); } catch { }
            return 0;
        }

        private static int RunCodex(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            string customData = Value(args, "--data");
            string dataPath = customData ?? Path.Combine(AppContext.BaseDirectory, "data", "cards.json");
            bool offline = Array.IndexOf(args, "--offline") >= 0;
            string shot = Value(args, "--shot");
            CodexSettings.Load();
            var store = CardStore.Load(dataPath);
            if (customData == null && shot == null)
            {
                string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LuguanWang", "codex", "client-zhCN.json");
                var sync = new ClientCardSync(dataPath, store, cache);
                store.ClientSync = sync;
                app.Startup += (s, e) => _ = sync.CheckAsync();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
                timer.Tick += (s, e) => _ = sync.CheckAsync();
                app.Exit += (s, e) => timer.Stop();
                timer.Start();
            }
            var art = new ArtLoader(
                Value(args, "--art") ?? DefaultArtRoot(),
                Value(args, "--art-cache") ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "LuguanWang", "art"),
                offline);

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
                if (int.TryParse(fake, out int fakeTurn)) window.Panel.SetFakeMatch(fakeTurn, Value(args, "--banned"),
                    Array.IndexOf(args, "--watch-demo-viewer") >= 0);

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
            // MatchHud owns the single live watcher in HUD mode. Starting the panel's watcher too
            // duplicates game records and makes the HUD receive competing snapshots.
            var panel = new CodexPanel(store, art, compact: true, watchMatch: false);
            panel.ShowRivals = false;   // the left strip already carries the lobby's heroes
            ApplyPanelArgs(args, panel);
            var hud = new MatchHud(store, art, panel);
            app.Exit += (s, e) => { hud.Dispose(); LuguanWang.Game.BattleArchive.Drain(); };

            if (int.TryParse(Value(args, "--fake-match"), out int turn))
            {
                panel.SetFakeMatch(turn, Value(args, "--banned"), Array.IndexOf(args, "--watch-demo-viewer") >= 0);
                hud.UseFake = true;
                if (Array.IndexOf(args, "--demo") >= 0) hud.Demo = true;   // blocks on the desktop
                if (Array.IndexOf(args, "--watch-demo") >= 0 || Array.IndexOf(args, "--watch-demo-viewer") >= 0)
                { hud.Demo = true; hud.WatchDemo = true; }
                if (Array.IndexOf(args, "--demo-board") >= 0) hud.DemoShowWarband = true;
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
