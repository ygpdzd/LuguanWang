using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace LuguanWang.Game
{
    /// <summary>One lobby player: who they are, whose portrait sits on the leaderboard tile, and
    /// what tavern tier they are on. The hero id is the game's own card id (skin/gold normalized),
    /// which the codex maps to a snapshot card through its externalId.</summary>
    public sealed class PlayerInfo
    {
        public int PlayerId;
        public string Name;
        public string HeroCardId;
        public int Tier;          // PLAYER_TECH_LEVEL
        public int Place;         // PLAYER_LEADERBOARD_PLACE
        public bool Local;
        public bool CurrentOpponent;
        public int TeammateId;    // BACON_DUO_TEAMMATE_PLAYER_ID; 0 in solos
        public bool Dead;         // hero health spent: the game keeps the seat on the board
    }

    /// <summary>One minion of an opponent's last board, as the fight's copies showed it.</summary>
    public sealed class MinionInfo
    {
        public string CardId;     // the entity's own card id (a golden one for a golden minion)
        public int Attack, Health;
        public bool Golden;
        public int Position;
    }

    /// <summary>
    /// One reading of the live Hearthstone client, or null when no Battlegrounds match runs.
    ///
    /// Everything here is what the codex needs to become a match companion: the lobby's minion
    /// types (the game keeps the available list; the ban is the complement), the shop turn, the
    /// local player's running counters (法强, 鲜血宝石, 元素, 金币), and the lobby itself —
    /// every player's name, hero and tavern tier, plus the board each opponent last fought us with.
    /// </summary>
    public sealed class MatchState
    {
        public bool Live;
        /// <summary>The player-facing shop turn: odd client turns are the shop, even ones the fight,
        /// and both map to the same number ((tag + 1) / 2) — the way the game numbers the round.</summary>
        public int Turn;
        public bool Combat;
        /// <summary>The lobby's minion types, as Tribes keys ("Beast"…). 全能 is always in: the game's
        /// own list is m_availableRacesInBattlegrounds<b>ExcludingAmalgam</b>.</summary>
        public readonly List<string> Available = new List<string>();
        /// <summary>The complement: the eleven types the lobby did not get.</summary>
        public readonly List<string> Banned = new List<string>();
        /// <summary>True once any seat announces a duos teammate.</summary>
        public bool Duos;

        // ── the local player's counters (tags on the Player entity, as the old toolkit reads them) ──
        public int Tier;                       // own tavern tier (PLAYER_TECH_LEVEL)
        public int SpellAttack, SpellHealth;   // TAVERN_SPELL_*_INCREASE: 法强
        public int GemAttack, GemHealth;       // BACON_BLOODGEMBUFF_*: 鲜血宝石, on top of the gem's own +1/+1
        public int ElementalAttack, ElementalHealth;
        public int Gold, MaxGold, GoldNextTurn;

        // ── the lobby ───────────────────────────────────────────────────────────────────────────
        public readonly List<PlayerInfo> Players = new List<PlayerInfo>();
        public int OpponentPlayerId;
        /// <summary>The seat the local player reads its counters from — the controller id every
        /// zone check compares against (hand, play).</summary>
        public int LocalPlayerId;
        /// <summary>Per player id, the board they last brought to a fight against us. Only players
        /// who have actually fought appear; a fresh lobby has none.</summary>
        public readonly Dictionary<int, List<MinionInfo>> LastBoards = new Dictionary<int, List<MinionInfo>>();

        /// <summary>One card in the local player's hand, for the play log's per-turn diff.</summary>
        public sealed class HandCard
        {
            public int EntityId;
            public string CardId;
            public int Cost;
            public bool Spell;         // a tavern spell is cast, not placed — the recorder needs to know
        }
        /// <summary>The local player's hand as this walk saw it. Minions and spells only —
        /// enchantments and helpers never survive the entity walk's classification.</summary>
        public readonly List<HandCard> Hand = new List<HandCard>();
        /// <summary>Where every local minion/spell entity sits this walk (entity id → zone).
        /// A card that left the hand between two polls is classified by where it went:
        /// play = played, graveyard/setaside = sold or cast, nowhere = upgraded in place.</summary>
        public readonly Dictionary<int, int> LocalZones = new Dictionary<int, int>();

        /// <summary>What decides whether the wall is rebuilt: only the lobby's types reach it.</summary>
        public string WallKey() => Live ? "w" + string.Join(",", Available) : "";

        /// <summary>What decides whether the header (对局 row and 对手 strip) is rebuilt. Every fact
        /// the two show, so a change here is a change on screen — and nothing else reaches this.</summary>
        public string HeaderKey()
        {
            if (!Live) return "";
            var sb = new StringBuilder(256).Append(Turn).Append('/').Append(Combat ? 1 : 0).Append('/').Append(Duos ? 1 : 0).Append('/').Append(Tier)
                .Append('/').Append(SpellAttack).Append('/').Append(SpellHealth)
                .Append('/').Append(GemAttack).Append('/').Append(GemHealth)
                .Append('/').Append(ElementalAttack).Append('/').Append(ElementalHealth)
                .Append('/').Append(Gold).Append('/').Append(MaxGold).Append('/').Append(GoldNextTurn)
                .Append('/').Append(OpponentPlayerId);
            foreach (var p in Players)
                sb.Append('|').Append(p.PlayerId).Append(',').Append(p.HeroCardId).Append(',').Append(p.Tier)
                  .Append(',').Append(p.Place).Append(',').Append(p.Local ? 1 : 0).Append(',').Append(p.CurrentOpponent ? 1 : 0)
                  .Append(',').Append(p.TeammateId).Append(',').Append(p.Dead ? 1 : 0).Append(',').Append(p.Name);
            foreach (var kv in LastBoards)
            {
                sb.Append('~').Append(kv.Key).Append(':');
                foreach (var mn in kv.Value)
                    sb.Append(mn.CardId).Append(',').Append(mn.Attack).Append(',').Append(mn.Health)
                      .Append(',').Append(mn.Golden ? 1 : 0).Append(',').Append(mn.Position).Append(';');
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Reads the match state out of the client's memory, the way the old toolkit's GameReader does
    /// but only what the codex shows:
    ///
    /// <para>• GameState.s_instance.m_availableRacesInBattlegroundsExcludingAmalgam — the lobby's
    /// minion types as TAG_RACE ids.</para>
    /// <para>• m_gameEntity's tag 20 (TAG_TURN) and 3533 (BACON_COMBAT_SETUP — the fight window the
    /// last boards are captured inside).</para>
    /// <para>• m_playerMap — the Player entities: tavern tier, leaderboard place, the counters, and
    /// which side is local. m_playerInfoMap — names and hero card ids.</para>
    /// <para>• m_entityMap, walked with a per-entity cache (only a card id and a few tags per
    /// entity, enchantments skipped after one look) — this is where an opponent's fight board
    /// lives: the fight's copies carry COPIED_FROM_ENTITY_ID while the setup tag is up.</para>
    ///
    /// <para>Attach is the expensive part (the Mono class cache walk, about a second); it happens
    /// once per client process, and a client that closed and came back is a new pid and re-attached.
    /// Every call fails soft: anything unreadable becomes "no match".</para>
    /// </summary>
    internal sealed class MatchReader : IDisposable
    {
        // Tag ids: the same numbering HearthDb holds (the old toolkit's Tags table, in Seams.cs).
        private const int TagTurn = 20, TagDamage = 44, TagHealth = 45, TagZone = 49,
            TagController = 50, TagPremium = 12, TagAtk = 47, TagZonePosition = 263,
            TagCardType = 202, TagCopiedFrom = 1565, TagCombatSetup = 3533,
            TagPlace = 1373, TagTechLevel = 1377,
            TagPlayerId = 30,              // on a hero entity: the seat it belongs to
            TagTeammate = 2939,            // BACON_DUO_TEAMMATE_PLAYER_ID
            TagNextOpponent = 1360,        // on the local Player: the fight ahead
            TagNextOpponentMate = 2988;    // …and in duos, the teammate that fights too
        private const int CardTypeGame = 1, CardTypePlayer = 2, CardTypeHero = 3,
            CardTypeMinion = 4, CardTypeSpell = 5, CardTypeEnchantment = 6, CardTypeHoverTarget = 22;
        private const int ZonePlay = 1, ZoneHand = 3, ZoneGraveyard = 4, ZoneSetAside = 5, SideFriendly = 1;
        // The local player's counters, from the old toolkit's MatchEffects (its tag ids, verified live there).
        private const int SpellAttack = 3989, SpellHealth = 3990;
        private const int GemAttack = 1844, GemHealth = 2827;
        private const int ElementalAttack = 4002, ElementalHealth = 4001;
        private const int TagResources = 26, TagMaxGold = 3148, TagGoldNextTurn = 4286;
        // TagResources (26) is also COST on a card entity — the play log reads it as such.

        private readonly Action<string> _log;
        private Mem _mem;
        private Mono _mono;
        private int _pid;
        private bool _statics;

        // The entity walk. A late game holds 500-800 live entities, most of them buff enchantments
        // and combat copies no feature reads. Each is classified once and remembered for the life
        // of the game object: enchantments and helpers are never read again; a minion's card id is
        // read once (the client's GC never moves a string) and its tags fresh each walk.
        private sealed class Ent
        {
            public long Obj;
            public long Str;        // m_cardIdInternal's string pointer at the last read
            public string CardId;
            public bool Skip;
        }
        private readonly Dictionary<int, Ent> _entities = new Dictionary<int, Ent>();
        private int _offCardId, _offTags, _offValues, _offEntries, _offCount;
        private bool _offsets;

        // Fight-board capture: while BACON_COMBAT_SETUP is up, each opposing minion joins the board
        // the first walk it is seen in; summons made during the fight arrive later and are missed,
        // which is the trade the old toolkit makes for a board that reads as it was fought.
        private bool _setupWas;
        private readonly Dictionary<int, HashSet<int>> _seen = new Dictionary<int, HashSet<int>>();
        private readonly Dictionary<int, List<MinionInfo>> _boards = new Dictionary<int, List<MinionInfo>>();
        private long _gameFor;

        // Seat latches, the same ones the old toolkit keeps: a tier can transiently read 0 while the
        // client swaps hero entities, death is permanent, and the teammate link rides any entity.
        private readonly Dictionary<int, int> _tiers = new Dictionary<int, int>();
        private readonly HashSet<int> _dead = new HashSet<int>();
        private readonly Dictionary<int, int> _teammate = new Dictionary<int, int>();

        public MatchReader(Action<string> log) { _log = log; }

        public void Dispose() => Detach();

        private void Detach()
        {
            _mem?.Dispose();
            _mem = null; _mono = null; _pid = 0; _statics = false;
            _entities.Clear(); _offsets = false;
            _setupWas = false; _seen.Clear(); _boards.Clear();
            _offsetsTried = false;
            _tiers.Clear(); _dead.Clear(); _teammate.Clear();
        }

        /// <summary>The current match, or null when Hearthstone is not running, cannot be read, or
        /// no Battlegrounds game is up.</summary>
        public MatchState Read()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("Hearthstone")
                    .Concat(Process.GetProcessesByName("HearthstoneBeta"))
                    .OrderBy(p => p.StartTime)
                    .ToArray();
                if (procs.Length == 0) { Detach(); return null; }
                using (procs[0])
                {
                    if (_mem == null || _pid != procs[0].Id || !_statics)
                    {
                        Detach();
                        Attach(procs[0]);
                        if (_log != null) _log("match reader: attached pid " + _pid + ", statics " + _statics);
                    }
                    if (_mono == null || !_statics) return null;

                    Mono m = _mono;
                    long gs = m.StaticObj("GameState", "s_instance");
                    if (gs == 0) { _setupWas = false; return null; }
                    // A new game object is a new match: the entity cache, the boards and the fight
                    // windows all belonged to the old one (a rejoin makes the client build anew).
                    if (_gameFor != gs)
                    {
                        _gameFor = gs;
                        _entities.Clear();
                        _offsets = false;
                        _seen.Clear();
                        _boards.Clear();
                        _setupWas = false;
                        _offsetsTried = false;
                        _tiers.Clear(); _dead.Clear(); _teammate.Clear();
                    }

                    var state = new MatchState();
                    foreach (int race in m.IntList(m.Obj(gs, "m_availableRacesInBattlegroundsExcludingAmalgam")))
                    {
                        string key = TribesKey(race);
                        if (key != null && !state.Available.Contains(key)) state.Available.Add(key);
                    }
                    // A Battlegrounds game is created with its types; a Standard game never has this
                    // list, and a BG game still in its hero pick has it already.
                    if (state.Available.Count == 0) return null;
                    state.Live = true;

                    long gameEntity = m.Obj(gs, "m_gameEntity");

                    // Entity offsets first — everything below (turn, counters, seats, boards) reads
                    // through them. The game entity usually answers; when its fields refuse, fall
                    // through the players and then the entity map, Entity being the base of all.
                    if (!_offsets)
                    {
                        bool resolved = gameEntity != 0 && ResolveOffsets(m, gameEntity, "game entity");
                        if (!resolved)
                            foreach (var kv in m.IntMap(m.Obj(gs, "m_playerMap")))
                                if (kv.Value != 0 && ResolveOffsets(m, kv.Value, "player " + kv.Key)) { resolved = true; break; }
                        if (!resolved)
                            foreach (var kv in m.IntMap(m.Obj(gs, "m_entityMap")))
                                if (kv.Value != 0 && ResolveOffsets(m, kv.Value, "entity " + kv.Key)) { resolved = true; break; }
                    }

                    int setup = 0;
                    if (gameEntity != 0)
                    {
                        var gameTags = Tags(m, gameEntity);
                        if (gameTags.TryGetValue(TagTurn, out int t) && t > 0)
                        {
                            state.Turn = (t + 1) / 2;
                            state.Combat = t % 2 == 0;
                        }
                        gameTags.TryGetValue(TagCombatSetup, out setup);
                    }

                    // ── the players ────────────────────────────────────────────────────────────
                    // m_playerMap only holds the seats the client has built Player objects for —
                    // observed live in a lobby of eight it carries two (ours and the seat we face),
                    // so the lobby itself is read off the hero entities below, the way the old
                    // toolkit's recorder does. What only a Player object knows stays here: who is
                    // local, what we hold (法强, 宝石, 金币), and whom we fight next (duos included).
                    int mapOpponent = 0, nextOpponent = 0, nextOpponentMate = 0;
                    foreach (var kv in m.IntMap(m.Obj(gs, "m_playerMap")))
                    {
                        long player = kv.Value;
                        if (player == 0) continue;
                        var tags = Tags(m, player);
                        long local = m.FieldAddr(player, "m_local");
                        long side = m.FieldAddr(player, "m_side");
                        // The client sometimes drops m_local on the friendly Player during the
                        // lobby transition. The watched side remains authoritative in that case.
                        bool isLocal = (local != 0 && (m.M.I32(local) & 0xFF) != 0)
                            || (side != 0 && m.M.I32(side) == SideFriendly);
                        if (isLocal)
                        {
                            state.LocalPlayerId = kv.Key;
                            if (tags.TryGetValue(TagNextOpponent, out int nx) && nx > 0) nextOpponent = nx;
                            if (tags.TryGetValue(TagNextOpponentMate, out int nxm) && nxm > 0) nextOpponentMate = nxm;
                            tags.TryGetValue(SpellAttack, out state.SpellAttack);
                            tags.TryGetValue(SpellHealth, out state.SpellHealth);
                            tags.TryGetValue(GemAttack, out state.GemAttack);
                            tags.TryGetValue(GemHealth, out state.GemHealth);
                            tags.TryGetValue(ElementalAttack, out state.ElementalAttack);
                            tags.TryGetValue(ElementalHealth, out state.ElementalHealth);
                            tags.TryGetValue(TagResources, out state.Gold);
                            tags.TryGetValue(TagMaxGold, out state.MaxGold);
                            tags.TryGetValue(TagGoldNextTurn, out state.GoldNextTurn);
                            if (tags.TryGetValue(TagTechLevel, out int lt)) state.Tier = lt;
                        }
                        else
                            mapOpponent = kv.Key;
                    }
                    if (nextOpponent > 0) state.OpponentPlayerId = nextOpponent;
                    else if (mapOpponent > 0) state.OpponentPlayerId = mapOpponent;

                    // ── the entity walk: the lobby seats, then the fight boards ────────────────
                    int entries = 0, named = 0, heroes = 0;
                    if (_offsets)
                    {
                        var live = new HashSet<int>();
                        foreach (var kv in m.IntMap(m.Obj(gs, "m_entityMap")))
                        {
                            if (kv.Value == 0) continue;
                            live.Add(kv.Key);
                            Walk(m, kv.Key, kv.Value);
                        }
                        if (_entities.Count > live.Count + 256)
                            foreach (int id in new List<int>(_entities.Keys))
                                if (!live.Contains(id)) _entities.Remove(id);

                        heroes = SeatsFromEntities(m, state);
                        CaptureBoards(state, setup);
                        CaptureHand(state);
                        // The HUD selects the player's own seat and counters through this flag.
                        // Seats are assembled from hero entities after the Player map is read.
                        foreach (var player in state.Players)
                            player.Local = player.PlayerId == state.LocalPlayerId;
                        // Every state carries the boards fought so far, not just this walk's: the
                        // strip shows "last time" between fights too, when nothing is being captured.
                        foreach (var kv in _boards)
                            state.LastBoards[kv.Key] = kv.Value;
                    }

                    // Names, from Battle.net presence. The roster's keys are not trusted to be
                    // player ids — the old toolkit never matched on them — so a name joins a seat
                    // through the normalized hero id; a key match answers first when the two agree.
                    var roster = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in m.IntMap(m.Obj(gs, "m_playerInfoMap")))
                    {
                        entries++;
                        try
                        {
                            string name = m.Str(kv.Value, "m_name");
                            string hero = NormHero(m.Str(m.Obj(kv.Value, "m_playerHero"), "m_cardIdInternal"));
                            if (!string.IsNullOrEmpty(name)) named++;
                            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(hero))
                                roster[hero] = name;
                            var byKey = state.Players.Find(p => p.PlayerId == kv.Key);
                            if (byKey == null)
                            {
                                byKey = new PlayerInfo
                                {
                                    PlayerId = kv.Key,
                                    Local = kv.Key == state.LocalPlayerId,
                                    HeroCardId = hero
                                };
                                state.Players.Add(byKey);
                            }
                            if (!string.IsNullOrEmpty(name) && string.IsNullOrEmpty(byKey.Name))
                                byKey.Name = name;
                            if (string.IsNullOrEmpty(byKey.HeroCardId))
                                byKey.HeroCardId = hero;
                        }
                        catch { }
                    }
                    foreach (var p in state.Players)
                        if (string.IsNullOrEmpty(p.Name) && !string.IsNullOrEmpty(p.HeroCardId)
                            && roster.TryGetValue(p.HeroCardId, out string nm))
                        { p.Name = nm; named++; }

                    // Whose fight is next: the local tags say it, and in duos the teammate rides
                    // along. The side-based answer from m_playerMap is the fallback.
                    state.Duos = _teammate.Count > 0;
                    if (nextOpponent > 0)
                        foreach (var p in state.Players)
                            p.CurrentOpponent = p.PlayerId == nextOpponent || p.PlayerId == nextOpponentMate;
                    else
                        foreach (var p in state.Players)
                            p.CurrentOpponent = p.PlayerId == mapOpponent;

                    LogLobby(state, entries, named, heroes);

                    foreach (string key in Ui.Codex.Tribes.Keys)
                        if (!state.Available.Contains(key)) state.Banned.Add(key);
                    return state;
                }
            }
            catch (Exception e)
            {
                if (_log != null) _log("match reader: " + e.Message);
                Detach();
                return null;
            }
        }

        private void Attach(Process process)
        {
            _mem = new Mem(process.Id);
            _mono = new Mono(_mem);
            _mono.Attach(process, "Assembly-CSharp");
            _statics = _mono.CalibrateStatics("BnetPresenceMgr", "s_instance");
            _pid = process.Id;
        }

        // The tribe ids are the game's TAG_RACE numbering, the same table the old toolkit's
        // TribeTally keeps; 全能 (26) never appears — the client's own list already excludes it.
        private static string TribesKey(int race)
        {
            switch (race)
            {
                case 20: return "Beast";
                case 15: return "Demon";
                case 24: return "Dragon";
                case 18: return "Elemental";
                case 17: return "Mech";
                case 14: return "Murloc";
                case 92: return "Naga";
                case 23: return "Pirate";
                case 43: return "Quilboar";
                case 11: return "Undead";
                case 126: return "Aberration";
                default: return null;
            }
        }

        // ── entities ────────────────────────────────────────────────────────────────────────────
        // Entity.m_cardIdInternal → a string; Entity.m_tags → EntityTags → Dictionary<int,int>.
        // The offsets are resolved once per game from the first entity that answers — the game
        // entity, then a Player, then anything in the map — Entity being the base of them all.
        // They must be settled BEFORE any Tags() call: the walk reads card ids at obj+_offCardId,
        // and a half-resolved state (tag offsets but cardId 0) made every id read garbage, which
        // silently emptied the seats and the boards while the counters kept working.

        private bool ResolveOffsets(Mono m, long entity, string src)
        {
            long card = m.FieldAddr(entity, "m_cardIdInternal");
            long tagsField = m.FieldAddr(entity, "m_tags");
            long tags = tagsField == 0 ? 0 : m.M.Ptr(tagsField);
            long valuesField = tags == 0 ? 0 : m.FieldAddr(tags, "m_values");
            long dict = valuesField == 0 ? 0 : m.M.Ptr(valuesField);
            long entries = dict == 0 ? 0 : m.FieldAddr(dict, "_entries");
            long count = dict == 0 ? 0 : m.FieldAddr(dict, "_count");
            if (card == 0 || tagsField == 0 || valuesField == 0 || entries == 0 || count == 0)
            {
                if (_log != null && !_offsetsTried)
                {
                    _offsetsTried = true;
                    _log("match reader: offsets refused from " + src
                        + " (card " + card + " tags " + tagsField + " values " + valuesField + ")");
                }
                return false;
            }
            _offCardId = (int)(card - entity);
            _offTags = (int)(tagsField - entity);
            _offValues = (int)(valuesField - tags);
            _offEntries = (int)(entries - dict);
            _offCount = (int)(count - dict);
            _offsets = true;
            if (_log != null) _log("match reader: entity offsets from " + src
                + ": cardId 0x" + _offCardId.ToString("X") + " tags 0x" + _offTags.ToString("X")
                + " values 0x" + _offValues.ToString("X"));
            return true;
        }

        private bool _offsetsTried;   // one refusal note per game, not one per poll

        private Dictionary<int, int> Tags(Mono m, long entity)
        {
            if (!_offsets) return _noTags;
            long dict = m.M.Ptr(m.M.Ptr(entity + _offTags) + _offValues);
            if (dict == 0) return _noTags;
            int lo = Math.Min(_offEntries, _offCount), hi = Math.Max(_offEntries + 8, _offCount + 4);
            var head = m.M.Bytes(dict + lo, hi - lo);
            if (head == null) return _noTags;
            long arr = BitConverter.ToInt64(head, _offEntries - lo);
            int n = BitConverter.ToInt32(head, _offCount - lo);
            if (arr == 0 || n <= 0 || n > 4096) return _noTags;
            var entries = m.M.Bytes(arr + 0x20, n * 16);   // Entry { hashCode, next, key, value }
            if (entries == null) return _noTags;
            var d = new Dictionary<int, int>(n);
            for (int i = 0; i < n; i++)
                if (BitConverter.ToInt32(entries, i * 16) >= 0)
                    d[BitConverter.ToInt32(entries, i * 16 + 8)] = BitConverter.ToInt32(entries, i * 16 + 12);
            return d;
        }

        /// <summary>One entity per walk: classify once, read the card id when its pointer changes,
        /// the tags every time it is walked. Enchantments, helpers, the game and players drop out
        /// for good — the walk only feeds the fight boards.</summary>
        private void Walk(Mono m, int id, long obj)
        {
            if (!_entities.TryGetValue(id, out Ent e) || e.Obj != obj)
                _entities[id] = e = new Ent { Obj = obj };
            if (e.Skip) return;
            if (e.Str == 0)
            {
                e.Str = m.M.Ptr(obj + _offCardId);
                e.CardId = m.Str(e.Str);
            }
            var tags = Tags(m, obj);
            if (tags.TryGetValue(TagCardType, out int type) &&
                (type == CardTypeEnchantment || type == CardTypeHoverTarget || type == CardTypeGame || type == CardTypePlayer))
                e.Skip = true;
        }

        /// <summary>While the setup tag is up, every opposing fight copy joins the board the first
        /// walk it is seen in; the finished board stays as that player's "last fought us with".</summary>
        private void CaptureBoards(MatchState state, int setup)
        {
            bool up = setup == 1;
            if (up && !_setupWas) _seen.Clear();
            _setupWas = up;
            if (!up) return;

            int opponent = state.OpponentPlayerId;
            if (opponent == 0) return;
            if (!_seen.TryGetValue(opponent, out var seen))
                _seen[opponent] = seen = new HashSet<int>();
            var board = new List<MinionInfo>();
            foreach (var kv in _entities)
            {
                var e = kv.Value;
                if (e.Skip || e.CardId == null) continue;
                var tags = Tags(_mono, e.Obj);
                if (!tags.TryGetValue(TagCardType, out int type) || type != CardTypeMinion) continue;
                if (!tags.TryGetValue(TagZone, out int zone) || zone != ZonePlay) continue;
                if (!tags.TryGetValue(TagController, out int ctrl) || ctrl != opponent) continue;
                if (!tags.ContainsKey(TagCopiedFrom)) continue;   // the fight's own copies only
                if (!seen.Add(kv.Key)) continue;                  // already on the board being built
                board.Add(new MinionInfo
                {
                    CardId = e.CardId,
                    Attack = tags.TryGetValue(TagAtk, out int atk) ? atk : 0,
                    Health = (tags.TryGetValue(TagHealth, out int hp) ? hp : 0) - (tags.TryGetValue(TagDamage, out int dmg) ? dmg : 0),
                    Golden = tags.TryGetValue(TagPremium, out int prem) && prem > 0,
                    Position = tags.TryGetValue(TagZonePosition, out int pos) ? pos : 0
                });
            }
            if (board.Count > 0)
            {
                board.Sort((a, b) => a.Position.CompareTo(b.Position));
                state.LastBoards[opponent] = board;
                _boards[opponent] = board;
            }
        }

        /// <summary>The local player's hand this walk, plus where every one of its minion/spell
        /// entities sits. Fresh every walk — the play log diffs consecutive copies to tell what
        /// left the hand during a shop turn, and reads the destination map to tell a played card
        /// from a sold one.</summary>
        private void CaptureHand(MatchState state)
        {
            state.Hand.Clear();
            state.LocalZones.Clear();
            int me = state.LocalPlayerId;
            if (me == 0) return;
            foreach (var kv in _entities)
            {
                var e = kv.Value;
                if (e.Skip || e.CardId == null) continue;
                var tags = Tags(_mono, e.Obj);
                if (!tags.TryGetValue(TagCardType, out int type) || (type != CardTypeMinion && type != CardTypeSpell)) continue;
                if (!tags.TryGetValue(TagZone, out int zone)) continue;
                if (!tags.TryGetValue(TagController, out int ctrl) || ctrl != me) continue;
                state.LocalZones[kv.Key] = zone;
                if (zone != ZoneHand) continue;
                state.Hand.Add(new MatchState.HandCard
                {
                    EntityId = kv.Key,
                    CardId = e.CardId,
                    Cost = tags.TryGetValue(TagResources, out int cost) ? cost : 0,
                    Spell = type == CardTypeSpell
                });
            }
        }

        /// <summary>The lobby seats, read off the hero entities — m_playerMap cannot be trusted for
        /// this (observed live: two entries in a lobby of eight). Every hero in play carries the
        /// seat it belongs to (PLAYER_ID), its standings place, its tavern tier and, in duos, its
        /// teammate; fight copies of an opponent's hero carry them too, so the seat's own entity
        /// wins — prefer the in-play one, then the lower id. Names join later, through the hero id.</summary>
        private int SeatsFromEntities(Mono m, MatchState state)
        {
            var cands = new Dictionary<int, List<(int Id, int Zone, int Place)>>();
            foreach (var kv in _entities)
            {
                var e = kv.Value;
                if (e.Skip || e.CardId == null) continue;
                var tags = Tags(m, e.Obj);
                if (!tags.TryGetValue(TagPlayerId, out int pid) || pid <= 0) continue;
                if (tags.TryGetValue(TagTeammate, out int mate) && mate > 0 && mate != pid)
                    _teammate[pid] = mate;                        // latched for the whole game
                if (!tags.TryGetValue(TagCardType, out int type) || type != CardTypeHero) continue;
                if (e.CardId.StartsWith("TB_BaconShopBob", StringComparison.Ordinal)) continue;
                tags.TryGetValue(TagPlace, out int place);
                if (tags.TryGetValue(TagTechLevel, out int t) && t >= 1 && t <= 7) _tiers[pid] = t;
                if (tags.TryGetValue(TagHealth, out int hp) && hp - (tags.TryGetValue(TagDamage, out int d) ? d : 0) <= 0)
                    _dead.Add(pid);
                tags.TryGetValue(TagZone, out int zone);
                if (!cands.TryGetValue(pid, out var list)) cands[pid] = list = new List<(int, int, int)>();
                list.Add((kv.Key, zone, place));
            }

            int heroes = 0;
            foreach (var kv in cands)
            {
                int pid = kv.Key;
                var best = kv.Value
                    .OrderByDescending(c => c.Zone == ZonePlay)   // in play first
                    .ThenBy(c => c.Id)                            // then the original over fight copies
                    .First();
                var info = state.Players.Find(p => p.PlayerId == pid);
                if (info == null) { info = new PlayerInfo { PlayerId = pid }; state.Players.Add(info); }
                info.Local = pid == state.LocalPlayerId;
                if (string.IsNullOrEmpty(info.HeroCardId) && _entities.TryGetValue(best.Id, out var ent)
                    && !string.IsNullOrEmpty(ent.CardId))
                { info.HeroCardId = NormHero(ent.CardId); heroes++; }
                info.Place = best.Place;
                info.Tier = _tiers.TryGetValue(pid, out int t) ? t : info.Tier;
                info.Dead = _dead.Contains(pid);
                if (_teammate.TryGetValue(pid, out int mate)) info.TeammateId = mate;
            }
            // Leaderboard order: us first, then the standings. Teammates share a place, so a duos
            // lobby reads as pairs without extra work.
            state.Players.Sort((a, b) =>
            {
                int la = a.Local ? 0 : 1, lb = b.Local ? 0 : 1;
                if (la != lb) return la - lb;
                int pa = a.Place == 0 ? 99 : a.Place, pb = b.Place == 0 ? 99 : b.Place;
                if (pa != pb) return pa - pb;
                return a.PlayerId - b.PlayerId;
            });
            return heroes;
        }

        /// <summary>Skin and golden variants collapse onto the base hero the codex knows:
        /// "…_SKIN_x" carries a cosmetic, a trailing "_G" the golden render.</summary>
        private static string NormHero(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return cardId;
            int i = cardId.IndexOf("_SKIN", StringComparison.OrdinalIgnoreCase);
            if (i > 0) cardId = cardId.Substring(0, i);
            if (cardId.EndsWith("_G", StringComparison.Ordinal)) cardId = cardId.Substring(0, cardId.Length - 2);
            return cardId;
        }

        /// <summary>One line per distinct lobby shape, not one per second: the counts only change
        /// when something the strip shows has changed, which is the only time a reader-side note
        /// helps to diagnose a seat that came up empty. The seats themselves ride along — one run
        /// of a live game then says exactly which ring of the chain (map key, name, hero) is thin.</summary>
        private void LogLobby(MatchState state, int entries, int named, int heroes)
        {
            var sb = new StringBuilder(160).Append("lobby: ")
                .Append(state.Duos ? "duos" : "solos").Append(", ")
                .Append(entries).Append(" info entries, ")
                .Append(state.Players.Count).Append(" seats, ").Append(named).Append(" named, ")
                .Append(heroes).Append(" heroes |");
            foreach (var p in state.Players)
                sb.Append(' ').Append(p.PlayerId)
                  .Append(p.Local ? "*" : p.CurrentOpponent ? "!" : "")
                  .Append(p.Dead ? "+" : "").Append(p.Place > 0 ? "#" + p.Place : "")
                  .Append(' ').Append(p.Tier)
                  .Append(" '").Append(p.Name ?? "-").Append("' ")
                  .Append(string.IsNullOrEmpty(p.HeroCardId) ? "-" : p.HeroCardId)
                  .Append(p.TeammateId > 0 ? "→" + p.TeammateId : "");
            string line = sb.ToString();
            if (_log == null || line == _lastLobby) return;
            _lastLobby = line;
            _log(line);
        }
        private string _lastLobby;

        private static readonly Dictionary<int, int> _noTags = new Dictionary<int, int>();
    }

    /// <summary>One poll a second on its own thread; the panel is told on the dispatcher, and only
    /// when something it shows has moved, so a quiet shop costs the UI nothing.</summary>
    internal sealed class MatchWatcher : IDisposable
    {
        private readonly MatchReader _reader;
        private readonly PowerLogTailer _power;
        private readonly PlayRecorder _recorder;
        private readonly Action<MatchState> _publish;
        private readonly Action<string> _log;
        private Timer _timer;
        private string _lastKey;
        private int _busy;
        private int _missingReads;

        public MatchWatcher(Action<MatchState> publish, Action<string> log)
        {
            _publish = publish;
            _log = log;
            _reader = new MatchReader(log);
            _power = new PowerLogTailer(log);
            _recorder = new PlayRecorder(log, _power);
        }

        public void Start()
        {
            _timer = new Timer(_ => Poll(), null, 800, 1000);
        }

        private void Poll()
        {
            // A read that overruns the next tick must not stack up: skip instead of queue.
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                // The action log grows under our feet; eat it first, so the recorder drains it
                // against the state the walk is about to produce — one beat, two sources.
                _power?.Pump();
                MatchState state = _reader.Read();
                if (state == null)
                {
                    // A memory attach or scene transition can produce one empty read. Do not
                    // close a game record or hide the HUD on that single transient miss.
                    if (++_missingReads < 3) return;
                    _recorder?.Feed(null);
                    if (_lastKey != "")
                    {
                        _lastKey = "";
                        _publish?.Invoke(null);
                    }
                    return;
                }
                _missingReads = 0;
                // The recorder eats every poll, throttled or not: a hand diff between two publishes
                // is exactly the play it exists to catch.
                _recorder?.Feed(state);
                string key = state.WallKey() + "#" + state.HeaderKey();
                if (key != _lastKey)
                {
                    _lastKey = key;
                    if (_publish != null) _publish(state);
                }
            }
            catch (Exception e)
            {
                if (_log != null) _log("match watcher: " + e.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        public void Dispose()
        {
            _timer?.Dispose();
            _reader.Dispose();
        }
    }
}
