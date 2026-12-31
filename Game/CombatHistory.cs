using System;
using System.Collections.Generic;
using System.Linq;
using static LuguanWang.Game.PlayRecorder;

namespace LuguanWang.Game
{
    internal sealed partial class CombatLog
    {
        // Keep the results separate from the prediction. A full combat, including
        // relay exchanges, can be delivered by one log read before the UI catches up.
        private sealed class RoundEvidence
        {
            public DateTime At;
            public readonly List<(int Controller, CombatPlayerSnapshot Side)> Opening = new();
            public readonly Dictionary<int, CombatPlayerSnapshot> Active = new();
            public readonly Dictionary<int, int> FirstOpponent = new();
            public int Winner, Defender;
            public int? Damage;
            public bool Complete, Attacked, Archived;
            public readonly List<CombatOpening> Exchanges = new();
            public CombatCredit[] Credits;
            public readonly Dictionary<(int Exchange,int Source),CombatGain> Gains=new();
            public readonly List<BattleMoment> Moments = new();
        }
        private readonly Dictionary<int, RoundEvidence> _rounds = new();
        private int _pendingDamage;
        private readonly Dictionary<int, CombatPlayerSnapshot> _shopBoards = new();

        private static List<CombatMinionSnapshot> HistoryBoard(IEnumerable<CombatMinion> cards) =>
            cards.Select((m, i) => new CombatMinionSnapshot
            {
                Position = i + 1, CardId = m.Card, Attack = m.Attack, Health = m.Health, Golden = m.Golden,
                Keywords = HistoryKeywords.Where(x => (m.Keywords & x.Flag) != 0).Select(x => x.Text).ToList()
            }).ToList();

        // Capture the board at PLAY. A later sale, triple or combat copy must not
        // change the evidence for an earlier spell. POWER counts are checked separately.
        internal string SpellRepeatSource(int player, int targetId)
        {
            // Duos also assigns COPIED_FROM_ENTITY_ID to the real recruit board.
            // Reject overlapping positions instead of rejecting all copied entities.
            bool OnBoard(Entity e) => e.Controller == player && e.Type == "MINION" && e.Zone == "PLAY" &&
                e.Get("ZONE_POSITION") is >= 1 and <= 7 && e.Get("HEALTH") > e.Get("DAMAGE");
            if (_turn % 2 != 1 || player <= 0 || !_entities.TryGetValue(targetId, out var target) || !OnBoard(target))
                return null;
            string source = null;
            int occupied = 0;
            foreach (var e in _entities.Values)
            {
                if (e.Controller != player || e.Zone is not ("PLAY" or "SECRET")) continue;
                // Temporal Tampering and Replica Cathedral can also repeat spells.
                if (e.Card is "BG28_Reward_501" or "BG30_MagicItem_434") return null;
                if (!OnBoard(e)) continue;
                int position = 1 << e.Get("ZONE_POSITION");
                if ((occupied & position) != 0) return null;
                occupied |= position;
                if (e.Card is not ("BG35_883" or "BG35_883_G") || e.Get("SILENCED") != 0) continue;
                if (source != null) return null;
                source = e.Card;
            }
            return source;
        }

        private void RecordShopBoard(int nextTurn, Entity hero)
        {
            if (!_duos || hero.Controller != hero.Get("PLAYER_ID")) return;
            var board = _entities.Values.Where(e => e.Controller == hero.Controller && e.Zone == "PLAY" && e.Type == "MINION")
                .OrderBy(e => e.Get("ZONE_POSITION")).ToArray();
            if (board.Length > 7 || board.Where((e, i) => e.Get("ZONE_POSITION") != i + 1 || e.Card.Length == 0 ||
                e.Get("COPIED_FROM_ENTITY_ID") > 0 || e.Get("HEALTH") <= e.Get("DAMAGE")).Any()) return;
            _shopBoards[nextTurn / 2] = new CombatPlayerSnapshot { PlayerId = hero.Controller, Local = true,
                Hero = MatchReader.NormHero(hero.Card), Board = HistoryBoard(board.Select(Snapshot)) };
        }
        internal static readonly (CombatKeyword Flag, string Text)[] HistoryKeywords =
        {
            (CombatKeyword.Taunt,"嘲讽"), (CombatKeyword.Shield,"圣盾"), (CombatKeyword.Windfury,"风怒"),
            (CombatKeyword.MegaWindfury,"超级风怒"), (CombatKeyword.Reborn,"复生"), (CombatKeyword.Venomous,"烈毒"),
            (CombatKeyword.Poisonous,"剧毒"), (CombatKeyword.Stealth,"潜行"), (CombatKeyword.Immune,"免疫"),
            (CombatKeyword.Resilient,"坚韧"), (CombatKeyword.CantAttack,"无法攻击")
        };

