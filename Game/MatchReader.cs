using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LuguanWang.Data;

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
        public int? Triples;      // null when the game has not exposed a reliable count
        public int Place;         // PLAYER_LEADERBOARD_PLACE
        public bool Local;
        public bool CurrentOpponent;
        public int TeammateId;    // BACON_DUO_TEAMMATE_PLAYER_ID; 0 in solos
        public bool FightsFirst;  // BACON_DUO_PLAYER_FIGHTS_FIRST_NEXT_COMBAT
        public int PortraitSlot = -1;
        public int PortraitTier;
        public string PortraitTribe;
        public int PortraitTribeCount;
        public bool Dead;         // hero health spent: the game keeps the seat on the board
    }

    /// <summary>One minion of an opponent's last board, as the fight's copies showed it.</summary>
    public sealed class MinionInfo
    {
        public int EntityId;
        public string CardId;     // the entity's own card id (a golden one for a golden minion)
        public int Attack, Health;
        public bool Golden;
        public int Position;
        /// <summary>True for the Battlegrounds sleeping god shown beside the board.</summary>
        public bool Deity;
        /// <summary>Current awakening progress when the card exposes it.</summary>
        public int? DeityProgress;
        public readonly List<string> Keywords = new List<string>();
        /// <summary>Effects attached to this fight copy when the board was captured.</summary>
        public readonly List<BuffInfo> Buffs = new List<BuffInfo>();
    }

    /// <summary>An enchantment/effect attached to a captured minion, plus its displayed source.</summary>
    public sealed class BuffInfo
    {
        public int EntityId;
        public string CardId;
        public string SourceCardId;
        public int Attack, Health;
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
        internal (int After, int Change)? Settlement;
        internal int GameStateTag, PlayStateTag, StepTag, SceneVersion, GameHandle;
        internal CombatOpening PredictionOpening;
        internal CombatCredit[] PreviousCredits;
        internal readonly Dictionary<int,int> CombatSeats = new();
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
        public readonly List<MatchEffectInfo> Effects = new List<MatchEffectInfo>();
        /// <summary>Optional values supplied by the game-local read-only bridge. They are
        /// deliberately separate from the log reader's authoritative fields.</summary>
        public string NativePhase;
        public int NativeBoardCount = -1, NativeHandCount = -1;
        public bool NativeBridgeConnected;

        // ── the lobby ───────────────────────────────────────────────────────────────────────────
        public readonly List<PlayerInfo> Players = new List<PlayerInfo>();
        public int OpponentPlayerId;
        /// <summary>The seat the local player reads its counters from — the controller id every
        /// zone check compares against (hand, play).</summary>
        public int LocalPlayerId;
        internal bool Spectating;
        internal int WatchedSeat;
        internal string WatchedName;
        internal int ViewerCount;
        internal string[] ViewerNames=Array.Empty<string>();
        internal string ViewerKey=>ViewerCount+":"+string.Join("|",ViewerNames);
        // Null during combat/setup. This row belongs to the actual recruiter, even if
        // the other member of the team fights first or completes the whole combat.
        internal List<MinionInfo> RecruitBoard;
        /// <summary>Per player id, the board they last brought to a fight against us. Only players
        /// who have actually fought appear; a fresh lobby has none.</summary>
        public readonly Dictionary<int, List<MinionInfo>> LastBoards = new Dictionary<int, List<MinionInfo>>();
        internal readonly HashSet<int> LogOpeningSeats = new();
        public readonly Dictionary<int, List<MinionInfo>> OpeningFightBoards = new Dictionary<int, List<MinionInfo>>();
        public readonly Dictionary<int, List<MinionInfo>> CurrentFightBoards = new Dictionary<int, List<MinionInfo>>();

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
        /// <summary>Visible tavern offers by card ID during recruitment.</summary>
        internal long WatchReadStarted;
        internal readonly Dictionary<int,int> ShopEntities = new();
        public readonly List<(int Position, string CardId, bool Minion)> ShopOffers = new();
        public readonly Dictionary<int,string> OfferedMinions = new();
        public bool AlternateShop;
        public readonly SortedDictionary<string, int> ShopMinions = new(StringComparer.Ordinal);
        /// <summary>Where every local minion/spell entity sits this walk (entity id → zone).
        /// A card that left the hand between two polls is classified by where it went:
        /// play = played, graveyard/setaside = sold or cast, nowhere = upgraded in place.</summary>
        public readonly Dictionary<int, int> LocalZones = new Dictionary<int, int>();

        /// <summary>What decides whether the wall is rebuilt: only the lobby's types reach it.</summary>
        internal string BoardKey() => string.Join(";", (RecruitBoard ?? []).OrderBy(m=>m.Position)
            .Select(m=>$"{m.Position}:{m.EntityId}:{m.CardId}:{m.Attack}:{m.Health}:{m.Golden}:{string.Join(',',m.Keywords)}"));
        public string ShopKey() => (AlternateShop ? "alt:" : "") + string.Join(";", ShopOffers
            .OrderBy(offer => offer.Position).ThenBy(offer => offer.CardId, StringComparer.Ordinal)
            .Select(offer => offer.Position + "=" + offer.CardId + (offer.Minion ? ":m" : ":s")));

        public string WallKey() => Live ? "w" + (Duos ? "d" : "s") + string.Join(",", Available) : "";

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
                .Append('/').Append(OpponentPlayerId).Append('/').Append(NativeBridgeConnected ? 1 : 0)
                .Append('/').Append(NativePhase).Append('/').Append(NativeBoardCount).Append('/').Append(NativeHandCount);
            foreach (var effect in Effects)
                sb.Append('~').Append(effect.Id).Append('=').Append(effect.Text);
            foreach (var p in Players)
                sb.Append('|').Append(p.PlayerId).Append(',').Append(p.HeroCardId).Append(',').Append(p.Tier)
                  .Append(',').Append(p.Place).Append(',').Append(p.Local ? 1 : 0).Append(',').Append(p.CurrentOpponent ? 1 : 0)
                  .Append(',').Append(p.TeammateId).Append(',').Append(p.FightsFirst ? 1 : 0)
                  .Append(',').Append(p.Dead ? 1 : 0).Append(',').Append(p.Name)
                  .Append(',').Append(p.PortraitSlot).Append(',').Append(p.PortraitTier)
                  .Append(',').Append(p.PortraitTribe).Append(',').Append(p.PortraitTribeCount);
            foreach (var kv in LastBoards)
            {
                sb.Append('~').Append(kv.Key).Append(':');
                foreach (var mn in kv.Value)
                {
                    sb.Append(mn.CardId).Append(',').Append(mn.Attack).Append(',').Append(mn.Health)
                      .Append(',').Append(mn.Golden ? 1 : 0).Append(',').Append(mn.Position)
                      .Append(',').Append(mn.Deity ? 1 : 0).Append(',').Append(mn.DeityProgress).Append(';');
                    foreach (var buff in mn.Buffs)
                        sb.Append('^').Append(buff.EntityId).Append(',').Append(buff.CardId).Append(',')
                          .Append(buff.SourceCardId).Append(',').Append(buff.Attack).Append(',').Append(buff.Health).Append(';');
                    foreach (var keyword in mn.Keywords) sb.Append('!').Append(keyword);
                }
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
    /// entity, non-board entities cached after one look) — this is where an opponent's fight board
    /// lives: the fight's copies carry COPIED_FROM_ENTITY_ID while the setup tag is up.</para>
    ///
    /// <para>Attach is the expensive part (the Mono class cache walk, about a second); it happens
    /// once per client process, and a client that closed and came back is a new pid and re-attached.
    /// Every call fails soft: anything unreadable becomes "no match".</para>
    /// </summary>
    internal sealed partial class MatchReader : IDisposable
    {
        // Tag ids: the same numbering HearthDb holds (the old toolkit's Tags table, in Seams.cs).
        private const int TagState = 204, TagPlayState = 17, TagStep = 19;
        private const int TagTurn = 20, TagDamage = 44, TagHealth = 45, TagZone = 49,
            TagController = 50, TagPremium = 12, TagAtk = 47, TagZonePosition = 263,
            TagCardType = 202, TagCopiedFrom = 1565, TagCombatSetup = 3533,
            TagAttached = 40, TagCardTarget = 267, TagCreator = 313, TagDisplayedCreator = 385,
            TagTaunt = 190, TagDivineShield = 194, TagWindfury = 189, TagMegaWindfury = 1207,
            TagReborn = 1085, TagVenomous = 2853, TagPoisonous = 363,
            TagStealth = 191, TagImmune = 240, TagLifesteal = 685,
            TagResilient = 4983,           // HearthDb GameTag.KEYWORD_RESILIENT
            TagPlace = 1373, TagTechLevel = 1377, TagPlayerTriples = 1447,
            TagPlayerId = 30,              // on a hero entity: the seat it belongs to
            TagTeammate = 2939,            // BACON_DUO_TEAMMATE_PLAYER_ID
            TagFightsFirst = 2975,         // BACON_DUO_PLAYER_FIGHTS_FIRST_NEXT_COMBAT
            TagNextOpponent = 1360,        // on the local Player: the fight ahead
            TagCurrentCombatPlayer = 2989,
            TagHeroEntity = 27, TagCombatHero = 3048,
            TagNextOpponentMate = 2988;    // …and in duos, the teammate that fights too
        private const int CardTypeGame = 1, CardTypePlayer = 2, CardTypeHero = 3,
            CardTypeMinion = 4, CardTypeSpell = 5, CardTypeEnchantment = 6, CardTypeHoverTarget = 22,
            CardTypeTavernSpell = 42;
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
        // of the game object: helpers are never read again; a minion's card id is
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

        // Fight-board capture: BACON_COMBAT_SETUP spans the opponent-board setup window. Keep a
        // mutable snapshot per opponent and entity while that window is open, then publish it when
        // the window closes. The game entity walk is incremental, so a one-poll local list loses
        // every minion that happened to be seen on an earlier poll.
        private bool _setupWas;
        private bool _fightHasCopies;
        private int _fightPolls;
        private int _fightPrimarySeat, _fightTurn;
        private readonly HashSet<int> _fightOpponents = new HashSet<int>();
        private readonly Dictionary<int, MinionInfo> _localFightBoard = new Dictionary<int, MinionInfo>();
        private bool _fightLocalHasCopies;
        private int _fightLocalSeat;
        private readonly Dictionary<int, Dictionary<int, MinionInfo>> _fightBoards =
            new Dictionary<int, Dictionary<int, MinionInfo>>();
        private readonly HashSet<int> _fightOpeningSeats = new HashSet<int>();
        private readonly Dictionary<int, List<MinionInfo>> _boards = new Dictionary<int, List<MinionInfo>>();
        private readonly HashSet<string> _effectKeep = new HashSet<string>(StringComparer.Ordinal);
        private long _gameFor;
        private int _gameHandle;
        private int _sceneVersion;

        // Seat latches, the same ones the old toolkit keeps: a tier can transiently read 0 while the
        // client swaps hero entities, death is permanent, and the teammate link rides any entity.
        private readonly Dictionary<int, int> _tiers = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _triples = new Dictionary<int, int>();
        private readonly HashSet<int> _dead = new HashSet<int>();
        private readonly Dictionary<int, int> _teammate = new Dictionary<int, int>();
        private readonly HashSet<int> _fightsFirst = new HashSet<int>();

        internal int ClientId => _pid;

        // Desktop ChatMgr destroys the friends frame on close. Unity can leave
        // a managed wrapper behind after destroying the underlying component.
        internal bool SocialVisible()
        {
            var m = _mono;
            if (m == null || !_statics) return false;
            try
            {
                long chat = m.StaticObj("ChatMgr", "s_instance");
                if (chat == 0) return false;
                bool Alive(long frame) => frame != 0 && m.Obj(frame, "m_CachedPtr") != 0;
                return Alive(m.Obj(chat, "m_friendListFrame")) ||
                    Alive(m.Obj(m.Obj(chat, "m_chatLogUI"), "m_quickChatFrame")) ||
                    (m.Int(chat, "m_chatLogFrameShown") & 255) == 1;
            }
            catch { return false; }
        }

        public MatchReader(Action<string> log) { _log = log; }

        public void Dispose() => Detach();

        private void Detach()
        {
            _viewerNames.Clear();
            _serviceManager = 0;
            _gameHandle = 0; _gameFor = 0;
            _mem?.Dispose();
            _mem = null; _mono = null; _pid = 0; _statics = false;
            _entities.Clear(); _offsets = false;
            _setupWas = false; _fightHasCopies = false; _fightPolls = 0;
            _fightPrimarySeat = _fightTurn = 0; _fightOpponents.Clear();
            _fightBoards.Clear(); _fightOpeningSeats.Clear(); _boards.Clear(); _localFightBoard.Clear(); _fightLocalHasCopies = false; _fightLocalSeat = 0;
            _effectKeep.Clear();
            _offsetsTried = false;
            _tiers.Clear(); _triples.Clear(); _dead.Clear(); _teammate.Clear(); _fightsFirst.Clear();
        }

        /// <summary>The current match, or null when Hearthstone is not running, cannot be read, or
        /// no Battlegrounds game is up.</summary>
        public MatchState Read(bool spectator = false)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("Hearthstone")
                    .Concat(Process.GetProcessesByName("HearthstoneBeta"))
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
                        _gameHandle = 0;
                        _sceneVersion++;
                        _viewerNames.Clear();
                        _entities.Clear();
                        _offsets = false;
                        _fightBoards.Clear();
                        _fightOpeningSeats.Clear();
                        _localFightBoard.Clear(); _fightLocalHasCopies = false; _fightLocalSeat = 0;
                        _boards.Clear();
                        _effectKeep.Clear();
                        _setupWas = false;
                        _fightHasCopies = false;
                        _fightPolls = 0;
                        _fightPrimarySeat = _fightTurn = 0;
                        _fightOpponents.Clear();
                        _offsetsTried = false;
                        _tiers.Clear(); _triples.Clear(); _dead.Clear(); _teammate.Clear(); _fightsFirst.Clear();
                    }

                    var state = new MatchState { SceneVersion = _sceneVersion };
                    foreach (int race in m.IntList(m.Obj(gs, "m_availableRacesInBattlegroundsExcludingAmalgam")))
                    {
                        string key = TribesKey(race);
                        if (key != null && !state.Available.Contains(key)) state.Available.Add(key);
                    }
                    // A Battlegrounds game is created with its types; a Standard game never has this
                    // list, and a BG game still in its hero pick has it already.
                    if (state.Available.Count == 0) return null;
                    state.Live = true;
                    if (_gameHandle == 0) _gameHandle = m.Int(FindGameManager(m), "m_gameHandleId");
                    state.GameHandle = _gameHandle;
                    try { ReadSpectators(m,state,ref spectator); }
                    catch(Exception ex) { _log?.Invoke("spectator presence: "+ex.GetType().Name); }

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
                        gameTags.TryGetValue(TagState, out state.GameStateTag);
                        gameTags.TryGetValue(TagStep, out state.StepTag);
                        if (gameTags.TryGetValue(TagTurn, out int t) && t > 0)
                        {
                            state.Turn = (t + 1) / 2;
                            state.Combat = t % 2 == 0;
                        }
                        gameTags.TryGetValue(TagCombatSetup, out setup);
                        state.AlternateShop = gameTags.TryGetValue(4451, out int altShop) && altShop > 0;
                    }

                    // ── the players ────────────────────────────────────────────────────────────
                    // m_playerMap only holds the seats the client has built Player objects for —
                    // observed live in a lobby of eight it carries two (ours and the seat we face),
                    // so the lobby itself is read off the hero entities below, the way the old
                    // toolkit's recorder does. What only a Player object knows stays here: who is
                    // local, what we hold (法强, 宝石, 金币), and whom we fight next (duos included).
                    int mapOpponent = 0, nextOpponent = 0, nextOpponentMate = 0, localHero = 0;
                    Dictionary<int, int> localTags = null;
                    var nonLocalPlayers = new List<(int Controller, int CombatSeat, int HeroEntity)>();
                    foreach (var kv in m.IntMap(m.Obj(gs, "m_playerMap")))
                    {
                        long player = kv.Value;
                        if (player == 0) continue;
                        var tags = Tags(m, player);
                        // Player entities are excluded from the hero walk below. Some clients
                        // publish the teammate tag only here, including on a mid-game rejoin.
                        if (tags.TryGetValue(TagTeammate, out int partner) && partner > 0 && partner != kv.Key)
                            _teammate[kv.Key] = partner;
                        if (state.Combat && tags.TryGetValue(TagCurrentCombatPlayer, out int activeSeat) && activeSeat > 0)
                            state.CombatSeats[kv.Key] = activeSeat;
                        long local = m.FieldAddr(player, "m_local");
                        long side = m.FieldAddr(player, "m_side");
                        // Only m_local identifies the user's actual seat. SideFriendly can also
                        // describe the perspective being watched, so it must never authorize a
                        // personal match record (spectator games are not the user's games).
                        bool isLocal = local != 0 && (m.M.I32(local) & 0xFF) != 0;
                        if (side != 0 && m.M.I32(side) == SideFriendly) state.WatchedSeat = kv.Key;
                        if (spectator ? state.WatchedSeat == kv.Key : isLocal)
                        {
                            localTags = tags;
                            tags.TryGetValue(TagPlayState, out state.PlayStateTag);
                            tags.TryGetValue(TagHeroEntity, out localHero);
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
                        {
                            mapOpponent = kv.Key;
                            tags.TryGetValue(TagCurrentCombatPlayer, out int combatSeat);
                            tags.TryGetValue(TagHeroEntity, out int heroEntity);
                            nonLocalPlayers.Add((kv.Key, combatSeat, heroEntity));
                        }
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
                        if (state.Combat)
                            foreach (var player in nonLocalPlayers)
                                if (!state.CombatSeats.ContainsKey(player.Controller) && live.Contains(player.HeroEntity) &&
                                    _entities.TryGetValue(player.HeroEntity, out var currentHero) &&
                                    Tags(m, currentHero.Obj).TryGetValue(TagPlayerId, out int activeId) && activeId > 0)
                                    state.CombatSeats[player.Controller] = activeId;
                        if (nextOpponent <= 0 && mapOpponent > 0)
                        {
                            int mappedSeat = SeatForController(m, mapOpponent);
                            if (mappedSeat > 0) state.OpponentPlayerId = mappedSeat;
                        }
                        if (state.Combat && live.Contains(localHero) && _entities.TryGetValue(localHero, out var localEntity))
                        {
                            var tags = Tags(m, localEntity.Obj);
                            if (tags.GetValueOrDefault(TagCombatHero) > 0 && tags.GetValueOrDefault(TagZone) == ZonePlay &&
                                tags.TryGetValue(TagPlayerId, out int seat) && seat > 0)
                            {
                                // A relay can update the player and hero tags on different polls.
                                int active = state.CombatSeats.GetValueOrDefault(state.LocalPlayerId);
                                state.CombatSeats[state.LocalPlayerId] = active == 0 || active == seat ? seat : 0;
                            }
                        }
                        CaptureBoards(state, setup, nextOpponent, nextOpponentMate, mapOpponent, live, nonLocalPlayers);
                        CaptureHand(state, live, setup <= 0 && !state.Combat);
                        CaptureMatchEffects(state, localTags, live);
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
                    var portraitTiers = new Dictionary<int, int>();
                    foreach (var kv in m.IntMap(m.Obj(gs, "m_playerInfoMap")))
                    {
                        entries++;
                        try
                        {
                            string name = m.Str(kv.Value, "m_name");
                            long playerHero = m.Obj(kv.Value, "m_playerHero");
                            string hero = NormHero(m.Str(playerHero, "m_cardIdInternal"));
                            if (_offsets && Tags(m, playerHero).TryGetValue(TagPlayerId, out int actualSeat)
                                && actualSeat == kv.Key)
                            {
                                int tier = m.Int(playerHero, "m_realTimePlayerTechLevel");
                                if (tier >= 1 && tier <= 7) portraitTiers[actualSeat] = tier;
                            }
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
                    state.Duos = _teammate.Count > 0 || (nextOpponentMate > 0 && nextOpponentMate != nextOpponent);
                    if (!spectator && state.LocalPlayerId > 0)
                        state.Settlement = ReadSettlement(m, gameEntity);
                    if (_offsets) ReadPortraits(m, state, portraitTiers);
                    if (nextOpponent > 0 && nextOpponentMate <= 0)
                        _teammate.TryGetValue(nextOpponent, out nextOpponentMate);
                    if (nextOpponent > 0)
                        foreach (var p in state.Players)
                            p.CurrentOpponent = p.PlayerId == nextOpponent || p.PlayerId == nextOpponentMate;
                    else
                        foreach (var p in state.Players)
                            p.CurrentOpponent = p.PlayerId == mapOpponent;

                    if (spectator)
                    {
                        state.Spectating = true;
                        state.LocalPlayerId = 0;
                        foreach (var p in state.Players) p.Local = false;
                    }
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

        // The game sorts this list for display, and swaps the member entries when duos
        // change order. Read the actual cards so the badge and hit target share one seat.
        private void ReadPortraits(Mono m, MatchState state, Dictionary<int, int> portraitTiers)
        {
            long manager = m.StaticObj("PlayerLeaderboardManager", "s_instance");
            if (manager == 0) return;
            // The leaderboard is the authority on the order within a pair. Do not
            // require teammate tags to be present before reading the leaderboard.
            var teams = m.List(m.Obj(manager, "m_teams")).Take(8)
                .Select(team => m.List(m.Obj(team, "m_teamMembers")).Take(3).ToArray()).ToArray();
            if (teams.Length == 8 && teams.All(members => members.Length == 1)) state.Duos = false;
            else if (teams.Length <= 4 && teams.Any(members => members.Length == 2)) state.Duos = true;
            int perTeam = state.Duos ? 2 : 1;
            var slots = new PlayerInfo[8];
            var seen = new HashSet<int>();
            for (int teamIndex = 0; teamIndex < teams.Length && teamIndex < slots.Length / perTeam; teamIndex++)
            {
                var members = teams[teamIndex];
                // A team may be rebuilding while the ladder moves. Keep the other
                // slots at their real indices; never compact or guess a missing pair.
                if (members.Length != perTeam) continue;
                int first = teamIndex * perTeam;
                for (int i = 0; i < members.Length; i++)
                {
                    long card = m.Obj(members[i], "<Entry>k__BackingField");
                    long hero = m.Obj(card, "m_playerHeroEntity");
                    if (hero == 0 || !Tags(m, hero).TryGetValue(TagPlayerId, out int seat) || seat <= 0) continue;
                    var player = state.Players.Find(p => p.PlayerId == seat);
                    if (player == null || !seen.Add(seat)) continue;
                    slots[first + i] = player;
                    player.PortraitSlot = first + i;
                    int tier = portraitTiers.TryGetValue(seat, out int sharedTier)
                        ? sharedTier : m.Int(hero, "m_realTimePlayerTechLevel");
                    if (tier is >= 1 and <= 7) player.Tier = tier;
                    player.PortraitTier = player.Tier;
                    ReadPortraitTribe(m, m.Obj(card, "m_overlay"), player);
                }
                if (state.Duos && slots[first] is { } a && slots[first + 1] is { } b)
                {
                    _teammate[a.PlayerId] = a.TeammateId = b.PlayerId;
                    _teammate[b.PlayerId] = b.TeammateId = a.PlayerId;
                }
            }
        }

        private static void ReadPortraitTribe(Mono m, long overlay, PlayerInfo player)
        {
            if (overlay == 0) return;
            var counts = m.IntIntMap(m.Obj(overlay, "m_raceCounts"))
                .Where(pair => pair.Value > 0).ToArray();
            int all = counts.FirstOrDefault(pair => pair.Key == 26).Value;
            var named = counts.Where(pair => TribesKey(pair.Key) != null)
                .OrderByDescending(pair => pair.Value).ToArray();
            if (named.Length == 0 || (named.Length > 1 && named[0].Value == named[1].Value))
            {
                if (all > 0 || named.Length > 0) player.PortraitTribe = Ui.Codex.Tribes.AllTypes;
                return;
            }
            player.PortraitTribe = TribesKey(named[0].Key);
            player.PortraitTribeCount = named[0].Value + all;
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
        /// the tags every time it is walked. Enchantments remain available for the captured
        /// board's hover details; helpers, the game and players drop out.</summary>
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
                (type == CardTypeHoverTarget || type == CardTypeGame || type == CardTypePlayer))
                e.Skip = true;
        }

        /// <summary>Collect the opposing board throughout setup and combat. The setup flag can
        /// be brief or absent on a poll; combat provides the second opportunity. Keep the opponent
        /// seats fixed until the fight ends, because NEXT_OPPONENT may already point to next round.
        /// </summary>
        private int SeatForController(Mono m, int controller)
        {
            foreach (var entity in _entities.Values)
            {
                if (entity.Skip || entity.CardId == null) continue;
                var tags = Tags(m, entity.Obj);
                if (!tags.TryGetValue(TagCardType, out int type) || type != CardTypeHero) continue;
                if (!tags.TryGetValue(TagController, out int owner) || owner != controller) continue;
                if (tags.TryGetValue(TagPlayerId, out int seat) && seat > 0) return seat;
            }
            return 0;
        }

        private void CaptureBoards(MatchState state, int setup, int nextOpponent, int nextOpponentMate, int mapOpponent, HashSet<int> live,
            List<(int Controller, int CombatSeat, int HeroEntity)> nonLocalPlayers)
        {
            bool up = setup > 0 || state.Combat;
            if (nextOpponentMate <= 0 && nextOpponent > 0)
                _teammate.TryGetValue(nextOpponent, out nextOpponentMate);
            if (up && (!_setupWas || _fightTurn != state.Turn))
            {
                _fightBoards.Clear();
                _fightOpeningSeats.Clear();
                _localFightBoard.Clear(); _fightLocalHasCopies = false; _fightLocalSeat = 0;
                _fightOpponents.Clear();
                _fightHasCopies = false;
                _fightPolls = 0;
                _fightTurn = state.Turn;
                _fightPrimarySeat = 0;
                // NEXT_OPPONENT is the leaderboard seat id. Keep it even while the hero
                // entity has not appeared in this poll; m_playerMap's key may instead be a
                // controller/entity id (for example 12), which must never become a board key.
                if (nextOpponent > 0)
                {
                    _fightPrimarySeat = nextOpponent;
                    _fightOpponents.Add(nextOpponent);
                }
                else if (state.OpponentPlayerId > 0)
                {
                    _fightPrimarySeat = state.OpponentPlayerId;
                    _fightOpponents.Add(state.OpponentPlayerId);
                }
                if (nextOpponentMate > 0) _fightOpponents.Add(nextOpponentMate);
                _log?.Invoke("board capture: started turn " + state.Turn + ", setup " + setup
                    + ", combat " + state.Combat + ", map " + mapOpponent
                    + ", next " + nextOpponent + "/" + nextOpponentMate
                    + ", opponents " + string.Join(",", _fightOpponents));
            }
            if (!up && _setupWas)
            {
                _log?.Invoke("board capture: ended; " + string.Join(", ",
                    _fightBoards.Select(kv => kv.Key + ":" + kv.Value.Count)));
                _fightBoards.Clear();
                _fightOpeningSeats.Clear();
                _localFightBoard.Clear(); _fightLocalHasCopies = false; _fightLocalSeat = 0;
                _fightOpponents.Clear();
            }
            _setupWas = up;
            if (!up) return;

            if (_fightOpponents.Count == 0 && state.OpponentPlayerId > 0
                && state.Players.Any(p => p.PlayerId == state.OpponentPlayerId))
                _fightOpponents.Add(state.OpponentPlayerId);
            if (_fightOpponents.Count == 0) return;

            // The client can reuse the same Player/controller for both enemy heroes in duos.
            // Resolve it again on every walk, using the current combat seat or its in-play hero.
            var byController = new Dictionary<int, int>();
            foreach (var player in nonLocalPlayers)
            {
                int heroSeat = 0;
                if (live.Contains(player.HeroEntity) && _entities.TryGetValue(player.HeroEntity, out var hero))
                {
                    var tags = Tags(_mono, hero.Obj);
                    if (tags.TryGetValue(TagCombatHero, out int combatHero) && combatHero > 0
                        && tags.TryGetValue(TagZone, out int zone) && zone == ZonePlay)
                        tags.TryGetValue(TagPlayerId, out heroSeat);
                }
                // The hero and Player tags can change on different ticks during a swap.
                // Wait for agreement if both are present, rather than taking a mixed board.
                int seat = player.CombatSeat > 0 ? player.CombatSeat : heroSeat;
                if (heroSeat > 0 && heroSeat != seat) seat = 0;
                byController[player.Controller] = _fightOpponents.Contains(seat) ? seat
                    : seat == 0 && heroSeat == 0 && _fightOpponents.Count == 1 ? _fightPrimarySeat : 0;
            }
            // A new participant may bring originals even if the previous fighter used copies.
            int friendlySeat = state.CombatSeats.GetValueOrDefault(state.LocalPlayerId);
            if (friendlySeat > 0 && friendlySeat != _fightLocalSeat)
            {
                _fightLocalSeat = friendlySeat;
                _fightLocalHasCopies = false;
            }
            var originalToCopy = new Dictionary<int, int>();
            var seenFight = new Dictionary<int, HashSet<int>>();
            _localFightBoard.Clear();
            foreach (var kv in _entities)
            {
                if (!live.Contains(kv.Key)) continue;
                var e = kv.Value;
                if (e.Skip || e.CardId == null) continue;
                var tags = Tags(_mono, e.Obj);
                if (!tags.TryGetValue(TagCardType, out int type) || type != CardTypeMinion) continue;
                if (!tags.TryGetValue(TagZone, out int zone) || zone != ZonePlay) continue;
                if (!tags.TryGetValue(TagController, out int ctrl)) continue;
                if (state.LocalPlayerId > 0 && ctrl == state.LocalPlayerId)
                {
                    bool localCopy = tags.TryGetValue(TagCopiedFrom, out int localOriginal) && localOriginal > 0;
                    if (localCopy && !_fightLocalHasCopies)
                    {
                        _localFightBoard.Clear();
                        _fightLocalHasCopies = true;
                    }
                    if (_fightLocalHasCopies && !localCopy) continue;
                    var localMinion = ReadFriendlyMinion(kv.Key, e.CardId, tags);
                    _localFightBoard[kv.Key] = localMinion;
                    continue;
                }
                int seat = byController.TryGetValue(ctrl, out int activeSeat) ? activeSeat
                    : _fightOpponents.Contains(ctrl) ? ctrl : 0;
                if (seat == 0) continue;
                if (!tags.TryGetValue(TagCopiedFrom, out int original) || original <= 0) continue;
                _fightHasCopies = true;
                originalToCopy[original] = kv.Key;
                if (!_fightBoards.TryGetValue(seat, out var board))
                    _fightBoards[seat] = board = new Dictionary<int, MinionInfo>();
                if (!seenFight.TryGetValue(seat, out var seen))
                    seenFight[seat] = seen = new HashSet<int>();
                seen.Add(kv.Key);
                var mn = new MinionInfo
                {
                    EntityId = kv.Key,
                    CardId = e.CardId,
                    Attack = tags.TryGetValue(TagAtk, out int atk) ? atk : 0,
                    Health = (tags.TryGetValue(TagHealth, out int hp) ? hp : 0) - (tags.TryGetValue(TagDamage, out int dmg) ? dmg : 0),
                    Golden = tags.TryGetValue(TagPremium, out int prem) && prem > 0,
                    Position = tags.TryGetValue(TagZonePosition, out int pos) ? pos : 0
                };
                AddKeyword(mn, tags, TagTaunt, "嘲讽");
                AddKeyword(mn, tags, TagDivineShield, "圣盾");
                AddKeyword(mn, tags, TagMegaWindfury, "超级风怒");
                if (!mn.Keywords.Contains("超级风怒")) AddKeyword(mn, tags, TagWindfury, "风怒");
                AddKeyword(mn, tags, TagReborn, "复生");
                AddKeyword(mn, tags, TagVenomous, "烈毒");
                AddKeyword(mn, tags, TagPoisonous, "剧毒");
                AddKeyword(mn, tags, TagStealth, "潜行");
                AddKeyword(mn, tags, TagImmune, "免疫");
                AddKeyword(mn, tags, TagLifesteal, "吸血");
                AddKeyword(mn, tags, TagResilient, "坚韧");
                if (board.TryGetValue(kv.Key, out var previous))
                    mn.Buffs.AddRange(previous.Buffs);
                board[kv.Key] = mn;
            }

            // The entity map contains the current zone for every live entity. Drop minions that
            // left PLAY so a replay snapshot shows deaths instead of retaining the opening board.
            foreach (var board in _fightBoards)
            {
                if (!seenFight.TryGetValue(board.Key, out var seen)) seen = new HashSet<int>();
                foreach (int entityId in board.Value.Keys.Where(id => !seen.Contains(id)).ToList())
                    board.Value.Remove(entityId);
            }

            // ATTACHED points at the copied minion entity. Read enchantments after minions so
            // their order in m_entityMap cannot decide whether an effect is captured.
            foreach (var kv in _entities)
            {
                if (!live.Contains(kv.Key)) continue;
                var e = kv.Value;
                if (e.Skip) continue;
                var tags = Tags(_mono, e.Obj);
                if (!tags.TryGetValue(TagCardType, out int type) || type != CardTypeEnchantment) continue;
                int attached = tags.TryGetValue(TagAttached, out int a) ? a
                    : tags.TryGetValue(TagCardTarget, out int target) ? target : 0;
                if (attached <= 0) continue;
                if (originalToCopy.TryGetValue(attached, out int copy)) attached = copy;
                foreach (var board in _fightBoards.Values)
                {
                    if (!board.TryGetValue(attached, out var mn)) continue;
                    if (mn.Buffs.Any(b => b.EntityId == kv.Key)) break;
                    int source = tags.TryGetValue(TagDisplayedCreator, out int shown) && shown > 0
                        ? shown : tags.TryGetValue(TagCreator, out int creator) ? creator : 0;
                    mn.Buffs.Add(new BuffInfo
                    {
                        EntityId = kv.Key,
                        CardId = e.CardId,
                        SourceCardId = source > 0 && _entities.TryGetValue(source, out var origin)
                            ? origin.CardId : null,
                        Attack = tags.TryGetValue(TagAtk, out int atk) ? atk : 0,
                        Health = tags.TryGetValue(TagHealth, out int hp) ? hp : 0
                    });
                    break;
                }
            }

            // Keep collecting while the client lays out fight copies. The HUD uses this immutable
            // opening roster; replay frames below continue to follow the live combat board.
            foreach (var kv in _fightBoards)
                if (kv.Value.Count > 0)
                {
                    var snapshot = kv.Value.Values.OrderBy(mn => mn.Position).ToList();
                    if (!_fightOpeningSeats.Contains(kv.Key) && setup <= 0)
                    {
                        _boards[kv.Key] = snapshot;
                        _fightOpeningSeats.Add(kv.Key);
                        _log?.Invoke("board capture: roster locked " + kv.Key + ":" + snapshot.Count
                            + " at turn " + state.Turn);
                    }
                    state.CurrentFightBoards[kv.Key] = snapshot;
                }
            foreach (int seat in _fightOpeningSeats)
                state.OpeningFightBoards[seat] = _boards[seat];
            if (state.LocalPlayerId > 0 && _localFightBoard.Count > 0)
                state.CurrentFightBoards[state.LocalPlayerId] = _localFightBoard.Values
                    .OrderBy(mn => mn.Position).ToList();
            if (++_fightPolls == 5 || (_fightPolls == 10 && _fightBoards.Count == 0))
                _log?.Invoke("board capture: poll " + _fightPolls + ", copied " + _fightHasCopies
                    + ", boards " + string.Join(",", _fightBoards.Select(kv => kv.Key + ":" + kv.Value.Count))
                    + ", opponents " + string.Join(",", _fightOpponents));
        }

        private static MinionInfo ReadFriendlyMinion(int entityId, string cardId, Dictionary<int, int> tags)
        {
            var localMinion = new MinionInfo
            {
                EntityId = entityId, CardId = cardId,
                Attack = tags.TryGetValue(TagAtk, out int ownAtk) ? ownAtk : 0,
                Health = (tags.TryGetValue(TagHealth, out int ownHp) ? ownHp : 0)
                    - (tags.TryGetValue(TagDamage, out int ownDmg) ? ownDmg : 0),
                Golden = tags.TryGetValue(TagPremium, out int ownPrem) && ownPrem > 0,
                Position = tags.TryGetValue(TagZonePosition, out int ownPos) ? ownPos : 0
            };
            AddKeyword(localMinion, tags, TagTaunt, "嘲讽");
            AddKeyword(localMinion, tags, TagDivineShield, "圣盾");
            AddKeyword(localMinion, tags, TagMegaWindfury, "超级风怒");
            if (!localMinion.Keywords.Contains("超级风怒")) AddKeyword(localMinion, tags, TagWindfury, "风怒");
            AddKeyword(localMinion, tags, TagReborn, "复生");
            AddKeyword(localMinion, tags, TagVenomous, "烈毒");
            AddKeyword(localMinion, tags, TagPoisonous, "剧毒");
            AddKeyword(localMinion, tags, TagStealth, "潜行");
            AddKeyword(localMinion, tags, TagImmune, "免疫");
            AddKeyword(localMinion, tags, TagLifesteal, "吸血");
            AddKeyword(localMinion, tags, TagResilient, "坚韧");
            return localMinion;
        }

        private static void AddKeyword(MinionInfo mn, Dictionary<int, int> tags, int tag, string label)
        {
            if (tags.TryGetValue(tag, out int value) && value > 0) mn.Keywords.Add(label);
        }

        private void CaptureMatchEffects(MatchState state, Dictionary<int, int> localTags, HashSet<int> live)
        {
            if (localTags == null || state.LocalPlayerId == 0) return;
            var enchantments = new List<MatchEffects.Enchantment>();
            var owned = new HashSet<string>(StringComparer.Ordinal);
            var board = new HashSet<string>(StringComparer.Ordinal);
            bool deityOnBoard = false;
            if (state.Available.Contains("Aberration"))
                foreach (var zone in state.LocalZones)
                {
                    if (zone.Value != ZonePlay || !_entities.TryGetValue(zone.Key, out var card)) continue;
                    var cardTags = Tags(_mono, card.Obj);
                    int race = cardTags.TryGetValue(200, out int value) ? value : 0;
                    if (race == 126 || race == 26) { deityOnBoard = true; break; }
                }
            foreach (var kv in _entities)
            {
                if (!live.Contains(kv.Key)) continue;
                var e = kv.Value;
                if (e.CardId == null || (!MatchEffects.IsEffectCard(e.CardId)
                    && !MatchEffects.IsRelevantOwnedCard(e.CardId))) continue;
                var tags = Tags(_mono, e.Obj);
                if (!tags.TryGetValue(TagController, out int controller) || controller != state.LocalPlayerId)
                    continue;
                if (MatchEffects.IsEffectCard(e.CardId)
                    && tags.TryGetValue(TagCardType, out int type) && type == CardTypeEnchantment)
                    enchantments.Add(new MatchEffects.Enchantment { CardId = e.CardId, Tags = tags });
                if (MatchEffects.IsRelevantOwnedCard(e.CardId)
                    && ((tags.TryGetValue(TagZone, out int zone) && (zone == ZonePlay || zone == ZoneHand))
                        || (tags.TryGetValue(TagCardType, out int attachedType)
                            && attachedType == CardTypeEnchantment
                            && tags.TryGetValue(TagAttached, out int attached) && attached > 0)))
                {
                    owned.Add(e.CardId);
                    if (zone == ZonePlay) board.Add(e.CardId);
                }
            }
            state.Effects.AddRange(MatchEffects.Read(state, localTags, enchantments, owned, board,
                deityOnBoard, _effectKeep));
            if (!state.Combat)
            {
                _effectKeep.Clear();
                foreach (var effect in state.Effects) _effectKeep.Add(effect.Id);
            }
        }

        /// <summary>The local player's hand this walk, plus where every one of its minion/spell
        /// entities sits. Fresh every walk — the play log diffs consecutive copies to tell what
        /// left the hand during a shop turn, and reads the destination map to tell a played card
        /// from a sold one.</summary>
        private void CaptureHand(MatchState state, HashSet<int> live, bool recruit)
        {
            state.Hand.Clear();
            state.LocalZones.Clear();
            int me = state.LocalPlayerId;
            if (me == 0) return;
            // During recruitment Bob owns the visible shop row. A combat controller or a
            // teammate's board can also be non-local, so require the live bartender entity.

            var shopControllers = new HashSet<int>();
            if (recruit)
                foreach (var kv in _entities)
                {
                    if (!live.Contains(kv.Key) || kv.Value.CardId?.StartsWith("TB_BaconShopBob", StringComparison.Ordinal) != true) continue;
                    var tags = Tags(_mono, kv.Value.Obj);
                    if (tags.TryGetValue(TagZone, out int zone) && zone == ZonePlay
                        && tags.TryGetValue(TagController, out int owner) && owner > 0 && owner != me)
                        shopControllers.Add(owner);
                }
            // Only sample a confirmed shop, not a combat transition with leftover copies.
            if (shopControllers.Count > 0) state.RecruitBoard = new List<MinionInfo>(7);
            foreach (var kv in _entities)
            {
                if (!live.Contains(kv.Key)) continue;
                var e = kv.Value;
                if (e.Skip || e.CardId == null) continue;
                var tags = Tags(_mono, e.Obj);
                // Tavern spells occupy a real shop slot even though they have no tracking target.
                if (!tags.TryGetValue(TagCardType, out int type) ||
                    type is not (CardTypeMinion or CardTypeSpell or CardTypeTavernSpell)) continue;
                if (!tags.TryGetValue(TagZone, out int zone)) continue;
                if (!tags.TryGetValue(TagController, out int ctrl)) continue;
                if (ctrl != me)
                {
                    if (zone == ZonePlay && shopControllers.Contains(ctrl)
                        && tags.TryGetValue(TagZonePosition, out int position) && position > 0
                        && (!tags.TryGetValue(TagCopiedFrom, out int original) || original <= 0))
                    {
                        bool minion = type == CardTypeMinion;
                        state.ShopOffers.Add((position, e.CardId, minion));
                        state.ShopEntities[position] = kv.Key;
                        if (minion)
                        {
                            state.OfferedMinions[kv.Key] = e.CardId;
                            state.ShopMinions.TryGetValue(e.CardId, out int count);
                            state.ShopMinions[e.CardId] = count + 1;
                        }
                    }
                    continue;
                }
                state.LocalZones[kv.Key] = zone;
                if (state.RecruitBoard != null && type == CardTypeMinion && zone == ZonePlay)
                {
                    // A returned or generated recruit can keep COPIED_FROM after combat.
                    // The active bartender and recruit phase above establish the phase.
                    if (tags.GetValueOrDefault(TagZonePosition) is < 1 or > 7)
                        state.RecruitBoard = null;
                    else state.RecruitBoard.Add(ReadFriendlyMinion(kv.Key, e.CardId, tags));
                }
                if (zone != ZoneHand) continue;
                state.Hand.Add(new MatchState.HandCard
                {
                    EntityId = kv.Key,
                    CardId = e.CardId,
                    Cost = tags.TryGetValue(TagResources, out int cost) ? cost : 0,
                    Spell = type is CardTypeSpell or CardTypeTavernSpell
                });
            }
            // A swap or a transition can briefly expose two entities in the same slot.
            if (state.RecruitBoard is { } board)
            {
                board.Sort((a, b) => a.Position.CompareTo(b.Position));
                for (int i = 0; i < board.Count; i++)
                    if (board[i].Position != i + 1) { state.RecruitBoard = null; break; }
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
                if (tags.TryGetValue(TagFightsFirst, out int first))
                {
                    if (first > 0) _fightsFirst.Add(pid);
                    else _fightsFirst.Remove(pid);
                }
                if (!tags.TryGetValue(TagCardType, out int type) || type != CardTypeHero) continue;
                if (e.CardId.StartsWith("TB_BaconShopBob", StringComparison.Ordinal)) continue;
                tags.TryGetValue(TagPlace, out int place);
                if (tags.TryGetValue(TagTechLevel, out int t) && t >= 1 && t <= 7) _tiers[pid] = t;
                if (tags.TryGetValue(TagPlayerTriples, out int triple) && triple >= 0)
                    _triples[pid] = Math.Max(_triples.TryGetValue(pid, out int old) ? old : 0, triple);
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
                info.Triples = _triples.TryGetValue(pid, out int count) ? count : null;
                info.Dead = _dead.Contains(pid);
                if (_teammate.TryGetValue(pid, out int mate)) info.TeammateId = mate;
                info.FightsFirst = _fightsFirst.Contains(pid);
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
        internal static string NormHero(string cardId)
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
            sb.Append(" | portraits:");
            foreach (var p in state.Players.Where(p => p.PortraitSlot >= 0).OrderBy(p => p.PortraitSlot))
                sb.Append(' ').Append(p.PortraitSlot + 1).Append('=').Append(p.PlayerId);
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
        private readonly OpponentMemory _opponentMemory = new();
        private readonly PowerLogTailer _power;
        private readonly PlayRecorder _recorder, _observations;
        private int _watchGame = -1;
        private readonly Action<MatchState> _publish;
        private readonly Action<string> _log;
        private Timer _timer;
        private string _lastKey;
        private int _busy;
        private int _missingReads;
        private volatile bool _stopped;
        internal volatile bool ReducedLoad, ClientHung;
        // Refresh even on unchanged frames, and invalidate on the very first missing read.
        internal volatile MatchSample Latest;
        internal long TrackingSampleAt;
        internal volatile MatchState TrackingState;
        internal volatile bool SocialUiOpen;
        private long _nextFullRead;
        private DateTime _nextRatingPoll = DateTime.MinValue;
        private long _lastRatingAt;
        private Task<string> _ratingReply;
        private Task<string> _snapshotReply;
        private DateTime _nextSnapshotPoll = DateTime.MinValue;
        private int _replyClient, _replyGame;
        private (int? Solo, int? Duos) _ratings;
        private readonly Action<int?, int?> _ratingsChanged;
        private CombatOpening _lastOpening;
        private int _lastOpeningGame, _lastLogGame;

        internal static CombatOpening SelectOpening(MatchState state, CombatOpening current, CombatOpening previous, DateTime now)
        {
            bool Matches(CombatOpening frame, int maxAge)
            {
                if (frame == null || frame.Round != state.Turn || frame.Sides.Count != 2 ||
                    (state.LocalPlayerId > 0 && !frame.Sides.Any(s => s.Controller == state.LocalPlayerId))) return false;
                var age = now - frame.At;
                if (age.TotalHours < -12) age += TimeSpan.FromDays(1);
                if (age.TotalSeconds < -2 || age.TotalSeconds > maxAge) return false;
                if (frame.Duos)
                    return frame.Sides.All(s => !state.CombatSeats.TryGetValue(s.Controller,out var seat) || seat == s.Seat);
                return state.LocalPlayerId <= 0 || state.OpponentPlayerId <= 0 ||
                    frame.Sides.Any(s => s.Controller != state.LocalPlayerId &&
                        (s.Seat == state.OpponentPlayerId || s.Controller == state.OpponentPlayerId));
            }
            // Incomplete seat data can match the first exchange again after a relay.
            if (previous != null && current != null && previous.Match != current.Match) previous = null;
            if (Matches(current,150) && !(previous?.Round == state.Turn && previous.Exchange > current.Exchange))
                return current;
            return Matches(previous,180) ? previous : null;
        }

        public MatchWatcher(Action<MatchState> publish, Action<string> log, Action<int?, int?> ratingsChanged = null,
            CardStore cardStore = null)
        {
            _publish = publish;
            _ratingsChanged = ratingsChanged;
            _log = log;
            _reader = new MatchReader(log);
            _power = new PowerLogTailer(log, captureCombat: true, cardStore: cardStore);
            _recorder = new PlayRecorder(log, _power);
            _observations = new PlayRecorder(log, _power, PlayRecorder.WatchDirectory, spectator: true);
        }

        public void Start()
        {
            _timer = new Timer(_ => Poll(), null, 800, 80);
        }

        private long _lastSampleRequest;
        internal void RequestFreshSample()
        {
            long now=Environment.TickCount64;
            if(_stopped || ClientHung || ReducedLoad || now-_lastSampleRequest<250)return;
            _lastSampleRequest=now;
            Interlocked.Exchange(ref _nextFullRead, 0);
            _timer?.Change(1,80);
        }

        private void Poll()
        {
            // A read that overruns the next tick must not stack up: skip instead of queue.
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                if (_stopped) return;
                // Serialize the lightweight visibility probe with memory walks.
                // Keep the full match/log reader on its original cadence.
                if (!ClientHung) SocialUiOpen = _reader.SocialVisible();
                long now = Environment.TickCount64;
                if (now < Interlocked.Read(ref _nextFullRead)) return;
                Interlocked.Exchange(ref _nextFullRead, now + 960);
                _power.Pump();
                // Keep the history cursor but leave a stalled client alone. A hang
                // isn't a missing match and must not split this game in two.
                if (ClientHung) { Latest = null; TrackingState=null; return; }
                long started=Environment.TickCount64;
                MatchState state = _reader.Read(_power.Spectating);
                if(state!=null)state.WatchReadStarted=started;
                PollReadOnlySnapshot(state);
                if (_power.SpectatorEnded && state?.Spectating!=true) state = null;
                if (state != null && (_power.Spectating || state.Spectating))
                {
                    state.Spectating = true;
                    if (state.WatchedSeat <= 0) state.WatchedSeat = _power.WatchedSeat;
                    var watched = state.Players.Find(p => p.PlayerId == state.WatchedSeat);
                    state.WatchedName ??= MatchReader.DisplayAlias(watched?.Name);
                    if (string.IsNullOrWhiteSpace(state.WatchedName) && state.WatchedSeat == _power.WatchedSeat)
                        state.WatchedName = MatchReader.DisplayAlias(_power.WatchedName);
                    state.Settlement = null;
                }
                Latest = state?.Spectating == true ? null : MatchSample.Capture(state, _reader.ClientId, _power.GameNumber, _power.ObservedTurn, Environment.TickCount64);
                if (state == null)
                {
                    TrackingState=null;
                    // A memory attach or scene transition can produce one empty read. Do not
                    // close a game record or hide the HUD on that single transient miss.
                    if (++_missingReads < 3) return;
                    _observations.Feed(null);
                    _recorder?.Feed(null);
                    if (!ReducedLoad || _missingReads == 3) PollRatingChange(null);
                    if (_lastKey != "")
                    {
                        _lastKey = "";
                        _publish?.Invoke(null);
                    }
                    return;
                }
                _missingReads = 0;
                // Keep the latest frozen opening through the reconnect gap. On some
                // clients the rebuilt GameState reports the setup/shop step for a few
                // polls even though Power.log has already completed the combat setup.
                if (_lastLogGame != _power.GameNumber || _lastOpening?.Round != state.Turn ||
                    (_lastOpeningGame != 0 && state.GameHandle != 0 && _lastOpeningGame != state.GameHandle))
                    _lastOpening = null;
                _lastLogGame = _power.GameNumber;
                state.PredictionOpening = SelectOpening(state, _power.OpeningFor(state), _lastOpening, DateTime.Now);
                if (state.PredictionOpening != null)
                {
                    _lastOpening = state.PredictionOpening;
                    if (state.GameHandle != 0) _lastOpeningGame = state.GameHandle;
                }
                if(!state.Combat && state.Live && state.Turn>1 && state.LocalPlayerId>0 && !state.Spectating)
                    state.PreviousCredits=_power.CombatHistory?.CompletedCredits(state.Turn-1,state.LocalPlayerId);
                _opponentMemory.Apply(state, _log,
                    _power.CombatHistory?.EarlierExchanges(state.PredictionOpening));
                // The recorder eats every poll, throttled or not: a hand diff between two publishes
                // is exactly the play it exists to catch.
                if (state.Spectating)
                {
                    _recorder.Feed(null);
                    if (_watchGame != _power.GameNumber) _observations.Feed(null);
                    _watchGame = _power.GameNumber;
                    _observations.Feed(state);
                }
                else
                {
                    _observations.Feed(null);
                    _recorder.Feed(state);
                }
                TrackingState=state;
                System.Threading.Interlocked.Exchange(ref TrackingSampleAt, Environment.TickCount64);
                if (!state.Spectating && (!ReducedLoad || state.Settlement != null)) PollRatingChange(state);
                string key = state.GameHandle + "/" + _power.GameNumber + "#" + state.WallKey() + "#" + state.HeaderKey() + "#" + state.ShopKey() + "#" + state.PredictionOpening?.At.Ticks + "/" + state.PredictionOpening?.Exchange + "/" + state.PredictionOpening?.Revision + "/" + state.LocalPlayerId;
                key += "#" + state.PreviousCredits?.Length + "#" + state.BoardKey() + (state.Spectating ? $"#watch:{state.WatchedSeat}:{state.WatchedName}" : "#viewers:"+state.ViewerKey) + "#" + state.SceneVersion;
                if (key != _lastKey)
                {
                    _lastKey = key;
                    if (_publish != null) _publish(state);
                }
            }
            catch (Exception e)
            {
                Latest = null;
                TrackingState=null;
                if (_log != null) _log("match watcher: " + e.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
                if (_stopped && Interlocked.Exchange(ref _busy, 1) == 0) CloseReader();
            }
        }

        private static async Task<string> OptionalRatingAsync()
        {
            try { return await ReplayWatcher.InternalAsync("rating").ConfigureAwait(false); }
            catch (Exception) { return null; } // Optional bridge unavailable.
        }

        private static async Task<string> OptionalSnapshotAsync()
        {
            return await ReplayWatcher.ReadOnlySnapshotAsync().ConfigureAwait(false);
        }

        private void PollReadOnlySnapshot(MatchState state)
        {
            if (_snapshotReply is { IsCompleted: true })
            {
                try { ApplyReadOnlySnapshot(_snapshotReply.Result, state); }
                catch (Exception ex) { _log?.Invoke("readonly snapshot: " + ex.Message); }
                _snapshotReply = null;
            }
            if (DateTime.UtcNow < _nextSnapshotPoll || _snapshotReply != null) return;
            _nextSnapshotPoll = DateTime.UtcNow.AddSeconds(2);
            _snapshotReply = OptionalSnapshotAsync();
        }

        private static void ApplyReadOnlySnapshot(string reply, MatchState state)
        {
            if (state == null || string.IsNullOrWhiteSpace(reply)) return;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string field in reply.Split(';'))
            {
                var pair = field.Split(new[] { '=' }, 2);
                if (pair.Length == 2) values[pair[0]] = pair[1];
            }
            if (!values.TryGetValue("ok", out var ok) || ok != "1") return;
            state.NativeBridgeConnected = true;
            if (values.TryGetValue("phase", out var phase) && phase != "?") state.NativePhase = phase;
            if (values.TryGetValue("boardCount", out var board) && int.TryParse(board, out var bc)) state.NativeBoardCount = bc;
            if (values.TryGetValue("handCount", out var hand) && int.TryParse(hand, out var hc)) state.NativeHandCount = hc;
        }


        private void PollRatingChange(MatchState state)
        {
            // Consume replies only on the recorder thread. A missing optional
            // bridge must never stall log processing for its 900 ms timeout.
            if (_ratingReply is { IsCompleted: true } completed)
            {
                _ratingReply = null;
                if (_replyClient == _reader.ClientId && _replyGame == _power.GameNumber && state?.Settlement == null)
                    ApplyRatingReply(completed.Result);
            }
            if (DateTime.UtcNow < _nextRatingPoll && state?.Settlement == null) return;
            _nextRatingPoll = DateTime.UtcNow.AddSeconds(3);
            try
            {
                var current = _reader.ReadRatings();
                bool patched = (state == null || state.LocalPlayerId > 0) &&
                    _recorder.ObserveRatings(current, state == null, _reader.ClientId);
                if (current != default || state?.Settlement != null)
                {
                    if (state?.Settlement != null && _recorder.SettledRating is int afterGame)
                    {
                        if (_recorder.Duos) current.Duos = afterGame;
                        else current.Solo = afterGame;
                    }
                    PublishRatings(current, patched);
                    return;
                }
                if (_reader.ClientId == 0)
                {
                    PublishRatings(default, false);
                    return;
                }
                if (_ratingReply == null)
                {
                    _replyClient = _reader.ClientId;
                    _replyGame = _power.GameNumber;
                    _ratingReply = OptionalRatingAsync();
                }
            }
            catch (Exception ex) { _log?.Invoke("rating poll: " + ex.Message); }
        }

        private void ApplyRatingReply(string reply)
        {
            try
            {
                if (string.IsNullOrEmpty(reply) || !reply.StartsWith("rating=ok", StringComparison.Ordinal)) return;
                int? after = null, change = null, solo = null, duos = null;
                long at = 0;
                foreach (string field in reply.Split(';'))
                {
                    var pair = field.Split('=', 2);
                    if (pair.Length != 2) continue;
                    if (pair[0] == "at") { long.TryParse(pair[1], out at); continue; }
                    if (!int.TryParse(pair[1], out int value)) continue;
                    switch (pair[0])
                    {
                        case "after": after = value; break;
                        case "change": change = value; break;
                        case "solo": solo = value; break;
                        case "duos": duos = value; break;
                    }
                }
                bool recorded = at > _lastRatingAt && after.HasValue && change.HasValue &&
                    _recorder.ApplyRatingChange(after.Value, change.Value, at);
                if (recorded) _lastRatingAt = at;
                PublishRatings((solo, duos), recorded);
            }
            catch (Exception ex) { _log?.Invoke("rating poll: " + ex.Message); }
        }

        private void PublishRatings((int? Solo, int? Duos) scores, bool recorded)
        {
            if (!recorded && _ratings == scores) return;
            _ratings = scores;
            _ratingsChanged?.Invoke(scores.Solo, scores.Duos);
        }
        public void Dispose()
        {
            _stopped = true;
            _timer?.Dispose();
            // Never close an active stream under an in-flight poll.
            if (Interlocked.Exchange(ref _busy, 1) == 0) CloseReader();
        }

        private void CloseReader()
        {
            _observations.Feed(null);
            _recorder.Flush();
            _power.Dispose();
            _reader.Dispose();
        }
    }
}
