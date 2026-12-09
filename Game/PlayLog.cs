using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace LuguanWang.Game
{
    /// <summary>
    /// The play log: what a game was, and what happened to the hand during each shop turn.
    ///
    /// One JSON file per game under <c>%APPDATA%\LuguanWang\games\</c>, written when the match
    /// ends (and re-written after every turn, so a crash mid-game costs nothing). The file is
    /// the whole product here — the statistics that will one day read it (per-card played rate,
    /// average placement) need nothing but these files.
    ///
    /// A card that left the hand between two polls is classified by where the entity went —
    /// entity ids survive zone moves, so the destination map is the event stream:
    /// play = 打出 (a spell likewise = 施放), graveyard/setaside = 卖出 (minions) or cast
    /// residue (spells, which land in setaside when done), and a card gone from everywhere
    /// while a same-card entity appeared in hand = 合成升金, not an action at all.
    /// </summary>
    internal sealed class PlayRecorder
    {
        private readonly Action<string> _log;

        private bool _inGame;
        private DateTime _start;
        private string _hero;                 // the local seat's hero card id — a change is a new game
        private int _lastRecruitTurn;         // the turn whose hand the snapshot below belongs to
        private bool _haveHand;
        private readonly Dictionary<int, (string CardId, int Cost, bool Spell)> _hand = new Dictionary<int, (string, int, bool)>();
        private readonly List<TurnLine> _turns = new List<TurnLine>();
        private int _place, _tier;
        private bool _duos;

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
            if (hero == null) hero = "?";

            if (!_inGame || hero != _hero)
                StartGame(hero, state.Duos);

            if (place > 0) _place = place;
            if (tier > 0) _tier = tier;
            _duos = state.Duos;

            // Hand diffs only count inside shop turns — the fight's copies never touch this hand,
            // but the turn counter moves under it, so gate on the recruit phase explicitly.
            if (!state.Combat && state.Turn > 0)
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
                                line.Played.Add(new PlayedCard { CardId = cardId, Cost = cost });
                            else                                                     // graveyard / setaside
                                (spell ? line.Cast : line.Sold)
                                    .Add(new PlayedCard { CardId = cardId, Cost = cost });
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
                                line.Golden.Add(new PlayedCard { CardId = cardId, Cost = cost });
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
            _log?.Invoke("play log: game started, hero " + hero);
        }

        private void EndGame()
        {
            if (!_inGame) return;
            _inGame = false;
            Save(final: true);
            _log?.Invoke("play log: game ended, " + _turns.Count + " turns -> " + FilePath());
        }

        private string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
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
            }
            catch (Exception e)
            {
                _log?.Invoke("play log: save failed " + e.Message);
            }
        }
    }
}