        private bool OpeningSpell(string id) => _cards?.ByExternalId(id)?.IsSpell == true ||
            id?.StartsWith("TB_Bacon_Secrets_", StringComparison.Ordinal) == true;

        private void RecordOpening(CombatOpening frame, List<Entity> frozen)
        {
            if (!_rounds.TryGetValue(frame.Round, out var round))
                _rounds[frame.Round] = round = new RoundEvidence { At = frame.At };
            round.Exchanges.Add(frame);
            _liveRow.Clear();
            foreach (var e in frozen)
                _liveRow.Add(e);
            Moment(frame,round,"opening",0,0,0,frame.At);
            // On a relay, the first opponent of the local seat can differ from the team's first opponent.
            var a = frame.Sides[0].Seat;
            var b = frame.Sides[1].Seat;
            if (a > 0 && b > 0)
            {
                round.FirstOpponent.TryAdd(a, b);
                round.FirstOpponent.TryAdd(b, a);
            }
            round.Attacked = false;
            foreach (var side in frame.Sides)
            {
                if (side.Continuing) continue;
                var hero = _entities.Values.FirstOrDefault(e => e.Type == "HERO" && e.Zone == "PLAY" &&
                    e.Controller == side.Controller && e.Get("PLAYER_ID") == side.Seat);
                var snapshot = new CombatPlayerSnapshot
                {
                    PlayerId = side.Seat, Hero = MatchReader.NormHero(hero?.Card), HeroPower = side.HeroPower,
                    OpeningEffects = side.Effects.Where(OpeningSpell).Distinct(StringComparer.Ordinal).ToList(), TriggeredEffects = new(),
                    Board = HistoryBoard(side.Minions)
                };
                round.Opening.Add((side.Controller, snapshot));
                round.Active[side.Controller] = snapshot;
            }
        }

        private readonly HashSet<Entity> _liveRow = new();
        private BattleBody[][] MomentRows(CombatOpening frame) =>
            frame.Sides.Select(s=>_liveRow.Where(e=>e.Controller==s.Controller && e.Zone=="PLAY" && e.Type=="MINION" &&
                e.Card.Length>0 && e.Get("ZONE_POSITION") is >=1 and <=7).OrderBy(e=>e.Get("ZONE_POSITION")).Take(7)
                .Select(e=>new BattleBody(e.Id,e.Card,e.Get("ATK"),e.Get("HEALTH")-e.Get("DAMAGE"),(int)Keywords(e),e.Get("PREMIUM")>0 || PrintedId(e.Card) != e.Card) {
                    ConstructPart = e.Get("MODULAR_ENTITY_PART_2") > 0 ? e.Get("MODULAR_ENTITY_PART_1") : 0
                }).ToArray()).ToArray();
        private void Moment(CombatOpening frame, RoundEvidence round,string kind,int controller,int source,int target,DateTime at,string cause=null)
        {
            if (round.Moments.Count >= 2048 || round.Winner>0 || (controller>0 && !frame.Sides.Any(s=>s.Controller==controller))) return;
            round.Moments.Add(new(frame.Exchange,kind,controller,source,target,MomentRows(frame),at.ToString("HH:mm:ss.fff"),cause));
        }
        // An existing Automaton can receive its summon aura after PROPOSED_DEFENDER
        // but before attack confirmation. Never carry damage or rally changes back.
        private void ConfirmAutomatonGrowth(RoundEvidence round, CombatOpening frame, int attacker)
        {
            var events = round.Moments;
            if (events.Count < 2 || events[^1] is not { Kind: "attack" } attack ||
                attack.Exchange != frame.Exchange || attack.Source != attacker ||
                attack.Target != _game.Get("PROPOSED_DEFENDER") || events[^2] is not { Kind: "summon" } summon ||
                summon.Exchange != attack.Exchange || PrintedId(summon.Cause ?? "") != "BG_TTN_401") return;
            for (int side = 0; side < attack.Rows.Length; side++)
            {
                if (frame.Sides[side].Controller != summon.Controller || !attack.Rows[side].Any(v => v.Id == summon.Target)) continue;
                var row = attack.Rows[side];
                for (int i = 0; i < row.Length; i++)
                {
                    var v = row[i];
                    if (v.Id == summon.Target || PrintedId(v.Card) != "BG_TTN_401" ||
                        !_entities.TryGetValue(v.Id, out var live) || live.Zone != "PLAY" || live.Controller != summon.Controller) continue;
                    int k = v.Gold ? 2 : 1;
                    int a = live.Get("ATK"), h = live.Get("HEALTH") - live.Get("DAMAGE");
                    if (a - v.Attack == 4 * k && h - v.Health == 2 * k)
                        row[i] = v with { Attack = a, Health = h };
                }
            }
        }

