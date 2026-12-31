using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Diagnostics;
using System.Text.RegularExpressions;
using LuguanWang.Data;

namespace LuguanWang.Game
{
    /// <summary>
    /// The game's own action log, tailed and parsed while the plugin runs.
    ///
    /// Hearthstone writes every power task to <c>Power.log</c> under
    /// <c>%LOCALAPPDATA%\Blizzard\Hearthstone\Logs\Hearthstone_&lt;session&gt;\</c> — one file per
    /// launch, one newest session directory per run. Memory holds only the present, but this log
    /// holds the events: every zone move names the entity, its old zone, its card and its player,
    /// which is exactly what the play recorder needs. The plugin feeds both sources: the walk
    /// (memory) still owns hero, placement and tier; the log owns the actions.
    ///
    /// Only the GameState channel is parsed — PowerTaskList echoes the same events, and counting
    /// both would double every play. Entities are tracked by id (card, type, controller); the
    /// actions then fall out of the moves:
    ///   minion  HAND→PLAY                    = 打出 (played)
    ///   DragSell / DragBuy PLAY target      = 卖出 / 购入 (sold / bought)
    ///   spell   HAND→anything else           = 施放 (cast — tavern spells leave by resolving)
    ///   triple check producing a premium hand minion = 三连; same-card transformation = 点金
    /// Shop chrome (DragBuy / DragSell / reroll buttons) also speaks BlockType=PLAY, so plays
    /// are read from zone transitions. Only TRIGGER blocks are used for effect activations.
    /// </summary>
    internal sealed partial class PowerLogTailer : IDisposable
    {
        public sealed class Event
        {
            public string Kind;        // played | sold | cast | triple | gild | trigger
            public int Chain, Node, Parent, CastEntity;
            public SpellResult Spell;
            public RecruitResult Result;
            public ShopValue Shop;
            public int EntityId;
            public string CardId;
            public string EffectCardId;
            public string RepeatSource;
            public AuraCredit Aura;
            public int TargetEntityId;
            public string TargetCardId;
            public int TargetPlayer;
            public bool TargetShop;
            public string Tag;
            public int? OldValue;
            public int NewValue;
            public int Player;
            public DateTime At;
            public int GameTurn; // odd: recruit, even: combat; zero: no boundary seen yet
        }

        /// <summary>Actions parsed since the last drain, oldest first.</summary>
        public readonly Queue<Event> Events = new Queue<Event>();

        private readonly Action<string> _log;
        private readonly CombatLog _combat;
        private string _installLogRoot;
        private DateTime _locateAgain, _clientStarted;
        internal CombatLog CombatHistory => _combat;
        internal CombatOpening Opening => _combat?.Latest;
        internal CombatOpening OpeningFor(MatchState state) => _combat?.ForDisplay(state.Turn, state.CombatSeats);

        private string _dir;               // the newest session directory, when found
        private string _file;              // the Power*.log being tailed
        private FileStream _stream;
        private long _pos;
        private string _carry;             // a partial line, waiting for its newline
        private readonly Decoder _decode = Encoding.UTF8.GetDecoder();
        private readonly Dictionary<int, Ent> _ents = new Dictionary<int, Ent>();
        private readonly Stack<(int Id, string Card, int Player, string Kind, Event Play, BattlecryRun Battlecry, Event Generated, int Node, RecruitResult Result)> _blocks = new();
        private Ent _current;              // the entity the bare "tag=" lines belong to
        private int _currentId;
        private DateTime _lineTime = DateTime.Now;
        private int _gameTurn, _attacker, _nextChain, _nextNode;
        private string _gameEntity;
        private bool _gameHeader;
        private static readonly Regex GameChange = new(@"^TAG_CHANGE Entity=(GameEntity|\d+) tag=(TURN|PROPOSED_ATTACKER|PROPOSED_DEFENDER) value=(\d+)", RegexOptions.Compiled);
        private static readonly Regex NumericBlock = new(@"^BLOCK_START BlockType=(\w+) Entity=(\d+|GameEntity) ", RegexOptions.Compiled);

        private sealed class Ent
        {
            public string CardId = "";
            public int Type;               // CARDTYPE: 4 minion, 5 spell
            public int Controller, Creator, Attached;
            public HashSet<int> Modifiers;
            public bool TavernSpell, ShopOffer;
            public int Zone;               // last seen ZONE
            public bool TripleCandidate, Premium;
            public int TripleBase;
            public readonly Dictionary<string, int> Tags = new(StringComparer.Ordinal);
        }

        public PowerLogTailer(Action<string> log, bool captureCombat = false, CardStore cardStore = null)
        {
            _log = log;
            if (captureCombat) _combat = new CombatLog(cards: cardStore);
        }

