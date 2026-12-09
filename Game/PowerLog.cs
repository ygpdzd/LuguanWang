using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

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
    ///   minion  HAND→GRAVEYARD / SETASIDE    = 卖出 (sold)
    ///   spell   HAND→anything else           = 施放 (cast — tavern spells leave by resolving)
    ///   a "_G" minion appearing in HAND      = 升金 (two copies became golden)
    /// Shop chrome (DragBuy / DragSell / reroll buttons) also speaks BlockType=PLAY, which is
    /// exactly why this parser never reads blocks — pure zone transitions cannot mistake them.
    /// </summary>
    internal sealed class PowerLogTailer
    {
        public sealed class Event
        {
            public string Kind;        // played | sold | cast | golden
            public int EntityId;
            public string CardId;
            public int Player;
            public DateTime At;
        }

        /// <summary>Actions parsed since the last drain, oldest first.</summary>
        public readonly Queue<Event> Events = new Queue<Event>();

        private readonly Action<string> _log;

        private string _dir;               // the newest session directory, when found
        private string _file;              // the Power*.log being tailed
        private FileStream _stream;
        private long _pos;
        private string _carry;             // a partial line, waiting for its newline
        private readonly Decoder _decode = Encoding.UTF8.GetDecoder();
        private readonly Dictionary<int, Ent> _ents = new Dictionary<int, Ent>();
        private Ent _current;              // the entity the bare "tag=" lines belong to
        private int _currentId;

        private sealed class Ent
        {
            public string CardId = "";
            public int Type;               // CARDTYPE: 4 minion, 5 spell
            public int Controller;
            public int Zone;               // last seen ZONE
            public bool GoldenLogged;      // one 升金 event per entity, however many updates
        }

        public PowerLogTailer(Action<string> log) { _log = log; }

        // ── the grammar ──────────────────────────────────────────────────────────────────────
        private static readonly Regex ReCreating =
            new Regex(@"FULL_ENTITY - Creating ID=(\d+) CardID=(\S*)", RegexOptions.Compiled);
        private static readonly Regex ReUpdateBr =
            new Regex(@"(?:FULL_ENTITY|SHOW_ENTITY) - Updating \[[^\]]*?id=(\d+)[^\]]*?\](?: CardID=(\S+))?", RegexOptions.Compiled);
        private static readonly Regex ReUpdatePlain =
            new Regex(@"(?:FULL_ENTITY|SHOW_ENTITY) - Updating Entity=(\d+) CardID=(\S+)", RegexOptions.Compiled);
        private static readonly Regex ReTagChange =
            new Regex(@"TAG_CHANGE Entity=\[[^\]]*?id=(\d+)[^\]]*?\] tag=(\w+) value=([-\w]+)", RegexOptions.Compiled);
        private static readonly Regex ReBracketZone =
            new Regex(@"id=\d+[^\]]*?zone=(\w+)", RegexOptions.Compiled);
        private static readonly Regex ReBracketCard =
            new Regex(@"id=\d+[^\]]*?cardId=(\S+?) player", RegexOptions.Compiled);
        private static readonly Regex ReBareTag =
            new Regex(@"^\s*tag=(\w+) value=([-\w]+)\s*$", RegexOptions.Compiled);

        /// <summary>Parse whatever the log has grown since the last pump. Called once per poll —
        /// the walk and the log advance together, and the recorder drains on the same beat.</summary>
        public void Pump()
        {
            try
            {
                if (!_attached)
                {
                    string dir = NewestSession();
                    if (dir == null) return;
                    if (dir != _dir) { CloseFile(); _dir = dir; _ents.Clear(); _current = null; _currentId = 0; }

                    string file = CurrentFile(dir);
                    if (file == null) return;
                    if (file != _file) { CloseFile(); _file = file; _pos = 0; _carry = null; _ents.Clear(); _current = null; _currentId = 0; }
                }

                if (_stream == null)
                {
                    _stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    _pos = 0;
                }
                if (_stream.Length < _pos) { _pos = 0; _carry = null; }   // rewritten from scratch

                _stream.Seek(_pos, SeekOrigin.Begin);
                int avail = (int)(_stream.Length - _pos);
                if (avail == 0) return;
                byte[] raw = new byte[avail];
                if (_stream.Read(raw, 0, avail) != avail) return;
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
                foreach (string line0 in text.Substring(0, nl).Split('\n')) Parse(line0);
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
            _dir = "?"; _file = path; _pos = 0; _carry = null; _ents.Clear(); _current = null; _currentId = 0;
        }

        private bool _attached;

        private string NewestSession()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Blizzard", "Hearthstone", "Logs");
            try
            {
                if (!Directory.Exists(root)) return null;
                string best = null; DateTime bestT = DateTime.MinValue;
                foreach (string d in Directory.GetDirectories(root, "Hearthstone_*"))
                {
                    DateTime t = Directory.GetLastWriteTime(d);
                    if (t > bestT) { bestT = t; best = d; }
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

        private void Parse(string raw)
        {
            // One channel only: PowerTaskList echoes GameState's events and would double every count.
            int dash = raw.IndexOf("GameState.DebugPrintPower() - ", StringComparison.Ordinal);
            if (dash < 0) return;
            string line = raw.Substring(dash + "GameState.DebugPrintPower() - ".Length).TrimEnd('\r');

            if (line.StartsWith("CREATE_GAME")) { _ents.Clear(); _current = null; _currentId = 0; return; }

            Match m = ReCreating.Match(line);
            if (m.Success)
            {
                var e = new Ent { CardId = m.Groups[2].Value };
                _currentId = int.Parse(m.Groups[1].Value);
                _ents[_currentId] = e;
                _current = e;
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

                if (tag == "ZONE") Move(id, e, from, value);
                else if (tag == "CONTROLLER") e.Controller = int.TryParse(value, out int ctrl) ? ctrl : e.Controller;
                else if (tag == "CARDTYPE") e.Type = CardTypeId(value);
                else if (tag == "PREMIUM" && value == "1" && e.CardId.EndsWith("_G", StringComparison.Ordinal)) Golden(id, e);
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
                    if (e.Zone == 3 && e.CardId.EndsWith("_G", StringComparison.Ordinal)) Golden(_currentId, e);
                }
                else if (tag == "CONTROLLER") e.Controller = int.TryParse(value, out int ctrl) ? ctrl : e.Controller;
                else if (tag == "CARDTYPE") e.Type = CardTypeId(value);
                else if (tag == "PREMIUM" && value == "1" && e.CardId.EndsWith("_G", StringComparison.Ordinal)) Golden(_currentId, e);
            }
        }

        /// <summary>A zone move read off a TAG_CHANGE: the bracket carried the old zone, the
        /// value carries the new one. The action is the pair.</summary>
        private void Move(int id, Ent e, int from, string toName)
        {
            int to = ZoneId(toName);
            e.Zone = to;
            if (from != 3) return;                          // only moves out of the hand are actions
            if (e.Type == 5)                                // a spell resolving is a cast, wherever it lands
            {
                Emit("cast", id, e);
                return;
            }
            if (to == 1) Emit("played", id, e);
            else if (to == 4 || to == 5) Emit("sold", id, e);
        }

        private void Golden(int id, Ent e)
        {
            if (e.GoldenLogged) return;
            e.GoldenLogged = true;
            Emit("golden", id, e);
        }

        private void Emit(string kind, int id, Ent e)
        {
            if (Events.Count > 4000) Events.Dequeue();      // an unread queue must not grow forever
            Events.Enqueue(new Event { Kind = kind, EntityId = id, CardId = e.CardId, Player = e.Controller, At = DateTime.Now });
        }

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
