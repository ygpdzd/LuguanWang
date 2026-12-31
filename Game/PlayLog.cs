using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace LuguanWang.Game
{
    /// <summary>
    /// The play log: what a game was, and what happened to the hand during each shop turn.
    ///
    /// Two sources feed it, on one beat (the watcher's poll):
    ///   • <see cref="PowerLogTailer"/> — the game's own action log, the precise source. Its
    ///     zone moves carry entity, card and player, so a play is a play and a sell is a sell,
    ///     at millisecond resolution.
    ///   • the walk (memory) — the fallback. If the log gives nothing (log.config off, file
    ///     moved), the hand diff still runs: a card that left the hand is played unless the
    ///     destination map says otherwise. As soon as one own-player log event arrives, the
    ///     diff stands down, so the two sources never double-count.
    ///
    /// One JSON file per game under <see cref="RecordPaths.Games"/>, re-written every turn
    /// with periodic checkpoints, then finalized on game end with hero, placement and tier.
    /// The statistics read nothing but these files.
    /// </summary>
    internal sealed class PlayRecorder
    {
        private readonly Action<string> _log;
        private readonly string _gamesDirectory;
        internal static string WatchDirectory => RecordPaths.Spectated;
        private readonly bool _spectator;
        private string _watchedName;

        private bool _inGame, _pendingSave;
        private long _nextCheckpoint;
        private (int Turn, bool Combat, int Place, int? Rating) _checkpoint;
        private static readonly JsonSerializerOptions FinalJson = new() { WriteIndented = true };
        private DateTime _start;
        private string _hero;                 // the local seat's hero card id — a change is a new game
        private int _lastRecruitTurn;         // the turn whose hand the snapshot below belongs to
        private bool _haveHand;
        private readonly Dictionary<int, (string CardId, int Cost, bool Spell)> _hand = new Dictionary<int, (string, int, bool)>();
        private readonly List<TurnLine> _turns = new List<TurnLine>();
        private int _place, _tier;
        private int _lastTurn;
        private readonly Dictionary<int, Dictionary<int, OpponentLine>> _opponents = new();
        private bool _duos;
        private readonly List<string> _available = new();
        private readonly List<string> _banned = new();
        private int _me;                      // the walk's local player id — the log's player ids speak it too
        private readonly HashSet<(int Entity, string Card)> _offers = new();
        private PowerLogTailer _tailer;
        private bool _logSource;              // the log delivered at least one own-player action this game
        private string _replayId;             // HS Replay Watcher recording id; never a local path
        private int? _ratingAfter, _ratingChange;
        private (int? Solo, int? Duos) _openingRatings;
        private int _ratingClient;
        private DateTime _endedUtc;
        internal bool Duos => _duos;
        internal int? SettledRating => _ratingAfter;
        private string _lastGamePath;

        public PlayRecorder(Action<string> log, PowerLogTailer tailer = null, string gamesDirectory = null, bool spectator = false)
        {
            _log = log;
            _tailer = tailer;
            _spectator = spectator;
            _gamesDirectory = spectator ? gamesDirectory ?? WatchDirectory : gamesDirectory;
        }

        public sealed class TurnLine
        {
            public int Turn { get; set; }
            /// <summary>Minions played to the board this turn.</summary>
            public List<PlayedCard> Played { get; set; } = new List<PlayedCard>();
            /// <summary>Minions sold through the tavern sell action.</summary>
            public List<PlayedCard> Sold { get; set; } = new List<PlayedCard>();
            /// <summary>Tavern spells cast this turn — cast, then their entity settles out of hand.</summary>
            public List<PlayedCard> Cast { get; set; } = new List<PlayedCard>();
            /// <summary>Confirmed triple results in hand, excluding transformations and copies.</summary>
            public List<PlayedCard> Golden { get; set; } = new List<PlayedCard>();
            /// <summary>Confirmed own-card activations from Power.log TRIGGER blocks.</summary>
            public List<TriggeredEffect> Triggered { get; set; } = new List<TriggeredEffect>();
            /// <summary>The turn's actions in the order they happened. The four lists above are
            /// grouped by kind (kind-internal order is exact), so the sequence 打了A→卖了B→施放了C
            /// is reproduced from here, not from them. The log source fills it precisely; the
            /// hand-diff fallback fills it in poll order — a good approximation, not a promise.
            /// Confirmed effect triggers also appear here.</summary>
            public List<Step> Steps { get; set; } = new List<Step>();
            /// <summary>Distinct observed shop states, in poll order. These are observations,
            /// not a reconstruction of every intermediate game engine state.</summary>
            public List<TurnSnapshot> Snapshots { get; set; } = new List<TurnSnapshot>();
            public List<CombatMinionSnapshot> RecruitBoard { get; set; }
            public string Result { get; set; }
            public int? CombatDamage { get; set; }
            public int OpponentSeat { get; set; }
            public List<CombatPlayerSnapshot> Opening { get; set; }
            public List<CombatSnapshot> Combat { get; set; } = new List<CombatSnapshot>();
        }

        public sealed class CombatSnapshot
        {
            public string At { get; set; }
            public List<CombatPlayerSnapshot> Players { get; set; } = new List<CombatPlayerSnapshot>();
        }

        public sealed class CombatPlayerSnapshot
        {
            public int PlayerId { get; set; }
            public string Name { get; set; }
            public string Hero { get; set; }
            public int HeroPower { get; set; }
            public bool Local { get; set; }
            public bool Teammate { get; set; }
            public List<string> OpeningEffects { get; set; }
            public List<string> TriggeredEffects { get; set; }
            public List<CombatMinionSnapshot> Board { get; set; } = new List<CombatMinionSnapshot>();
        }

        public sealed class CombatMinionSnapshot
        {
            public int EntityId { get; set; }
            public string CardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
            public bool Golden { get; set; }
            public int Position { get; set; }
            public bool Deity { get; set; }
            public int? DeityProgress { get; set; }
            public List<string> Keywords { get; set; } = new List<string>();
            public List<MinionEffectLine> Effects { get; set; } = new List<MinionEffectLine>();
        }

        public sealed class TurnSnapshot
        {
            public string At { get; set; }
            public int Tier { get; set; }
            public int Gold { get; set; }
            public int MaxGold { get; set; }
            public int GoldNextTurn { get; set; }
            public int SpellAttack { get; set; }
            public int SpellHealth { get; set; }
            public int GemAttack { get; set; }
            public int GemHealth { get; set; }
            public int ElementalAttack { get; set; }
            public int ElementalHealth { get; set; }
            public string NativePhase { get; set; }
            public int NativeBoardCount { get; set; } = -1;
            public int NativeHandCount { get; set; } = -1;
            public bool NativeBridgeConnected { get; set; }
            public List<SnapshotEffect> Effects { get; set; } = new();
            public List<PlayedCard> Hand { get; set; } = new();
        }

        public sealed class SnapshotEffect
        {
            public string Id { get; set; }
            public string Label { get; set; }
            public string Text { get; set; }
        }

        public sealed class Step
        {
            /// <summary>played | sold | cast | resolution | triple | gild | trigger | target | change | attack | summon | death.</summary>
            public string Action { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Chain { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Node { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Parent { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int CastEntity { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SpellResult Spell { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RecruitResult Outcome { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ShopValue Shop { get; set; }
            public string Phase { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AuraCredit Aura { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string RepeatSource { get; set; }
            public string CardId { get; set; }
            public int Cost { get; set; }
            public string EffectCardId { get; set; }
            public int EntityId { get; set; }
            public int PlayerId { get; set; }
            public int TargetEntityId { get; set; }
            public string TargetCardId { get; set; }
            public int TargetPlayer { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool TargetShop { get; set; }
            public string Tag { get; set; }
            public int? OldValue { get; set; }
            public int NewValue { get; set; }
            public string At { get; set; }
        }

        public sealed class TriggeredEffect
        {
            public string CardId { get; set; }
            public string EffectCardId { get; set; }
        }

        public sealed class PlayedCard
        {
            public string CardId { get; set; }
            public int Cost { get; set; }
        }

        public sealed class OpponentLine
        {
            public int PlayerId { get; set; }
            public string Hero { get; set; }
            public string Name { get; set; }
            public int Tier { get; set; }
            public int? Triples { get; set; }
            public List<MinionLine> Board { get; set; }
            internal bool LogOpening;
        }

        public sealed class MinionLine
        {
            public string CardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
            public bool Golden { get; set; }
            public int Position { get; set; }
            public bool Deity { get; set; }
            public int? DeityProgress { get; set; }
            public List<string> Keywords { get; set; }
            public List<MinionEffectLine> Effects { get; set; }
        }

        public sealed class MinionEffectLine
        {
            public string CardId { get; set; }
            public string SourceCardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
        }

        public PlayRecorder(Action<string> log) { _log = log; }

        /// <summary>Consume one poll. Null or a dead state closes the game; a live one feeds it.</summary>
        public void Feed(MatchState state)
        {
            if (state == null || !state.Live) { EndGame(); return; }

            // Who this game is: the local hero. A different hero (or a gap in liveness) starts a
            // fresh file; the client builds a new GameState between games and this recorder does too.
            // A personal record requires an explicit local seat from the client's m_local flag
            // and the matching player row. Spectator mode has a watched/friendly perspective but
            // no local seat; do not start, update, or attach that game to the user's history.
            if (state.Spectating != _spectator) return;
            PlayerInfo localPlayer = _spectator ? state.Players.Find(p => p.PlayerId == state.WatchedSeat && p.PlayerId > 0)
                : state.LocalPlayerId > 0
                ? state.Players.FirstOrDefault(p => p.Local && p.PlayerId == state.LocalPlayerId)
                : null;
            if (localPlayer == null) return;
            string hero = localPlayer.HeroCardId;
            int place = localPlayer.Place, tier = localPlayer.Tier;
            if (string.IsNullOrEmpty(hero) || hero == "?") return;

            if (_spectator && _inGame && _me != localPlayer.PlayerId) EndGame();
            if (!_inGame)
                StartGame(hero, state.Duos);
            else if (!string.IsNullOrEmpty(hero) && hero != "?" && _hero != hero)
                StartGame(hero, state.Duos);

            if (_spectator && !string.IsNullOrWhiteSpace(state.WatchedName)) _watchedName = state.WatchedName;
            if (place > 0) _place = place;
            if (tier > 0) _tier = tier;
            _lastTurn = Math.Max(_lastTurn, state.Turn);
            _duos |= state.Duos || localPlayer.TeammateId > 0;
            if (!_spectator && state.Settlement is { } result && _ratingAfter == null)
                ApplyRatingChange(result.After, result.Change, DateTime.UtcNow.Ticks);
            if (state.Available.Count > 0) { _available.Clear(); _available.AddRange(state.Available); }
            if (state.Banned.Count > 0) { _banned.Clear(); _banned.AddRange(state.Banned); }
            _me = localPlayer.PlayerId;
            // A frozen shop keeps the same entity across turns. Two copies have different IDs.
            if (!state.Combat && !state.AlternateShop && state.Turn > 0 && state.LocalPlayerId > 0 && _tailer != null)
                foreach (var offer in state.OfferedMinions)
                    if (offer.Key > 0) _offers.Add((offer.Key, offer.Value));
            if (!state.Combat && state.Turn > 0 && state.RecruitBoard is { Count: <= 7 } board &&
                board.OrderBy(m => m.Position).Select(m => m.Position).SequenceEqual(Enumerable.Range(1, board.Count)))
                CurrentTurn(state.Turn).RecruitBoard = CopyBoard(board);
            CaptureOpponents(state);
            if (state.Combat && state.Turn > 0) { CurrentTurn(state.Turn); CaptureCombatSnapshot(state); }

            // ── the precise source: the game's own action log ────────────────────────────────
            if (_tailer != null)
            {
                while (_tailer.Events.TryDequeue(out var ev))
                {
                    // A pump may include both phases, or the tail of the preceding round.
                    int number = ev.GameTurn > 0 ? (ev.GameTurn + 1) / 2 : state.Turn;
                    if (number <= 0 || state.Turn <= 0 || number > state.Turn + 1 || number < state.Turn - 1) continue;
                    var step = LoggedStep(ev, _me, state.Combat);
                    if (step == null) continue;
                    var line = CurrentTurn(number);
                    if (step.Action == "trigger" && ev.Player == _me && !IsEngineTrigger(step.CardId ?? step.EffectCardId))
                        line.Triggered.Add(new TriggeredEffect { CardId = ev.CardId, EffectCardId = ev.EffectCardId });
                    if (step.Action is "played" or "cast" or "sold" or "triple")
                    {
                        if (ev.Player == 0 && _logSource) continue;
                        _logSource = true;
                        _hand.TryGetValue(ev.EntityId, out var known);
                        step.CardId ??= known.CardId;
                        step.Cost = known.Cost;
                        var list = step.Action switch { "played" => line.Played, "sold" => line.Sold,
                            "cast" => line.Cast, _ => line.Golden };
                        list.Add(new PlayedCard { CardId = step.CardId, Cost = step.Cost });
                    }
                    line.Steps.Add(step);
                }
            }

            // Hand diffs only count inside shop turns — the fight's copies never touch this hand,
            // but the turn counter moves under it, so gate on the recruit phase explicitly.
            // The fallback only runs while the log has said nothing this game; once it speaks,
            // the diff stands down so one action is never written twice.
            if (!_logSource && !state.Combat && state.Turn > 0)
            {
                var now = new Dictionary<int, (string CardId, int Cost, bool Spell)>();
                foreach (var c in state.Hand) now[c.EntityId] = (c.CardId, c.Cost, c.Spell);

                if (_haveHand && state.Turn == _lastRecruitTurn)
                {
                    var line = CurrentTurn(state.Turn);
                    foreach (var kv in _hand)
                    {
                        if (now.ContainsKey(kv.Key)) continue;                       // still in hand
                        (string cardId, int cost, bool spell) = kv.Value;

                        if (state.LocalZones.TryGetValue(kv.Key, out int dest))
                        {
                            if (dest == 1)                                           // zone PLAY
                            {
                                line.Played.Add(new PlayedCard { CardId = cardId, Cost = cost });
                                line.Steps.Add(new Step { Phase = "recruit", Action = "played", CardId = cardId, Cost = cost });
                            }
                            else                                                     // graveyard / setaside
                            {
                                (spell ? line.Cast : line.Sold)
                                    .Add(new PlayedCard { CardId = cardId, Cost = cost });
                                line.Steps.Add(new Step { Phase = "recruit", Action = spell ? "cast" : "sold", CardId = cardId, Cost = cost });
                            }
                        }
                        // A vanished entity alone does not prove a triple or a gild.
                    }
                }
                _hand.Clear();
                foreach (var kv in now) _hand[kv.Key] = kv.Value;
                _haveHand = true;
                _lastRecruitTurn = state.Turn;
            }

            if (!state.Combat && state.Turn > 0 && _me > 0) CaptureSnapshot(state);
            // Capture every poll, but coalesce writes of the entire match. Keep an
            // immediate checkpoint at phase boundaries, placements and settlement.
            _pendingSave = true;
            var checkpoint = (state.Turn, state.Combat, _place, _ratingAfter);
            if (checkpoint != _checkpoint || Environment.TickCount64 >= _nextCheckpoint)
            {
                Flush();
                if (!_pendingSave) _checkpoint = checkpoint;
            }
        }

        internal void Flush()
        {
            if (_pendingSave) Save();
        }

        private void CaptureSnapshot(MatchState state)
        {
            // A transient partial memory walk can contain an empty player state; do not let it
            // replace a complete observation with a row of zeros.
            if (state.MaxGold <= 0 && state.Tier <= 0) return;
            var turn = CurrentTurn(state.Turn);
            var sample = new TurnSnapshot
            {
                At = DateTime.Now.ToString("HH:mm:ss"), Tier = state.Tier > 0 ? state.Tier : _tier,
                Gold = state.Gold, MaxGold = state.MaxGold, GoldNextTurn = state.GoldNextTurn,
                SpellAttack = state.SpellAttack, SpellHealth = state.SpellHealth,
                GemAttack = state.GemAttack, GemHealth = state.GemHealth,
                ElementalAttack = state.ElementalAttack, ElementalHealth = state.ElementalHealth,
                NativePhase = state.NativePhase,
                NativeBoardCount = state.NativeBoardCount,
                NativeHandCount = state.NativeHandCount,
                NativeBridgeConnected = state.NativeBridgeConnected,
                Effects = state.Effects.Select(e => new SnapshotEffect { Id = e.Id, Label = e.Label, Text = e.Text }).ToList(),
                Hand = state.Hand.Select(c => new PlayedCard { CardId = c.CardId, Cost = c.Cost }).ToList()
            };
            // The timestamp is observational metadata, not a state difference.
            var previous = turn.Snapshots.LastOrDefault();
            if (previous != null && SnapshotKey(previous) == SnapshotKey(sample)) return;
            turn.Snapshots.Add(sample);
        }

        private static List<CombatMinionSnapshot> CopyBoard(IEnumerable<MinionInfo> board) =>
            board.OrderBy(m => m.Position).Take(8).Select(m => new CombatMinionSnapshot
            {
                EntityId = m.EntityId, CardId = m.CardId, Attack = m.Attack, Health = m.Health,
                Golden = m.Golden, Position = m.Position, Deity = m.Deity, DeityProgress = m.DeityProgress,
                Keywords = new List<string>(m.Keywords),
                Effects = m.Buffs.Select(b => new MinionEffectLine
                {
                    CardId = b.CardId, SourceCardId = b.SourceCardId, Attack = b.Attack, Health = b.Health
                }).ToList()
            }).ToList();

        private void CaptureCombatSnapshot(MatchState state)
        {
            if (state.Turn <= 0 || state.CurrentFightBoards.Count == 0) return;
            var snapshot = new CombatSnapshot { At = DateTime.Now.ToString("HH:mm:ss.fff") };
            int mate = state.Players.FirstOrDefault(p => p.PlayerId == _me)?.TeammateId ?? 0;
            foreach (var pair in state.CurrentFightBoards.OrderBy(kv => kv.Key))
            {
                int seat = pair.Key;
                // A controller is shared by both team members. Never infer ownership
                // from the controller alone, or from who was expected to fight first.
                if (_duos && seat == _me)
                {
                    if (!state.CombatSeats.TryGetValue(_me, out seat) || seat <= 0 ||
                        (seat != _me && seat != mate)) continue;
                }
                var player = state.Players.FirstOrDefault(p => p.PlayerId == seat);
                snapshot.Players.Add(new CombatPlayerSnapshot
                {
                    PlayerId = seat, Name = player?.Name, Hero = player?.HeroCardId,
                    Local = seat == _me, Teammate = mate > 0 && seat == mate, Board = CopyBoard(pair.Value)
                });
            }
            if (snapshot.Players.Count == 0) return;
            var turn = CurrentTurn(state.Turn);
            if (turn.Combat.Count > 0 && CombatKey(turn.Combat[turn.Combat.Count - 1]) == CombatKey(snapshot)) return;
            turn.Combat.Add(snapshot);
        }

        private static string CombatKey(CombatSnapshot snapshot) => string.Join("|", snapshot.Players.Select(player =>
            player.PlayerId + ":" + string.Join(",", player.Board.Select(minion =>
                minion.EntityId + "/" + minion.CardId + "/" + minion.Attack + "/" + minion.Health + "/"
                + minion.Position + "/" + minion.Golden + "/" + string.Join("+", minion.Keywords) + "/"
                + string.Join(";", (minion.Effects ?? new List<MinionEffectLine>()).Select(effect =>
                    effect.CardId + ":" + effect.SourceCardId + ":" + effect.Attack + ":" + effect.Health))))));

        private static string SnapshotKey(TurnSnapshot s) => string.Join("|",
            s.Tier, s.Gold, s.MaxGold, s.GoldNextTurn,
            s.SpellAttack, s.SpellHealth, s.GemAttack, s.GemHealth,
            s.ElementalAttack, s.ElementalHealth,
            s.NativePhase, s.NativeBoardCount, s.NativeHandCount, s.NativeBridgeConnected,
            string.Join(";", s.Effects.Select(e => e.Id + ":" + e.Text)),
            string.Join(";", s.Hand.Select(c => c.CardId + ":" + c.Cost)));

        private void CaptureOpponents(MatchState state)
        {
            if (state.Turn <= 0) return;
            if (!_opponents.TryGetValue(state.Turn, out var bySeat))
                _opponents[state.Turn] = bySeat = new Dictionary<int, OpponentLine>();
            int mate = state.Players.FirstOrDefault(x => x.PlayerId == _me)?.TeammateId ?? 0;
            if (mate <= 0) mate = state.Players.FirstOrDefault(x => x.TeammateId == _me)?.PlayerId ?? 0;
            if (mate > 0)
                foreach (var seats in _opponents.Values) seats.Remove(mate);
            foreach (var p in state.Players)
            {
                if (p.PlayerId == _me || p.PlayerId <= 0 || p.TeammateId == _me || p.PlayerId == mate) continue;
                if (!bySeat.TryGetValue(p.PlayerId, out var line))
                    bySeat[p.PlayerId] = line = new OpponentLine { PlayerId = p.PlayerId };
                if (!string.IsNullOrEmpty(p.HeroCardId)) line.Hero = p.HeroCardId;
                if (!string.IsNullOrEmpty(p.Name)) line.Name = p.Name;
                if (p.Tier > 0) line.Tier = p.Tier;
                if (p.Triples.HasValue)
                    line.Triples = Math.Max(line.Triples ?? 0, p.Triples.Value);
                // Keep the locked opening board for this opponent and turn as the round's
                // formation. Combat replay frames below continue to capture changes separately.
                // Replacing this board on every poll would turn the opponent summary into a
                // mid-combat/death snapshot instead of the lineup they entered combat with.
                bool fromLog = state.LogOpeningSeats.Contains(p.PlayerId);
                if (state.Combat && state.OpeningFightBoards.TryGetValue(p.PlayerId, out var board) && board.Count > 0
                    && (line.Board == null || board.Count > line.Board.Count ||
                        (line.LogOpening && !fromLog && board.Count == line.Board.Count)))
                {
                    line.LogOpening = fromLog;
                    line.Board = board.OrderBy(m => m.Position).Take(8).Select(m => new MinionLine
                    {
                        CardId = m.CardId, Attack = m.Attack, Health = m.Health,
                        Golden = m.Golden, Position = m.Position, Deity = m.Deity, DeityProgress = m.DeityProgress,
                        Keywords = new List<string>(m.Keywords),
                        Effects = m.Buffs.Select(b => new MinionEffectLine
                        {
                            CardId = b.CardId, SourceCardId = b.SourceCardId, Attack = b.Attack, Health = b.Health
                        }).ToList()
                    }).ToList();
                }
            }
        }

        // These TRIGGER sources include checks, cosmetics and button notifications.
        // Keep the raw Steps for correlation (notably TripleAnchor), but do not
        // credit an engine notification as an activation of the player's card.
        internal static bool IsEngineTrigger(string id) => id is "TB_BaconShop_8P_PlayerE" or
            "TB_BaconShop_3ofKindChecke" or "TB_BaconShopBadsongE" or
            "TB_BaconShop_8p_Reroll_Button" or "TB_BaconShopLockAll_Button" ||
            id?.StartsWith("PET_", StringComparison.Ordinal) == true;

        internal static Step LoggedStep(PowerLogTailer.Event ev, int me, bool fallbackCombat)
        {
            bool combat = ev.GameTurn > 0 ? ev.GameTurn % 2 == 0 : fallbackCombat;
            if (ev.Kind is "played" or "cast" or "resolution" or "sold" or "triple" or "gild" or "bought")
            {
                if (combat || (ev.Player > 0 && ev.Player != me)) return null;
            }
            if (ev.Kind is "aura" or "gain" or "autoCast" or "shopBuff" && (ev.Player != me || me <= 0)) return null;
            if (ev.Kind == "change" && string.IsNullOrWhiteSpace(ev.TargetCardId)) return null;
            if (!combat && ev.GameTurn > 0 && ev.Kind is "summon" or "death" && ev.Player != me) return null;
            return new Step { Phase = combat ? "combat" : "recruit", Action = ev.Kind, Chain = ev.Chain, Node = ev.Node, Parent = ev.Parent, CastEntity = ev.CastEntity, Spell = ev.Spell, Shop = ev.Shop, Outcome = ev.Result,
                CardId = ev.CardId, EffectCardId = ev.EffectCardId, EntityId = ev.EntityId, PlayerId = ev.Player,
                RepeatSource = ev.Kind == "cast" ? ev.RepeatSource : null,
                Aura = ev.Player == me && me > 0 ? ev.Aura : null,
                TargetEntityId = ev.TargetEntityId, TargetCardId = ev.TargetCardId, TargetPlayer = ev.TargetPlayer, TargetShop = ev.TargetShop,
                Tag = ev.Tag, OldValue = ev.OldValue, NewValue = ev.NewValue,
                At = ev.At == default ? null : ev.At.ToString("HH:mm:ss.fff") };
        }

        private TurnLine CurrentTurn(int turn)
        {
            if (_turns.Count > 0 && _turns[^1].Turn == turn) return _turns[^1];
            int index = _turns.FindIndex(t => t.Turn >= turn);
            if (index >= 0 && _turns[index].Turn == turn) return _turns[index];
            var line = new TurnLine { Turn = turn };
            if (index < 0) _turns.Add(line); else _turns.Insert(index, line);
            return line;
        }

        private void StartGame(string hero, bool duos)
        {
            Flush();
            _pendingSave = false;
            _nextCheckpoint = 0;
            _checkpoint = default;
            _inGame = true;
            _start = DateTime.Now;
            _lastGamePath = null;
            _hero = hero;
            _watchedName = null;
            _place = _tier = 0;
            _lastTurn = 0;
            _opponents.Clear();
            _available.Clear(); _banned.Clear();
            _duos = duos;
            _haveHand = false;
            _lastRecruitTurn = 0;
            _hand.Clear();
            _turns.Clear();
            _offers.Clear();
            _me = 0;
            _logSource = false;               // a fresh game lets the log prove itself again
            _replayId = null;
            _ratingAfter = _ratingChange = null;
            _openingRatings = default;
            _ratingClient = 0;
            _endedUtc = default;
            _log?.Invoke("play log: game started, hero " + hero);
        }

        // A late replay lookup and the rating poll may finish at the same time.
        // Serialize the entire read/modify/replace so neither can undo the other.
        private readonly object _finalGameLock = new();
        private void PatchFinalGame(string path, Action<JsonObject> patch)
        {
            lock (_finalGameLock)
            {
                var json = JsonNode.Parse(File.ReadAllText(path))?.AsObject()
                    ?? throw new JsonException("Missing game record");
                patch(json);
                string temp = path + ".patch.tmp";
                try
                {
                    File.WriteAllText(temp, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                    File.Move(temp, path, overwrite: true);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }

        // If the result screen was dismissed between polls, only accept a changed
        // score in this game's mode immediately after returning to the lobby.
        internal bool ObserveRatings((int? Solo, int? Duos) ratings, bool inLobby, int client)
        {
            if (client == 0 || _ratingAfter.HasValue || ratings == default) return false;
            if (_inGame && !inLobby)
            {
                if (_openingRatings == default) (_openingRatings, _ratingClient) = (ratings, client);
                return false;
            }
            if (!inLobby || _inGame || _lastGamePath == null || _ratingClient != client ||
                DateTime.UtcNow - _endedUtc > TimeSpan.FromSeconds(20))
                return false;
            int? before = _duos ? _openingRatings.Duos : _openingRatings.Solo;
            int? after = _duos ? ratings.Duos : ratings.Solo;
            if (!before.HasValue || !after.HasValue || before == after ||
                (_duos ? _openingRatings.Solo != ratings.Solo : _openingRatings.Duos != ratings.Duos)) return false;
            return ApplyRatingChange(after.Value, after.Value - before.Value, DateTime.UtcNow.Ticks);
        }

        public bool ApplyRatingChange(int newRating, int change, long utcTicks)
        {
            if (_place <= 0 || (!_inGame && string.IsNullOrEmpty(_lastGamePath)) ||
                utcTicks < _start.ToUniversalTime().Ticks) return false;
            if (!string.IsNullOrEmpty(_lastGamePath))
            {
                try
                {
                    PatchFinalGame(_lastGamePath, json =>
                    {
                        json["ratingAfter"] = newRating;
                        json["ratingChange"] = change;
                        json["ratingBefore"] = newRating - change;
                    });
                    if (_gamesDirectory == null) Cloud.CloudSync.EnqueueGame(_lastGamePath);
                }
                catch (Exception e) { _log?.Invoke("play log: rating patch failed " + e.Message); return false; }
            }
            _ratingAfter = newRating;
            _ratingChange = change;
            _log?.Invoke("play log: rating recorded " + (change >= 0 ? "+" : "") + change);
            return true;
        }

        private void EndGame()
        {
            if (!_inGame) return;
            _inGame = false;
            _endedUtc = DateTime.UtcNow;
            if (_spectator)
            {
                if (_lastTurn > 0) Save(final: true);
                return;
            }
            if (!string.IsNullOrEmpty(_hero) && _hero != "?" && _place > 0)
            {
                // Associate the immutable battle record with the packet recording before the
                // final JSON is written. The path is deliberately not persisted or uploaded.
                try { _replayId = ReplayWatcher.Find(_start.ToString("yyyy-MM-dd HH:mm:ss"), _hero, _place)?.Id; }
                catch { _replayId = null; }
                _lastGamePath = FilePath();
                Save(final: true);
                if (string.IsNullOrWhiteSpace(_replayId))
                    AttachReplayIdLater(FilePath(), _start, _hero, _place);
                _log?.Invoke("play log: game ended, " + _turns.Count + " turns -> " + FilePath());
            }
            else
            {
                Flush();
                _log?.Invoke("play log: discarded incomplete game");
            }
        }

        private void AttachReplayIdLater(string path, DateTime started, string hero, int place)
        {
            // Watcher closes and catalogs the packet file just after the client reports the
            // result. Retry briefly, then patch only replayId; the recorded game data remains
            // untouched and no absolute recording path is written to the history file.
            Task.Run(async () =>
            {
                for (int i = 0; i < 8; i++)
                {
                    await Task.Delay(1500).ConfigureAwait(false);
                    string id = null;
                    try { id = ReplayWatcher.Find(started.ToString("yyyy-MM-dd HH:mm:ss"), hero, place)?.Id; } catch { }
                    if (string.IsNullOrWhiteSpace(id) || !File.Exists(path)) continue;
                    try
                    {
                        PatchFinalGame(path, json => json["replayId"] = id);
                        if (_gamesDirectory == null) Cloud.CloudSync.EnqueueGame(path);
                        _log?.Invoke("play log: linked replay " + id);
                        return;
                    }
                    catch (Exception e) { _log?.Invoke("play log: replay link deferred: " + e.Message); }
                }
                _log?.Invoke("play log: no matching HS Replay Watcher recording found");
            });
        }

        private string FilePath()
        {
            string dir = _gamesDirectory ?? RecordPaths.Games;
            try { Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, _start.ToString(_spectator ? "yyyyMMdd_HHmmss_fffffff" : "yyyyMMdd_HHmmss") + ".json");
        }

        /// <summary>The file: what the game was, then one line per shop turn.</summary>
        private void Save(bool final = false)
        {
            if (_lastTurn == 0 && !final) return;
            try
            {
                if (_tailer?.CombatHistory is { } history)
                    foreach (var turn in _turns) history.ApplyRound(turn, _me, _hero, _start);
                _duos |= _turns.Any(t => t.Opening?.Any(s => s.Teammate) == true);
                var purchases = _turns.SelectMany(t => t.Steps)
                    .Where(s => s.Action == "bought" && s.PlayerId == _me && _me > 0 && s.EntityId > 0)
                    .Select(s => (s.EntityId, s.CardId)).ToHashSet();
                var doc = new
                {
                    startedAt = _start.ToString("yyyy-MM-dd HH:mm:ss"),
                    spectator = _spectator, watchedName = _watchedName,
                    hero = _hero,
                    duos = _duos,
                    localPlayerId = _me,
                    seatAware = true,
                    shopPicks = (_logSource || purchases.Count > 0 ? _offers : Enumerable.Empty<(int Entity, string Card)>())
                        .GroupBy(x => x.Card).Select(g => new { card = g.Key, seen = g.Count(), picked = g.Count(purchases.Contains) }).ToArray(),
                    place = _place,
                    tier = _tier,
                    lastTurn = _lastTurn,
                    replayId = _replayId,
                    available = _available,
                    banned = _banned,
                    final = final,
                    ratingBefore = _ratingAfter.HasValue && _ratingChange.HasValue ? _ratingAfter.Value - _ratingChange.Value : (int?)null,
                    ratingAfter = _ratingAfter,
                    ratingChange = _ratingChange,
                    turns = _turns,
                    opponents = _opponents.OrderBy(kv => kv.Key).Select(kv => new
                    {
                        turn = kv.Key, players = kv.Value.Values.OrderBy(p => p.PlayerId).ToList()
                    }).ToList()
                };
                string path = FilePath();
                string temp = path + ".tmp";
                using (var stream = File.Create(temp))
                    JsonSerializer.Serialize(stream, doc, final ? FinalJson : JsonSerializerOptions.Default);
                File.Move(temp, path, overwrite: true);
                _pendingSave = false;
                _nextCheckpoint = Environment.TickCount64 + 5000;
                if (_gamesDirectory == null && _tailer?.CombatHistory is {} archive)
                    foreach (var t in _turns.Where(t=>t.Opening!=null)) archive.Archive(t.Turn,_me,_hero,_start,_available.ToArray(),final);
                if (final && _gamesDirectory == null) Cloud.CloudSync.EnqueueGame(FilePath());
            }
            catch (Exception e)
            {
                _log?.Invoke("play log: save failed " + e.Message);
            }
        }
    }
}