        // ── the grammar ──────────────────────────────────────────────────────────────────────
        private static readonly Regex ReCreating =
            new Regex(@"FULL_ENTITY - Creating ID=(\d+) CardID=(\S*)", RegexOptions.Compiled);
        private static readonly Regex ReTransform = new(
            @"^CHANGE_ENTITY - Updating (?:Entity=)?(?:\[(?<entity>[^\]]+)\]|(?<id>\d+)) CardID=(?<card>\S+)", RegexOptions.Compiled);
        private static readonly Regex ReUpdateBr =
            new Regex(@"(?:FULL_ENTITY|SHOW_ENTITY) - Updating \[[^\]]*?id=(\d+)[^\]]*?\](?: CardID=(\S+))?", RegexOptions.Compiled);
        private static readonly Regex ReUpdatePlain =
            new Regex(@"(?:FULL_ENTITY|SHOW_ENTITY) - Updating Entity=(\d+) CardID=(\S+)", RegexOptions.Compiled);
        private static readonly Regex ReTagChange =
            new Regex(@"TAG_CHANGE Entity=\[.*?\bid=(\d+)[^\]]*?\] tag=(\w+) value=([-\w]+)", RegexOptions.Compiled);
        private static readonly Regex ReBracketZone =
            new Regex(@"id=\d+[^\]]*?zone=(\w+)", RegexOptions.Compiled);
        private static readonly Regex ReBracketCard =
            new Regex(@"id=\d+[^\]]*?cardId=(\S+?) player", RegexOptions.Compiled);
        private static readonly Regex ReBareTag =
            new Regex(@"^\s*tag=(\w+) value=([-\w]+)\s*$", RegexOptions.Compiled);
        private static readonly Regex ReBlock =
            new Regex(@"^BLOCK_START BlockType=(?<type>\w+) Entity=\[(?<entity>[^\]]+)\](?<rest>.*)$", RegexOptions.Compiled);
        private static readonly Regex ReEffect = new Regex(@"\bEffectCardId=([a-zA-Z0-9_]+)(?=\s|$)", RegexOptions.Compiled);
        private static readonly Regex ReTarget = new Regex(@"\bTarget=(?:\[(?<entity>[^\]]+)\]|(?<id>\d+))", RegexOptions.Compiled);
        private static readonly Regex ReEntityId = new Regex(@"\bid=(\d+)\b", RegexOptions.Compiled);
        private static readonly Regex ReEntityCard = new Regex(@"\bcardId=(\S+)", RegexOptions.Compiled);
        private static readonly Regex ReEntityPlayer = new Regex(@"\bplayer=(\d+)\b", RegexOptions.Compiled);
        private static readonly Regex ReTimestamp = new Regex(@"\b\d{2}:\d{2}:\d{2}\.\d+\b", RegexOptions.Compiled);

        public void Pump()
        {
            try
            {
                if (!_attached)
                {
                    string dir = NewestSession();
                    if (dir == null) { if (_file != null) { CloseFile(); _dir = _file = null; ResetRead(); } return; }
                    if (dir != _dir) { CloseFile(); _dir = dir; _ents.Clear(); _blocks.Clear(); _current = null; _currentId = 0; }

                    string file = CurrentFile(dir);
                    if (file == null) return;
                    if (file != _file) { CloseFile(); _file = file; ResetRead(); }
                }

                if (_stream == null)
                {
                    _stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    // A previous session's action log can exceed 800 MB. The tracker only needs
                    // the match active at startup; replay its last CREATE_GAME boundary, then tail
                    // forward. This also prevents historical games being recorded a second time.
                    _pos = _attached ? 0 : FindLatestGameStart(_stream);
                    ResetParser();
                }
                if (_stream.Length < _pos) ResetRead();   // rewritten from scratch

                int avail = (int)Math.Min(_stream.Length - _pos, 4 * 1024 * 1024);
                if (avail <= 0) return;
                _stream.Seek(_pos, SeekOrigin.Begin);
                byte[] raw = new byte[avail];
                _stream.ReadExactly(raw);
                _pos += avail;

                // decode with a stateful decoder, so a Chinese entity name split across two
                // pumps survives; carry the text across pumps, then split whole lines
                var chars = new char[Encoding.UTF8.GetMaxCharCount(avail)];
                _decode.Convert(raw, 0, avail, chars, 0, chars.Length, false,
                    out int used, out int got, out bool _);
                string text = (_carry ?? "") + new string(chars, 0, got);

                int nl = text.LastIndexOf('\n');
                if (nl < 0) { _carry = text; return; }
                _carry = text.Substring(nl + 1);
                // The other log channels echo most actions. Skip them before allocating strings.
                var lines = text.AsSpan(0, nl);
                foreach (var range in lines.Split('\n'))
                {
                    var line = lines[range];
                    if (line.Contains("=== Begin Spectating ", StringComparison.Ordinal))
                    {
                        Spectating = true; SpectatorEnded = false; WatchedSeat = 0; WatchedName = null;
                        Events.Clear();
                    }
                    else if (line.Contains("=== End Spectator Game", StringComparison.Ordinal) ||
                             line.Contains("=== End Spectator Mode", StringComparison.Ordinal))
                    {
                        Spectating = false; SpectatorEnded = true;
                        WatchedSeat = 0; WatchedName = null; Events.Clear();
                    }
                    else if (line.Contains("GameState.DebugPrintPower() - ", StringComparison.Ordinal)) Parse(line.ToString());
                    else ReadRoster(line);
                }
            }
            catch (IOException) { /* the file is being rotated mid-read; next pump retries */ }
            catch (Exception e)
            {
                _log?.Invoke("power log: " + e.Message);
            }
        }

