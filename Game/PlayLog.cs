using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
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
    /// One JSON file per game under <c>%APPDATA%\LuguanWang\games\</c>, re-written every turn
    /// (a crash mid-game costs nothing) and finalized on game end with hero, placement and tier.
    /// The statistics read nothing but these files.
    /// </summary>
    internal sealed class PlayRecorder
    {
        private readonly Action<string> _log;
        private readonly string _gamesDirectory;

        private bool _inGame;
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
        private PowerLogTailer _tailer;
        private bool _logSource;              // the log delivered at least one own-player action this game
        private string _replayId;             // HS Replay Watcher recording id; never a local path

        public PlayRecorder(Action<string> log, PowerLogTailer tailer = null, string gamesDirectory = null)
        {
            _log = log;
            _tailer = tailer;
            _gamesDirectory = gamesDirectory;
        }

        public sealed class TurnLine
        {
            public int Turn { get; set; }
            /// <summary>Minions played to the board this turn.</summary>
            public List<PlayedCard> Played { get; set; } = new List<PlayedCard>();
            /// <summary>Minions sold this turn — they went to the graveyard, not the board.</summary>
            public List<PlayedCard> Sold { get; set; } = new List<PlayedCard>();
            /// <summary>Tavern spells cast this turn — cast, then their entity settles out of hand.</summary>
            public List<PlayedCard> Cast { get; set; } = new List<PlayedCard>();
            /// <summary>Entities that vanished everywhere while a same-card entity appeared:
            /// two copies became golden in hand. Not an action, but worth counting.</summary>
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
            public bool Local { get; set; }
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
            public List<string> Keywords { get; set; } = new List<string>();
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
            /// <summary>played | sold | cast | golden | trigger | target | change | attack | summon | death.</summary>
            public string Action { get; set; }
            public string CardId { get; set; }
            public int Cost { get; set; }
            public string EffectCardId { get; set; }
            public int EntityId { get; set; }
            public int PlayerId { get; set; }
            public int TargetEntityId { get; set; }
            public string TargetCardId { get; set; }
            public int TargetPlayer { get; set; }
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
        }

        public sealed class MinionLine
        {
            public string CardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
            public bool Golden { get; set; }
            public int Position { get; set; }
            public List<string> Keywords { get; set; }
        }

        public PlayRecorder(Action<string> log) { _log = log; }

        /// <summary>Consume one poll. Null or a dead state closes the game; a live one feeds it.</summary>
        public void Feed(MatchState state)
        {
            if (state == null || !state.Live) { EndGame(); return; }

            // Who this game is: the local hero. A different hero (or a gap in liveness) starts a
            // fresh file; the client builds a new GameState between games and this recorder does too.
            string hero = null;
            int place = 0, tier = 0;
            foreach (var p in state.Players)
                if (p.Local)
                {
                    hero = p.HeroCardId; place = p.Place; tier = p.Tier;
                    break;
                }
            // A transient reader miss is not a new game. Do not start or finalize a record until
            // a real local hero is known; this prevents one match becoming many ?/place=0 files.
            if (string.IsNullOrEmpty(hero) || hero == "?")
            {
                if (!_inGame) return;
                hero = _hero;
            }

            if (!_inGame)
                StartGame(hero, state.Duos);
            else if (!string.IsNullOrEmpty(hero) && hero != "?" && _hero != hero)
                StartGame(hero, state.Duos);

            if (place > 0) _place = place;
            if (tier > 0) _tier = tier;
            _lastTurn = Math.Max(_lastTurn, state.Turn);
            _duos = state.Duos;
            if (state.Available.Count > 0) { _available.Clear(); _available.AddRange(state.Available); }
            if (state.Banned.Count > 0) { _banned.Clear(); _banned.AddRange(state.Banned); }
            if (state.LocalPlayerId > 0) _me = state.LocalPlayerId;
            CaptureOpponents(state);
            if (state.Combat) CaptureCombatSnapshot(state);

            // ── the precise source: the game's own action log ────────────────────────────────
            if (_tailer != null)
            {
                bool recruit = state.Live && !state.Combat && state.Turn > 0 && _inGame;
                while (_tailer.Events.Count > 0)
                {
                    var ev = _tailer.Events.Dequeue();
                    if (ev.Kind == "trigger" || ev.Kind == "target" || ev.Kind == "attack")
                    {
                        if (state.Turn <= 0) continue;
                        var triggerTurn = CurrentTurn(state.Turn);
                    if (ev.Kind == "trigger" && ev.Player > 0 && ev.Player == _me)
                            triggerTurn.Triggered.Add(new TriggeredEffect { CardId = ev.CardId,
                                EffectCardId = ev.EffectCardId });
                        triggerTurn.Steps.Add(new Step { Action = ev.Kind, CardId = ev.CardId,
                            EffectCardId = ev.EffectCardId, EntityId = ev.EntityId, PlayerId = ev.Player,
                            TargetEntityId = ev.TargetEntityId, TargetCardId = ev.TargetCardId,
                            TargetPlayer = ev.TargetPlayer, At = ev.At.ToString("HH:mm:ss.fff") });
                        continue;
                    }
                    if (ev.Kind == "summon" || ev.Kind == "death")
                    {
                        if (state.Turn <= 0) continue;
                        CurrentTurn(state.Turn).Steps.Add(new Step { Action = ev.Kind,
                            CardId = ev.CardId, EntityId = ev.EntityId, PlayerId = ev.Player,
                            At = ev.At.ToString("HH:mm:ss.fff") });
                        continue;
                    }
                    if (ev.Kind == "change")
                    {
                        if (state.Turn <= 0 || string.IsNullOrWhiteSpace(ev.TargetCardId)) continue;
                        CurrentTurn(state.Turn).Steps.Add(new Step { Action = "change",
                            EntityId = ev.EntityId, CardId = ev.CardId, TargetEntityId = ev.TargetEntityId,
                            TargetCardId = ev.TargetCardId, TargetPlayer = ev.TargetPlayer,
                            PlayerId = ev.Player, Tag = ev.Tag, OldValue = ev.OldValue, NewValue = ev.NewValue,
                            At = ev.At.ToString("HH:mm:ss.fff") });
                        continue;
                    }
                    if (!recruit) continue;                                  // combat moves are noise here
                    if (ev.Player != 0 && _me > 0 && ev.Player != _me) continue;
                    if (ev.Player == 0 && _me > 0 && _logSource) continue;   // an unknown seat, once we know better
                    _logSource = true;
                    var line = CurrentTurn(state.Turn);
                    var list = ev.Kind == "played" ? line.Played
                             : ev.Kind == "sold" ? line.Sold
                             : ev.Kind == "cast" ? line.Cast : line.Golden;
                    // the walk's hand snapshot knows the cost; the log knows the fact
                    _hand.TryGetValue(ev.EntityId, out var known);
                    list.Add(new PlayedCard { CardId = ev.CardId ?? known.CardId, Cost = known.Cost });
                    line.Steps.Add(new Step { Action = ev.Kind, CardId = ev.CardId ?? known.CardId,
                        Cost = known.Cost, EntityId = ev.EntityId });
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
                                line.Steps.Add(new Step { Action = "played", CardId = cardId, Cost = cost });
                            }
                            else                                                     // graveyard / setaside
                            {
                                (spell ? line.Cast : line.Sold)
                                    .Add(new PlayedCard { CardId = cardId, Cost = cost });
                                line.Steps.Add(new Step { Action = spell ? "cast" : "sold", CardId = cardId, Cost = cost });
                            }
                        }
                        else
                        {
                            // The entity is gone from everywhere. If a new same-card entity
                            // joined the hand this poll, two copies just became golden —
                            // record it so the statistics can tell a triple from a buy.
                            bool upgraded = false;
                            foreach (var nk in now)
                                if (nk.Value.CardId == cardId && !_hand.ContainsKey(nk.Key))
                                    upgraded = true;
                            if (upgraded)
                            {
                                line.Golden.Add(new PlayedCard { CardId = cardId, Cost = cost });
                                line.Steps.Add(new Step { Action = "golden", CardId = cardId, Cost = cost });
                            }
                        }
                    }
                }
                _hand.Clear();
                foreach (var kv in now) _hand[kv.Key] = kv.Value;
                _haveHand = true;
                _lastRecruitTurn = state.Turn;
            }

            if (!state.Combat && state.Turn > 0 && _me > 0) CaptureSnapshot(state);
            Save();   // rewrite each poll so an interrupted game keeps its observations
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
                Effects = state.Effects.Select(e => new SnapshotEffect { Id = e.Id, Label = e.Label, Text = e.Text }).ToList(),
                Hand = state.Hand.Select(c => new PlayedCard { CardId = c.CardId, Cost = c.Cost }).ToList()
            };
            // The timestamp is observational metadata, not a state difference.
            var previous = turn.Snapshots.LastOrDefault();
            if (previous != null && SnapshotKey(previous) == SnapshotKey(sample)) return;
            turn.Snapshots.Add(sample);
        }

        private void CaptureCombatSnapshot(MatchState state)
        {
            if (state.Turn <= 0 || state.CurrentFightBoards.Count == 0) return;
            var snapshot = new CombatSnapshot { At = DateTime.Now.ToString("HH:mm:ss.fff") };
            foreach (var pair in state.CurrentFightBoards.OrderBy(kv => kv.Key))
            {
                var player = state.Players.FirstOrDefault(p => p.PlayerId == pair.Key);
                var side = new CombatPlayerSnapshot
                {
                    PlayerId = pair.Key,
                    Name = player?.Name,
                    Hero = player?.HeroCardId,
                    Local = player?.Local == true || pair.Key == state.LocalPlayerId,
                    Board = pair.Value.OrderBy(m => m.Position).Take(7).Select(m => new CombatMinionSnapshot
                    {
                        EntityId = m.EntityId, CardId = m.CardId, Attack = m.Attack,
                        Health = m.Health, Golden = m.Golden, Position = m.Position,
                        Keywords = new List<string>(m.Keywords)
                    }).ToList()
                };
                snapshot.Players.Add(side);
            }
            var turn = CurrentTurn(state.Turn);
            if (turn.Combat.Count > 0 && CombatKey(turn.Combat[turn.Combat.Count - 1]) == CombatKey(snapshot)) return;
            turn.Combat.Add(snapshot);
        }

        private static string CombatKey(CombatSnapshot snapshot) => string.Join("|", snapshot.Players.Select(player =>
            player.PlayerId + ":" + string.Join(",", player.Board.Select(minion =>
                minion.EntityId + "/" + minion.CardId + "/" + minion.Attack + "/" + minion.Health + "/"
                + minion.Position + "/" + minion.Golden + "/" + string.Join("+", minion.Keywords)))));

        private static string SnapshotKey(TurnSnapshot s) => string.Join("|",
            s.Tier, s.Gold, s.MaxGold, s.GoldNextTurn,
            s.SpellAttack, s.SpellHealth, s.GemAttack, s.GemHealth,
            s.ElementalAttack, s.ElementalHealth,
            string.Join(";", s.Effects.Select(e => e.Id + ":" + e.Text)),
            string.Join(";", s.Hand.Select(c => c.CardId + ":" + c.Cost)));

        private void CaptureOpponents(MatchState state)
        {
            if (state.Turn <= 0) return;
            if (!_opponents.TryGetValue(state.Turn, out var bySeat))
                _opponents[state.Turn] = bySeat = new Dictionary<int, OpponentLine>();
            foreach (var p in state.Players)
            {
                if (p.Local || p.PlayerId <= 0) continue;
                if (!bySeat.TryGetValue(p.PlayerId, out var line))
                    bySeat[p.PlayerId] = line = new OpponentLine { PlayerId = p.PlayerId };
                if (!string.IsNullOrEmpty(p.HeroCardId)) line.Hero = p.HeroCardId;
                if (!string.IsNullOrEmpty(p.Name)) line.Name = p.Name;
                if (p.Tier > 0) line.Tier = p.Tier;
                if (p.Triples.HasValue)
                    line.Triples = Math.Max(line.Triples ?? 0, p.Triples.Value);
                // A board is only recorded when the match reader saw that opponent in combat.
                if (state.Combat
                    && state.CurrentFightBoards.TryGetValue(p.PlayerId, out var board) && board.Count > 0)
                    line.Board = board.OrderBy(m => m.Position).Take(7).Select(m => new MinionLine
                    {
                        CardId = m.CardId, Attack = m.Attack, Health = m.Health,
                        Golden = m.Golden, Position = m.Position, Keywords = new List<string>(m.Keywords)
                    }).ToList();
            }
        }

        private TurnLine CurrentTurn(int turn)
        {
            if (_turns.Count > 0 && _turns[_turns.Count - 1].Turn == turn) return _turns[_turns.Count - 1];
            var line = new TurnLine { Turn = turn };
            _turns.Add(line);
            return line;
        }

        private void StartGame(string hero, bool duos)
        {
            _inGame = true;
            _start = DateTime.Now;
            _hero = hero;
            _place = _tier = 0;
            _lastTurn = 0;
            _opponents.Clear();
            _available.Clear(); _banned.Clear();
            _duos = duos;
            _haveHand = false;
            _lastRecruitTurn = 0;
            _hand.Clear();
            _turns.Clear();
            _me = 0;
            _logSource = false;               // a fresh game lets the log prove itself again
            _replayId = null;
            _log?.Invoke("play log: game started, hero " + hero);
        }

        private void EndGame()
        {
            if (!_inGame) return;
            _inGame = false;
            if (!string.IsNullOrEmpty(_hero) && _hero != "?" && _place > 0)
            {
                // Associate the immutable battle record with the packet recording before the
                // final JSON is written. The path is deliberately not persisted or uploaded.
                try { _replayId = ReplayWatcher.Find(_start.ToString("yyyy-MM-dd HH:mm:ss"), _hero, _place)?.Id; }
                catch { _replayId = null; }
                Save(final: true);
                if (string.IsNullOrWhiteSpace(_replayId))
                    AttachReplayIdLater(FilePath(), _start, _hero, _place);
                _log?.Invoke("play log: game ended, " + _turns.Count + " turns -> " + FilePath());
            }
            else
                _log?.Invoke("play log: discarded incomplete game");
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
                        using var document = JsonDocument.Parse(File.ReadAllText(path));
                        var data = new Dictionary<string, object>(StringComparer.Ordinal);
                        foreach (var property in document.RootElement.EnumerateObject())
                            data[property.Name] = property.Value.Clone();
                        data["replayId"] = id;
                        string temp = path + ".replay.tmp";
                        File.WriteAllText(temp, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
                        File.Move(temp, path, true);
                        if (_gamesDirectory == null) Cloud.CloudSync.EnqueueGame(path);
                        _log?.Invoke("play log: linked replay " + id);
                    }
                    catch (Exception e) { _log?.Invoke("play log: replay link deferred: " + e.Message); }
                    return;
                }
                _log?.Invoke("play log: no matching HS Replay Watcher recording found");
            });
        }

        private string FilePath()
        {
            string dir = _gamesDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "LuguanWang", "games");
            try { Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, _start.ToString("yyyyMMdd_HHmmss") + ".json");
        }

        /// <summary>The file: what the game was, then one line per shop turn.</summary>
        private void Save(bool final = false)
        {
            if (_lastTurn == 0 && !final) return;
            try
            {
                var doc = new
                {
                    startedAt = _start.ToString("yyyy-MM-dd HH:mm:ss"),
                    hero = _hero,
                    duos = _duos,
                    localPlayerId = _me,
                    place = _place,
                    tier = _tier,
                    lastTurn = _lastTurn,
                    replayId = _replayId,
                    available = _available,
                    banned = _banned,
                    final = final,
                    turns = _turns,
                    opponents = _opponents.OrderBy(kv => kv.Key).Select(kv => new
                    {
                        turn = kv.Key, players = kv.Value.Values.OrderBy(p => p.PlayerId).ToList()
                    }).ToList()
                };
                string path = FilePath();
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(doc,
                    new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temp, path, overwrite: true);
                if (final && _gamesDirectory == null) Cloud.CloudSync.EnqueueGame(FilePath());
            }
            catch (Exception e)
            {
                _log?.Invoke("play log: save failed " + e.Message);
            }
        }
    }
}
