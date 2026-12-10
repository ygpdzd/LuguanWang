using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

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
        private bool _duos;
        private int _me;                      // the walk's local player id — the log's player ids speak it too
        private PowerLogTailer _tailer;
        private bool _logSource;              // the log delivered at least one own-player action this game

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
            /// <summary>The turn's actions in the order they happened. The four lists above are
            /// grouped by kind (kind-internal order is exact), so the sequence 打了A→卖了B→施放了C
            /// is reproduced from here, not from them. The log source fills it precisely; the
            /// hand-diff fallback fills it in poll order — a good approximation, not a promise.</summary>
            public List<Step> Steps { get; set; } = new List<Step>();
        }

        public sealed class Step
        {
            /// <summary>played | sold | cast | golden.</summary>
            public string Action { get; set; }
            public string CardId { get; set; }
            public int Cost { get; set; }
        }

        public sealed class PlayedCard
        {
            public string CardId { get; set; }
            public int Cost { get; set; }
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
            _duos = state.Duos;
            if (state.LocalPlayerId > 0) _me = state.LocalPlayerId;

            // ── the precise source: the game's own action log ────────────────────────────────
            if (_tailer != null)
            {
                bool recruit = state.Live && !state.Combat && state.Turn > 0 && _inGame;
                while (_tailer.Events.Count > 0)
                {
                    var ev = _tailer.Events.Dequeue();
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
                    line.Steps.Add(new Step { Action = ev.Kind, CardId = ev.CardId ?? known.CardId, Cost = known.Cost });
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

            Save();   // small file; rewriting it every poll is cheaper than losing a game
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
            _duos = duos;
            _haveHand = false;
            _lastRecruitTurn = 0;
            _hand.Clear();
            _turns.Clear();
            _me = 0;
            _logSource = false;               // a fresh game lets the log prove itself again
            _log?.Invoke("play log: game started, hero " + hero);
        }

        private void EndGame()
        {
            if (!_inGame) return;
            _inGame = false;
            if (!string.IsNullOrEmpty(_hero) && _hero != "?" && _place > 0)
            {
                Save(final: true);
                _log?.Invoke("play log: game ended, " + _turns.Count + " turns -> " + FilePath());
            }
            else
                _log?.Invoke("play log: discarded incomplete game");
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
            if (_turns.Count == 0 && !final) return;
            try
            {
                var doc = new
                {
                    startedAt = _start.ToString("yyyy-MM-dd HH:mm:ss"),
                    hero = _hero,
                    duos = _duos,
                    place = _place,
                    tier = _tier,
                    final = final,
                    turns = _turns
                };
                File.WriteAllText(FilePath(), JsonSerializer.Serialize(doc,
                    new JsonSerializerOptions { WriteIndented = true }));
                if (final && _gamesDirectory == null) Cloud.CloudSync.EnqueueGame(FilePath());
            }
            catch (Exception e)
            {
                _log?.Invoke("play log: save failed " + e.Message);
            }
        }
    }
}