        /// <summary>Self-checks point this at a prepared file instead of the live one.</summary>
        public void AttachFile(string path)
        {
            CloseFile();
            _attached = true;
            _dir = "?"; _file = path; ResetRead();
        }

        internal bool Spectating { get; private set; }
        internal bool SpectatorEnded { get; private set; }
        internal int WatchedSeat { get; private set; }
        internal string WatchedName { get; private set; }

        private void ResetRead()
        {
            Spectating = SpectatorEnded = false;
            WatchedSeat = 0; WatchedName = null;
            _pos = 0; _carry = null; _decode.Reset();
            ResetParser();
        }

        private void ResetParser()
        {
            _ents.Clear(); _blocks.Clear(); _current = null; _currentId = 0;
            _gameTurn = _attacker = 0; _gameEntity = null; _gameHeader = false;
            _combat?.Reset();
        }

        private static long FindLatestGameStart(FileStream stream)
        {
            ReadOnlySpan<byte> marker = "GameState.DebugPrintPower() - CREATE_GAME"u8;
            const int chunkSize = 1024 * 1024;
            byte[] buffer = new byte[chunkSize];
            byte[] carry = Array.Empty<byte>();
            long end = stream.Length;
            while (end > 0)
            {
                int take = (int)Math.Min(chunkSize, end);
                long start = end - take;
                stream.Seek(start, SeekOrigin.Begin);
                int got = stream.Read(buffer, 0, take);
                byte[] combined = new byte[got + carry.Length];
                Buffer.BlockCopy(buffer, 0, combined, 0, got);
                if (carry.Length > 0) Buffer.BlockCopy(carry, 0, combined, got, carry.Length);
                int last = combined.AsSpan().LastIndexOf(marker);
                if (last >= 0)
                {
                    // Begin Spectating precedes CREATE_GAME; recover that preamble on mid-game launch.
                    long offset = start + last;
                    int count = (int)Math.Min(offset, 65536);
                    stream.Position = offset - count;
                    stream.ReadExactly(buffer.AsSpan(0, count));
                    var prefix = buffer.AsSpan(0, count);
                    int begin = prefix.LastIndexOf("=== Begin Spectating "u8);
                    return begin >= 0 && begin > prefix.LastIndexOf("=== End Spectator"u8) &&
                        begin > prefix.LastIndexOf(marker) ? offset - count + begin : offset;
                }
                int overlap = Math.Min(marker.Length - 1, combined.Length);
                carry = combined.AsSpan(0, overlap).ToArray();
                end = start;
            }
            return 0;
        }

        public void Dispose() => CloseFile();

        private bool _attached;

        private string NewestSession()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Blizzard", "Hearthstone", "Logs");
            try
            {
                if (DateTime.UtcNow >= _locateAgain)
                {
                    _locateAgain = DateTime.UtcNow.AddSeconds(5);
                    _installLogRoot = null;
                    _clientStarted = DateTime.MinValue;
                    foreach (var process in Process.GetProcessesByName("Hearthstone"))
                    {
                        using (process)
                        {
                            try
                            {
                                _clientStarted = process.StartTime.AddMinutes(-1);
                                string executable = process.MainModule?.FileName;
                                if (!string.IsNullOrEmpty(executable))
                                    _installLogRoot = Path.Combine(Path.GetDirectoryName(executable), "Logs");
                            }
                            catch { /* the standard AppData location remains available */ }
                        }
                    }
                }
                string best = null; DateTime bestT = _clientStarted;
                foreach (string candidate in new[] { _installLogRoot, root })
                {
                    if (candidate == null || !Directory.Exists(candidate)) continue;
                    foreach (string d in Directory.EnumerateDirectories(candidate, "Hearthstone_*"))
                    {
                        if (CurrentFile(d) is not { } file) continue;
                        DateTime t = File.GetLastWriteTime(file);
                        if (t > bestT) { bestT = t; best = d; }
                    }
                }
                return best;
            }
            catch { return null; }
        }

        private string CurrentFile(string dir)
        {
            try
            {
                string live = Path.Combine(dir, "Power.log");
                if (File.Exists(live)) return live;
                string old = Path.Combine(dir, "Power_old.log");
                return File.Exists(old) ? old : null;
            }
            catch { return null; }
        }