        private void TrackHeroAttack(int defenderId, DateTime at)
        {
            if (defenderId>0 && Latest is {} frame && frame.Round*2==_turn && _rounds.TryGetValue(frame.Round,out var evidence) &&
                _entities.TryGetValue(_game.Get("PROPOSED_ATTACKER"),out var source) && _entities.TryGetValue(defenderId,out var target) &&
                source.Controller!=target.Controller && source.Type==target.Type && source.Type is "MINION" or "HERO")
                Moment(frame,evidence,source.Type=="HERO" ? "end" : "attack",source.Controller,source.Id,defenderId,at);
            if (defenderId > 0 && _turn > 0 && _turn % 2 == 0 && _rounds.TryGetValue(_turn / 2, out var round) &&
                _entities.TryGetValue(_game.Get("PROPOSED_ATTACKER"), out var attacker) && attacker.Type == "HERO" &&
                _entities.TryGetValue(defenderId, out var defender) && defender.Type == "HERO" &&
                attacker.Controller != defender.Controller && round.Active.ContainsKey(attacker.Controller) && round.Active.ContainsKey(defender.Controller))
            {
                round.Winner = attacker.Controller;
                round.Defender = defender.Id;
            }
        }

        private void TrackResult(string line,DateTime at)
        {
            if (_turn <= 0 || _turn % 2 != 0 || !_rounds.TryGetValue(_turn / 2, out var round)) return;
            if (line.StartsWith("BLOCK_START BlockType=TRIGGER ", StringComparison.Ordinal))
            {
                var match = Bracket.Match(line);
                string card = match.Groups["card"].Value;
                int side = Number(match.Groups["side"].Value);
                int sourceId=Number(match.Groups["id"].Value);
                const string trigger="BLOCK_START BlockType=TRIGGER Entity=";
                if(line.StartsWith(trigger,StringComparison.Ordinal) && line.Length>trigger.Length && char.IsDigit(line[trigger.Length])) {
                    int end=line.IndexOf(' ',trigger.Length);
                    sourceId=Number(end<0?line[trigger.Length..]:line[trigger.Length..end]);
                    if(!_entities.TryGetValue(sourceId,out var entity))return;
                    side=entity.Controller;card=entity.Card;
                }
                if (Latest?.Round==_turn/2 && line.Contains("TriggerKeyword=DEATHRATTLE",StringComparison.Ordinal) && sourceId>0)
                    Moment(Latest,round,"rattle",side,sourceId,0,at,card);
                if (round.Active.TryGetValue(side, out var source) && (OpeningSpell(card) ||
                    (line.Contains("TriggerKeyword=START_OF_COMBAT", StringComparison.Ordinal) && _cards?.ByExternalId(card)?.IsSpell == true)))
                {
                    if (!round.Attacked || card.StartsWith("TB_Bacon_Secrets_", StringComparison.Ordinal))
                        source.TriggeredEffects.Add(card);
                }
            }
            if (line.StartsWith("BLOCK_START BlockType=ATTACK ", StringComparison.Ordinal)) round.Attacked = true;
            // Only the damage packet belonging to the actual defending hero counts.
            // ATK is uncapped, and armor changes also occur during recruitment.
            const string prefix = "META_DATA - Meta=DAMAGE Data=";
            if (_pendingDamage > 0)
            {
                if (line.StartsWith("Info[0] = ", StringComparison.Ordinal))
                {
                    string target = line[10..];
                    if ((target.StartsWith('[') ? Number(Bracket.Match(target).Groups["id"].Value) : Number(target)) == round.Defender)
                    {
                        round.Damage = _pendingDamage;
                        if (Latest?.Round == _turn / 2 && round.Winner > 0)
                            Latest.Audit.Observe(round.Winner, _pendingDamage);
                    }
                }
                _pendingDamage = 0;
            }
            if (round.Defender > 0 && _game.Get("PROPOSED_DEFENDER") == round.Defender && line.StartsWith(prefix, StringComparison.Ordinal))
            {
                int end = line.IndexOf(' ', prefix.Length);
                if (end > prefix.Length) _pendingDamage = Number(line[prefix.Length..end]);
            }
        }