        private void CloseFile()
        {
            _stream?.Dispose(); _stream = null;
        }

        internal void ReadRoster(ReadOnlySpan<char> raw)
        {
            const string prefix = "GameState.DebugPrintGame() - ";
            int index = raw.IndexOf(prefix + "PlayerID=", StringComparison.Ordinal);
            if (Spectating && WatchedSeat == 0 && index >= 0)
            {
                var entry = raw[(index + prefix.Length + "PlayerID=".Length)..];
                const string sep = ", PlayerName=";
                int split = entry.IndexOf(sep, StringComparison.Ordinal);
                if (split > 0 && int.TryParse(entry[..split], out int seat) && seat > 0)
                {
                    WatchedSeat = seat;
                    WatchedName = entry[(split + sep.Length)..].Trim().ToString();
                }
            }
            if (index >= 0) _combat?.Read(raw[(index + prefix.Length)..].Trim().ToString(), default);
        }

        private void Parse(string raw)
        {
            // One channel only: PowerTaskList echoes GameState's events and would double every count.
            int dash = raw.IndexOf("GameState.DebugPrintPower() - ", StringComparison.Ordinal);
            if (dash < 0) return;
            _lineTime = DateTime.Now;
            Match timestamp = ReTimestamp.Match(raw);
            if (timestamp.Success && TimeSpan.TryParse(timestamp.Value, CultureInfo.InvariantCulture, out TimeSpan clock))
                _lineTime = DateTime.Today.Add(clock);
            string line = raw.Substring(dash + "GameState.DebugPrintPower() - ".Length).Trim();
            ReadLine(line, _lineTime);
        }

        internal int GameNumber { get; private set; }
        internal int ObservedTurn => _gameTurn;

        internal void ReadLine(string line, DateTime at)
        {
            _lineTime = at;
            _combat?.Read(line, at);
            if (_combat?.CounterGain is { Delta: > 0 } gain) RecordCounterGain(gain.Player, gain.Tag, gain.Delta);

            if (_gameTurn % 2 == 1) ReadCastAnnouncement(line);
            if (line == "CREATE_GAME")
            {
                SpectatorEnded = false;
                WatchedSeat = 0; WatchedName = null;
                GameNumber++;
                _ents.Clear(); _blocks.Clear(); Events.Clear(); _current = null; _currentId = _gameTurn = _attacker = 0;
                _gameEntity = null; _gameHeader = false;
                return;
            }
            const string header = "GameEntity EntityID=";
            if (line.StartsWith(header, StringComparison.Ordinal))
            {
                _gameHeader = true;
                _gameEntity = line[header.Length..].Split(' ')[0];
                return;
            }
            if (_gameHeader)
            {
                // Reconnecting mid-shop starts with a bare TURN on the game, followed by
                // unrelated TURN tags on the two player entities.
                _gameHeader = line.StartsWith("tag=", StringComparison.Ordinal);
                const string initial = "tag=TURN value=";
                if (line.StartsWith(initial, StringComparison.Ordinal)) int.TryParse(line.AsSpan(initial.Length), out _gameTurn);
            }
            var game = GameChange.Match(line);
            if (game.Success && (game.Groups[1].Value == "GameEntity" || game.Groups[1].Value == _gameEntity) &&
                int.TryParse(game.Groups[3].Value, out var valueId))
            {
                switch (game.Groups[2].Value)
                {
                    case "TURN":
                        _gameTurn = valueId; _attacker = 0; break;
                    case "PROPOSED_ATTACKER": _attacker = valueId; break;
                    case "PROPOSED_DEFENDER" when valueId > 0 && _attacker > 0:
                        // ATTACK usually says Target=0. The actual pair follows inside its block.
                        if (_blocks.TryPeek(out var attack) && attack.Kind == "ATTACK" &&
                            _ents.TryGetValue(_attacker, out var actor) && _ents.TryGetValue(valueId, out var defender))
                            Enqueue(new Event { Kind = "attack", EntityId = _attacker, CardId = actor.CardId,
                                Player = actor.Controller, TargetEntityId = valueId, TargetCardId = defender.CardId,
                                TargetPlayer = defender.Controller });
                        break;
                }
                return;
            }
            if (line.StartsWith("BLOCK_END", StringComparison.Ordinal))
            {
                // A targeted play without an observed hand transition is still useful.
                if (!_blocks.TryPop(out var ended)) return;
                if (ended.Generated != null) Enqueue(ended.Generated);
                if (ended.Play is { Kind: "target", TargetEntityId: > 0 } pending) Enqueue(pending);
                if (ended.Battlecry?.Credit() is { } credit)
                    Enqueue(new Event { Kind = "aura", Player = ended.Player, EntityId = ended.Id,
                        CardId = ended.Card, Aura = credit, Tag = ended.Kind == "PLAY" ? "played" : "trigger" });
                return;
            }

            // A TRIGGER block is one effect activation. Read only GameState (the other log
            // channel echoes it), and keep the source controller so the recorder can exclude
            // opponents. PLAY identifies a choice; it is not an effect trigger.
            Match block = ReBlock.Match(line);
            if (block.Success)
            {
                string type = block.Groups["type"].Value;
                string entity = block.Groups["entity"].Value;
                var idMatch = ReEntityId.Match(entity);
                if (!idMatch.Success) { _blocks.Push(default); return; }
                int id = int.Parse(idMatch.Groups[1].Value);
                _ents.TryGetValue(id, out Ent source);
                var cardMatch = ReEntityCard.Match(entity);
                var playerMatch = ReEntityPlayer.Match(entity);
                string card = cardMatch.Success ? cardMatch.Groups[1].Value : source?.CardId;
                int player = playerMatch.Success ? int.Parse(playerMatch.Groups[1].Value) : source?.Controller ?? 0;

                Match target = ReTarget.Match(block.Groups["rest"].Value);
                string targetEntity = target.Groups["entity"].Value;
                int targetId = targetEntity.Length > 0
                    ? (int.TryParse(ReEntityId.Match(targetEntity).Groups[1].Value, out int parsed) ? parsed : 0)
                    : (int.TryParse(target.Groups["id"].Value, out int numeric) ? numeric : 0);
                _ents.TryGetValue(targetId, out Ent targetKnown);
                string targetCard = ReEntityCard.Match(targetEntity).Groups[1].Value;
                if (targetCard.Length == 0) targetCard = targetKnown?.CardId;
                int targetPlayer = int.TryParse(ReEntityPlayer.Match(targetEntity).Groups[1].Value, out int seat)
                    ? seat : targetKnown?.Controller ?? 0;
                // PLAY is the user's choice. Nested POWER blocks can resolve that same
                // choice repeatedly, without another card being played from the hand.
                bool trade = card is "TB_BaconShop_DragSell" or "TB_BaconShop_DragBuy" or "TB_BaconShop_DragBuy_Spell";
                var play = type == "PLAY" && !trade && entity.Contains("zone=HAND", StringComparison.Ordinal)
                    ? new Event { Kind = "target", Chain = ++_nextChain, EntityId = id, CardId = card, Player = player,
                        TargetEntityId = targetId, TargetCardId = targetCard, TargetPlayer = targetPlayer,
                        RepeatSource = targetId > 0 && targetPlayer == player && source?.Type == 5
                            ? _combat?.SpellRepeatSource(player, targetId) : null,
                        EffectCardId = ReEffect.Match(block.Groups["rest"].Value).Groups[1].Value } : null;
                // A sale is a player action with its own triggers. In some logs the
                // previous hand PLAY remains open across the next player choice.
                if (trade && type == "PLAY" && targetId > 0 && player > 0)
                    play = new Event { Kind = card == "TB_BaconShop_DragSell" ? "sold" : "bought", Chain = ++_nextChain,
                        EntityId = targetId, CardId = targetCard, Player = player };
                var result = _gameTurn % 2 == 1 ? RecruitActivation(type, card) : null;
                if (play != null) play.Result = result;
                BattlecryRun run = null;
                if (_combat != null && _gameTurn > 0)
                {
                    if (type == "POWER" && _blocks.TryPeek(out var parent) && parent.Id == id && parent.Player == player)
                        parent.Battlecry?.Observe(_combat, player, id);
                    if (!trade && play != null && _combat.HasBattlecry(id)) run = new() { Natural = 1 };
                    else if (type == "TRIGGER" && line.Contains("TriggerKeyword=1724", StringComparison.Ordinal))
                    {
                        _blocks.TryPeek(out var cause);
                        run = new() { Natural = cause.Card is "BG22_403_G" or "BG37_Giant_300_G" ? 2 : 1 };
                    }
                }
                var generated = GeneratedSpell(type, id, source);
                int node = generated?.Node ?? (type == "TRIGGER" && _gameTurn % 2 == 1 && player > 0 && !trade &&
                    !string.IsNullOrEmpty(card) && !PlayRecorder.IsEngineTrigger(card) ? ++_nextNode : 0);
                _blocks.Push((id, card, player, type == "ATTACK" && targetId > 0 ? "targeted" : type, play, run, generated, node, result));
                if (generated != null && targetId > 0) AddSpellTarget(generated, targetId, targetCard);
                if (trade)
                {
                    if (play != null) Enqueue(play);
                    return;
                }
                if (play != null || generated != null) return;
                if (type == "POWER" && targetId > 0)
                {
                    var owner = _blocks.FirstOrDefault(b => b.Play?.EntityId == id && b.Play.Player == player).Play;
                    if (owner?.TargetEntityId == targetId)
                    {
                        // Each POWER can apply the spell again (e.g. golden Balinda).
                        // Keep a separate observation even when PLAY was drained on an earlier poll.
                        if (owner.Kind == "cast")
                            Enqueue(new Event { Kind = "resolution", EntityId = id, CardId = owner.CardId,
                                Player = player, TargetEntityId = targetId, TargetCardId = targetCard, TargetPlayer = targetPlayer });
                        return;
                    }
                }
                // Recruit powers can play an ATTACK animation after the actual sacrifice.
                if (type == "ATTACK" && _gameTurn % 2 == 1) return;
                if (player > 0 && !string.IsNullOrEmpty(card)
                    && (type == "TRIGGER" || type == "PLAY" || type == "POWER" || type == "ATTACK")
                    && (type == "TRIGGER" || targetId > 0))
                {
                    Enqueue(new Event { Kind = type == "TRIGGER" ? "trigger"
                            : type == "ATTACK" ? "attack" : "target",
                        Node = node, Result = result, Aura = type == "TRIGGER" ? TriggerCredit(line, player, id) : null,
                        EntityId = id, CardId = card, EffectCardId = ReEffect.Match(block.Groups["rest"].Value).Groups[1].Value,
                        TargetEntityId = targetId, TargetCardId = targetCard, TargetPlayer = targetPlayer,
                        Player = player, At = _lineTime });
                }
                return;
            }

            if (line.StartsWith("BLOCK_START ", StringComparison.Ordinal))
            {
                // Every BLOCK_END must have a corresponding start, even for numeric actors and DEATHS.
                var numeric = NumericBlock.Match(line);
                int.TryParse(numeric.Groups[2].Value, out int id);
                _ents.TryGetValue(id, out var actor);
                var generated = GeneratedSpell(numeric.Groups[1].Value, id, actor);
                _blocks.Push((id, actor?.CardId, actor?.Controller ?? 0, numeric.Groups[1].Value, null, null,
                    generated, generated?.Node ?? 0, null));
                return;
            }

            if (_gameTurn % 2 == 1) ReadAbsorb(line);
            if (ReadSpellLine(line)) return;

            Match m = ReCreating.Match(line);
            if (m.Success)
            {
                // Reconnects, combat copies, shop rolls and Discover options can all
                // create premium entities. Only a nested triple check creates a triple.
                string created = m.Groups[2].Value;
                var e = new Ent { CardId = created, TripleCandidate = _gameTurn % 2 == 1 &&
                    IsGoldenCard(created) && _blocks.Any(b => b.Kind == "TRIGGER" && b.Card == "TB_BaconShop_3ofKindChecke") };
                _currentId = int.Parse(m.Groups[1].Value);
                _ents[_currentId] = e;
                _current = e;
                return;
            }

            if (line.StartsWith("CHANGE_ENTITY ", StringComparison.Ordinal))
            {
                var change = ReTransform.Match(line);
                if (change.Success) Transform(change);
                return;
            }

            m = ReUpdateBr.Match(line);
            if (!m.Success) m = ReUpdatePlain.Match(line);
            if (m.Success)
            {
                int id = int.Parse(m.Groups[1].Value);
                if (!_ents.TryGetValue(id, out Ent e)) _ents[id] = e = new Ent();
                // the trailing CardID is the truth (the bracket may still show the shop's blank id)
                if (m.Groups.Count > 2 && m.Groups[2].Success && m.Groups[2].Value.Length > 0)
                    e.CardId = m.Groups[2].Value;
                _current = e; _currentId = id;
                return;
            }

            m = ReTagChange.Match(line);
            if (m.Success)
            {
                int id = int.Parse(m.Groups[1].Value);
                string tag = m.Groups[2].Value, value = m.Groups[3].Value;
                if (!_ents.TryGetValue(id, out Ent e)) _ents[id] = e = new Ent();
                _current = e; _currentId = id;
                Match z = ReBracketZone.Match(line);                       // the bracket is the pre-state
                int from = z.Success ? ZoneId(z.Groups[1].Value) : e.Zone;
                Match c = ReBracketCard.Match(line);
                if (c.Success && c.Groups[1].Value.Length > 0 && e.CardId.Length == 0) e.CardId = c.Groups[1].Value;
                Match owner = ReEntityPlayer.Match(line);
                if (owner.Success && int.TryParse(owner.Groups[1].Value, out int ownerId)) e.Controller = ownerId;

                if (tag == "ZONE")
                {
                    Move(id, e, from, value);
                }
                else if (tag == "CONTROLLER") e.Controller = int.TryParse(value, out int ctrl) ? ctrl : e.Controller;
                else if (tag == "CARDTYPE") e.Type = CardTypeId(value);
                ReadEffectTag(e, id, tag, value, false);
                if (IsObservedCardTag(tag) && int.TryParse(value, out int newValue))
                {
                    int? oldValue = e.Tags.TryGetValue(tag, out int known) ? known : null;
                    e.Tags[tag] = newValue;
                    // After removal the descriptor still says PLAY while the
                    // engine clears and restores the old offer's tags.
                    if (e.Zone != RemovedFromGame && oldValue != newValue && !string.IsNullOrEmpty(e.CardId))
                    {
                        var source = _blocks.Count > 0 ? _blocks.Peek() : default;
                        Enqueue(new Event { Kind = "change", EntityId = source.Id,
                            CardId = !string.IsNullOrEmpty(source.Card) ? source.Card : e.CardId,
                            Player = source.Player, TargetEntityId = id,
                            TargetCardId = e.CardId, TargetPlayer = e.Controller,
                            TargetShop = _gameTurn % 2 == 1 && e.ShopOffer,
                            Tag = tag, OldValue = oldValue, NewValue = newValue, At = _lineTime });
                    }
                }
                return;
            }

            m = ReBareTag.Match(line);
            if (m.Success && _current != null)
            {
                string tag = m.Groups[1].Value, value = m.Groups[2].Value;
                Ent e = _current;
                if (tag == "ZONE")
                {
                    // a fresh entity's home, printed right after its creation
                    e.Zone = ZoneId(value);
                }
                else if (tag == "CONTROLLER") e.Controller = int.TryParse(value, out int ctrl) ? ctrl : e.Controller;
                else if (tag == "CARDTYPE") e.Type = CardTypeId(value);
                else if (tag == "PREMIUM") e.Premium = value == "1";
                else if (tag == "BACON_TRIPLED_BASE_MINION_ID" && e.TripleCandidate) int.TryParse(value, out e.TripleBase);
                if (e.TripleCandidate && e.Premium && e.Zone == 3 && e.Type == 4 && e.Controller > 0 && e.TripleBase > 0 &&
                    _blocks.Any(b => b.Card == "TB_BaconShop_3ofKindChecke" && b.Player == e.Controller))
                {
                    e.TripleCandidate = false;
                    Enqueue(new Event { Kind = "triple", EntityId = _currentId, CardId = e.CardId,
                        Player = e.Controller, Tag = "BACON_TRIPLED_BASE_MINION_ID", NewValue = e.TripleBase });
                }
                ReadEffectTag(e, _currentId, tag, value, true);
                if (IsObservedCardTag(tag) && int.TryParse(value, out int initial)) e.Tags[tag] = initial;
            }
        }