        internal void Archive(int number,int me,string hero,DateTime started,string[] tribes,bool final)
        {
            if (_cards==null || !_rounds.TryGetValue(number,out var r) || r.Archived || (!final && !r.Complete) ||
                r.Exchanges.Count==0 || !r.Opening.Any(x=>x.Controller==me)) return;
            var age=r.At-started;
            if(age.TotalHours < -12) age+=TimeSpan.FromDays(1);
            if(age.TotalSeconds < -150 || age.TotalHours>3 || r.Opening.Any(x=>x.Side.PlayerId==me && x.Controller!=me)) return;
            var frames=r.Exchanges.ToArray(); var events=RecordedEvents(r);
            var store=_cards;
            r.Archived=true;
            BattleArchive.Enqueue(()=>BattleArchive.Save(store,started.ToString("yyyy-MM-dd HH:mm:ss"),hero,me,tribes,frames,events));
        }
        internal void ApplyRound(TurnLine turn, int me, string hero, DateTime started)
        {
            if (!_rounds.TryGetValue(turn.Turn, out var round) || me <= 0) return;
            var age = round.At - started;
            if (age.TotalHours < -12) age += TimeSpan.FromDays(1);
            if (age.TotalSeconds < -150 || age.TotalHours > 3) return;
            if (!round.Opening.Any(x => x.Controller == me) || round.Opening.Any(x => x.Side.PlayerId == me &&
                (x.Controller != me || (!string.IsNullOrEmpty(x.Side.Hero) && MatchReader.NormHero(hero) != x.Side.Hero)))) return;
            foreach (var (controller, side) in round.Opening)
            {
                side.Local = controller == me && side.PlayerId == me;
                side.Teammate = controller == me && side.PlayerId != me;
            }
            turn.Opening = round.Opening.Select(x => x.Side).ToList();
            // If the partner alone finished the fight, the local player never got a combat copy.
            // Only use a verified recruiting board from the same round and the same player.
            if (!turn.Opening.Any(s => s.Local) && _shopBoards.TryGetValue(turn.Turn, out var own) &&
                own.PlayerId == me && own.Hero == MatchReader.NormHero(hero)) turn.Opening.Add(own);
            turn.OpponentSeat = round.FirstOpponent.GetValueOrDefault(me);
            turn.Result = round.Winner > 0 ? (round.Winner == me ? "win" : "loss") : round.Complete ? "tie" : null;
            turn.CombatDamage = turn.Result == "tie" ? 0 : round.Damage;
        }
    }
}