        private static bool IsObservedCardTag(string tag) => tag is
            "ATK" or "HEALTH" or "DAMAGE" or "ARMOR" or "DIVINE_SHIELD" or
            "TAUNT" or "WINDFURY" or "POISONOUS" or "VENOMOUS" or "REBORN" or "STEALTH";

        /// <summary>A zone move read off a TAG_CHANGE: the bracket carried the old zone, the
        /// value carries the new one. The action is the pair.</summary>
        private void Move(int id, Ent e, int from, string toName)
        {
            int to = ZoneId(toName);
            if (_gameTurn % 2 == 1 && (from == 1 || e.ShopOffer) && e.Type == 4 && to is 3 or 5) ShopDeparture(id, e, to);
            if (to != 1) e.ShopOffer = false;
            e.Zone = to;
            if (from == 1 && (to == 4 || to == 5) && e.Type == 4)
            {
                // SETASIDE also handles trades, refreshes, triples and combat copy cleanup.
                // A real recruit-phase sacrifice resolves in a DEATHS block.
                if (to == 4 && (_gameTurn == 0 || _blocks.Any(b => b.Kind == "DEATHS")))
                {
                    var cause = _blocks.FirstOrDefault(b => b.Kind is "PLAY" or "POWER" or "TRIGGER" && !string.IsNullOrEmpty(b.Card));
                    Enqueue(new Event { Kind = "death", EntityId = id, CardId = e.CardId, Player = e.Controller, EffectCardId = cause.Card });
                }
                return;
            }
            if (to == 1 && from != 3 && e.Type == 4)
            {
                Emit("summon", id, e);
                return;
            }
            if (from != 3) return;                          // only moves out of the hand are actions
            if (e.Type == 5 || to == 1)
            {
                var play = _blocks.FirstOrDefault(b => b.Id == id && b.Play != null).Play;
                if (play != null)
                {
                    // Both PLAY and GRAVEYARD can still carry the old zone=HAND in the log.
                    if (play.Kind != "target") return;
                    play.Kind = e.Type == 5 ? "cast" : "played";
                    if (string.IsNullOrEmpty(play.CardId)) play.CardId = e.CardId;
                    if (play.Player == 0) play.Player = e.Controller;
                    if (play.Kind == "cast")
                        play.Spell = new(Script(e, 1), Script(e, 2), new());
                    Enqueue(play);
                    return;
                }
            }
            if (e.Type == 5)
            {
                Emit("cast", id, e);
                return;
            }
            if (to == 1) Emit("played", id, e);
            else if (_gameTurn == 0 && (to == 4 || to == 5)) Emit("sold", id, e);
        }

        private static bool IsGoldenCard(string card) => card.EndsWith("_G", StringComparison.Ordinal) ||
            card.StartsWith("TB_BaconUps_", StringComparison.Ordinal);

        private void Transform(Match change)
        {
            string descriptor = change.Groups["entity"].Value;
            if (!int.TryParse(descriptor.Length == 0 ? change.Groups["id"].Value :
                ReEntityId.Match(descriptor).Groups[1].Value, out int id)) return;
            if (!_ents.TryGetValue(id, out var entity)) _ents[id] = entity = new Ent();
            string next = change.Groups["card"].Value;
            string previous = ReEntityCard.Match(descriptor).Groups[1].Value;
            if (previous.Length == 0) previous = entity.CardId;
            bool duplicate = entity.CardId == next;
            if (int.TryParse(ReEntityPlayer.Match(descriptor).Groups[1].Value, out int controller)) entity.Controller = controller;
            _current = entity; _currentId = id;
            entity.CardId = next;
            entity.TripleCandidate = false;
            if (duplicate || _gameTurn % 2 != 1 || previous.Length == 0 || IsGoldenCard(previous) || !IsGoldenCard(next)) return;
            var cause = _blocks.FirstOrDefault(b => b.Kind is "POWER" or "TRIGGER" or "PLAY" && !string.IsNullOrEmpty(b.Card));
            if (cause.Player <= 0 || cause.Card is "TB_BaconShop_3ofKindChecke" or "TB_BaconShop_8P_PlayerE") return;
            // A chameleon copying a different golden minion is not gilding. Older
            // BaconUps IDs do not share the base name: require a known gild effect.
            if (next != previous + "_G" && !(next.StartsWith("TB_BaconUps_", StringComparison.Ordinal) &&
                cause.Card is "BG28_830" or "BG26_813t" or "TB_BaconShop_HP_046" or "BG25_034" or "BG25_034_G" or
                    "EBG_Spell_017" or "BG34_Treasure_955" or "BG24_Reward_719t" or "BGS_Treasures_016")) return;
            bool shop = cause.Card is "BG28_830" or "BGS_Treasures_037" or "BG33_Reward_013" or "BG34_Giant_038";
            Enqueue(new Event { Kind = "gild", EntityId = cause.Id, CardId = cause.Card, Player = cause.Player,
                TargetEntityId = id, TargetCardId = previous + "_G", TargetPlayer = entity.Controller,
                Tag = shop ? "shop" : null });
        }

        private void Emit(string kind, int id, Ent e)
        {
            Enqueue(new Event { Kind = kind, EntityId = id, CardId = e.CardId, Player = e.Controller });
        }

        private void Enqueue(Event action)
        {
            if (Events.Count >= 16384) Events.Dequeue();
            if (_gameTurn % 2 == 1 && action.Chain == 0)
            {
                // TRIGGER is reported on entry, generated POWER on exit. Their IDs
                // are allocated on entry so even earlier outputs can point back.
                foreach (var block in _blocks)
                {
                    if (block.Play != null) { action.Chain = block.Play.Chain; break; }
                    if (action.Parent == 0 && block.Node != 0 && block.Node != action.Node && block.Player == action.Player)
                        action.Parent = block.Node;
                }
                if (action.Chain == 0) action.Node = action.Parent = 0;
                else if (action.Kind == "trigger" && action.Parent != 0 && action.Parent == _announcedBy)
                    action.CastEntity = _announcedSpell;
            }
            if (action.Kind == "trigger" && action.CardId?.StartsWith("BG_ShopBuff", StringComparison.Ordinal) == true &&
                action.CardId.EndsWith("_Ench", StringComparison.Ordinal) && _ents.TryGetValue(action.EntityId, out var enchant))
                action.Shop = new(Script(enchant, 1), Script(enchant, 2));
            action.GameTurn = _gameTurn;
            action.At = _lineTime;
            Events.Enqueue(action);
        }

        private const int RemovedFromGame = 7;
        private static int ZoneId(string name)
        {
            switch (name)
            {
                case "PLAY": return 1;
                case "DECK": return 2;
                case "HAND": return 3;
                case "GRAVEYARD": return 4;
                case "SETASIDE": return 5;
                case "SECRET": return 6;
                case "REMOVEDFROMGAME": return RemovedFromGame;
                default: return 0;
            }
        }

        /// <summary>The log spells CARDTYPE as a name — MINION, SPELL, HERO — the walk's ids.</summary>
        private static int CardTypeId(string name)
        {
            switch (name)
            {
                case "GAME": return 1;
                case "PLAYER": return 2;
                case "HERO": return 3;
                case "MINION": return 4;
                case "SPELL": return 5;
                case "ENCHANTMENT": return 6;
                default: return 0;
            }
        }
    }
}
