using System;
using System.Collections.Generic;
using System.Linq;

namespace LuguanWang.Game;

internal sealed record CombatGain(int Source, string Card, long Attack, long Health);
internal sealed record CombatCredit(int Seat,int Id,string Card,int Slot)
{
    internal int Descendants, Kills, BeforeSwing, Targeted, ShieldsBroken, ShieldsSpent, Summons, SummonKills;
    internal long SummonDamage;
    internal bool SameCardReturn;
    internal long Damage, Attack, Health;
    internal long Gain => Attack+Health;
}

internal static class CombatContributions
{
    internal static void CheckForTest()
    {
        BattleBody Unit(int id)=>new(id,"card"+id,8,5,0,false);
        var root=Unit(1);
        var child=Unit(2);
        var token=Unit(3);
        var foe=Unit(4);
        int shield=(int)CombatKeyword.Shield;
        BattleMoment E(string kind,int side,int from,int to,BattleBody[] home,BattleBody[] away,int segment=1)
            =>new(segment,kind,side,from,to,[home,away],""){HomeSeat=1,AwaySeat=segment+3};
        var credits=Read([
            E("opening",0,0,0,[root with {Flags=shield}],[foe with {Flags=shield}]),
            E("attack",2,4,1,[root with {Flags=shield}],[foe with {Flags=shield}]),
            E("attack",1,1,4,[root],[foe]),
            E("death",1,1,0,[],[foe]),
            E("summon",1,1,2,[child],[foe]),
            E("summon",1,2,3,[child,token],[foe]),
            E("relay",0,0,0,[token],[foe],2),
            E("attack",1,3,4,[token],[foe],2),
            E("damage",2,0,4,[token],[foe with {Health=-3}],2) with {DamageFrom=3,HitAmount=8},
            E("death",2,4,0,[token],[],2)
        ]);
        var leader=credits.Single(c=>c.Id==1);
        if(leader.ShieldsSpent!=1 || leader.ShieldsBroken!=1 || leader.Descendants!=2 ||
            leader.SummonDamage!=5 || leader.SummonKills!=1 || credits.Sum(c=>c.Damage)!=5 ||
            credits.Single(c=>c.Id==3).BeforeSwing!=1)
            throw new InvalidOperationException("combat credit: shields, relay, overkill or descendant attribution");
    }

    // Only normalized, recorded events enter this calculation. Never use a simulation tape.
    internal static CombatCredit[] Read(BattleMoment[] events)
    {
        var totals=new Dictionary<(int,int),CombatCredit>();
        var pending=new Dictionary<int,CombatCredit>();
        var seen=new Dictionary<int,BattleBody>();
        var friendly=new HashSet<int>();
        var slots=new Dictionary<int,int>();
        var swung=new HashSet<(int Seat,int Id)>();
        var parents=new Dictionary<(int Seat,int Id),CombatCredit>();
        var summoned=new HashSet<(int Seat,int Id)>();
        BattleMoment attack=null;
        bool spent=false, broken=false;
        int exchange=-1;
        foreach(var e in events) {
            if(e.Rows is not {Length:2} || e.Rows[0]==null || e.Rows[1]==null)continue;
            if(e.Exchange!=exchange) {
                exchange=e.Exchange; attack=null; pending.Clear(); seen.Clear(); friendly.Clear(); slots.Clear();
            }
            CombatCredit Credit(int id,string card) {
                var key=(e.HomeSeat,id);
                if(!totals.TryGetValue(key,out var credit))
                    totals[key]=credit=new(e.HomeSeat,id,card,slots.GetValueOrDefault(id));
                return credit;
            }
            if(e.Kind is "opening" or "relay")
                for(int i=0;i<e.Rows[0].Length;i++)slots[e.Rows[0][i].Id]=i+1;
            // The two shield changes can arrive on different damage packets.
            // Only compare the named combatants while resolving this attack.
            if(attack!=null && attack.Controller is 1 or 2 && (!spent || !broken)) {
                int homeId=attack.Controller==1?attack.Source:attack.Target;
                int awayId=attack.Controller==1?attack.Target:attack.Source;
                var home=attack.Rows[0].FirstOrDefault(x=>x.Id==homeId);
                var away=attack.Rows[1].FirstOrDefault(x=>x.Id==awayId);
                bool Lost(BattleBody before,int side) =>
                    (before.Flags & (int)CombatKeyword.Shield)!=0 &&
                    e.Rows[side].Any(x=>x.Id==before.Id && (x.Flags & (int)CombatKeyword.Shield)==0);
                if(home!=null && away!=null) {
                    if(!spent && away.Attack>0 && Lost(home,0)) {
                        Credit(home.Id,home.Card).ShieldsSpent++;
                        spent=true;
                    }
                    if(!broken && home.Attack>0 && Lost(away,1)) {
                        Credit(home.Id,home.Card).ShieldsBroken++;
                        broken=true;
                    }
                }
            }
            if(e.Kind=="summon" && e.Controller==1 && e.Target>0 && e.Source!=e.Target &&
                friendly.Contains(e.Source) && seen.TryGetValue(e.Source,out var creator) &&
                summoned.Add((e.HomeSeat,e.Target))) {
                var parent=Credit(e.Source,creator.Card);
                parent.Summons++;
                parent.SameCardReturn=parent.Summons==1 && creator.Card==e.Cause;
                parents[(e.HomeSeat,e.Target)]=parent;
            }
            if(e.Kind=="attack") {
                attack=e; spent=broken=false;
                if(e.Controller==2) {
                    swung.Add((e.AwaySeat,e.Source));
                    if(e.Rows[0].FirstOrDefault(x=>x.Id==e.Target) is {} defender)
                        Credit(defender.Id,defender.Card).Targeted++;
                }
            }
            else if(e.Kind!="damage")attack=null;
            if(e.Kind=="death" && e.Controller==2 && pending.Remove(e.Source,out var killer)) {
                killer.Kills++;
                if(!swung.Contains((e.AwaySeat,e.Source)))killer.BeforeSwing++;
            }
            if(e.Kind=="damage" && e.Controller==2 && e.Target>0) {
                int source=e.DamageFrom;
                // Old recordings: only infer a direct hit or counterattack on the two named units.
                if(source==0 && attack!=null) {
                    if(attack.Controller==1 && attack.Target==e.Target)source=attack.Source;
                    if(attack.Controller==2 && attack.Source==e.Target)source=attack.Target;
                }
                var target=e.Rows[1].FirstOrDefault(x=>x.Id==e.Target);
                if(target!=null && seen.TryGetValue(e.Target,out var previous) && previous.Health>0) {
                    // When the packet is recorded, use its post-hit health: a buff can
                    // have landed since the last visible board snapshot.
                    long amount=e.HitAmount>0?(long)e.HitAmount+Math.Min(0,target.Health):
                        previous.Health-Math.Max(0,target.Health);
                    if(amount>0) {
                        pending.Remove(e.Target);
                        if(friendly.Contains(source) && seen.TryGetValue(source,out var actor) && !string.IsNullOrEmpty(actor.Card)) {
                            var credit=Credit(source,actor.Card);
                            credit.Damage+=amount;
                            var poison=(int)(CombatKeyword.Poisonous|CombatKeyword.Venomous);
                            if(target.Health<=0 || (attack!=null && (actor.Flags&poison)!=0))
                                pending[e.Target]=credit;
                        }
                    }
                }
            }
            foreach(var body in e.Rows[0])friendly.Add(body.Id);
            foreach(var gain in e.Gains??[]) {
                if(gain.Source<=0 || !friendly.Contains(gain.Source))continue;
                var c=Credit(gain.Source,gain.Card); c.Attack+=gain.Attack; c.Health+=gain.Health;
            }
            foreach(var body in e.Rows[0])seen[body.Id]=body;
            foreach(var body in e.Rows[1])seen[body.Id]=body;
        }
        // Allocate each descendant's direct results once to its root. Keep the
        // direct damage columns intact for the player's damage share.
        foreach(var (child,parent) in parents) {
            var root=parent;
            int depth=0;
            while(depth<parents.Count && parents.TryGetValue((root.Seat,root.Id),out var ancestor)) {
                root=ancestor;
                depth++;
            }
            if(depth==parents.Count)continue; // inconsistent creator cycle
            root.Descendants++;
            if(totals.TryGetValue(child,out var unit)) {
                root.SummonDamage+=unit.Damage;
                root.SummonKills+=unit.Kills;
            }
        }
        return totals.Values.ToArray();
    }
}

internal sealed partial class CombatLog
{
    private readonly Stack<(string Kind,int Id)> _effectSources=new();
    private void PushEffect(string line)
    {
        int start=line.IndexOf(" Entity=",StringComparison.Ordinal);
        if(start<22 || _turn<=0 || _turn%2!=0) { _effectSources.Push(("",0));return; }
        var entity=line.AsSpan(start+8);
        int end=entity.IndexOf(' ');
        int id=entity.StartsWith("[")?Number(Bracket.Match(line).Groups["id"].Value):
            int.TryParse(end<0?entity:entity[..end],out int n)?n:0;
        _effectSources.Push((line[22..start],id));
    }

    private int EffectMinion(bool damage,Entity target)
    {
        if(!_effectSources.TryPeek(out var block))return 0;
        if(block.Kind=="ATTACK" && damage) {
            int a=_game?.Get("PROPOSED_ATTACKER")??0, b=_game?.Get("PROPOSED_DEFENDER")??0;
            if(a<=0 || b<=0 || block.Id!=a)return 0;
            return target.Id==a?b:a;
        }
        if(block.Kind is not ("TRIGGER" or "POWER") || !_entities.TryGetValue(block.Id,out var actor))return 0;
        if(actor.Type=="ENCHANTMENT" && !_entities.TryGetValue(actor.Get("CREATOR"),out actor))return 0;
        return actor.Type=="MINION" ? actor.Id:0;
    }

    private void AttributeGain(RoundEvidence round,CombatOpening frame,Entity target,string tag,int delta)
    {
        if(delta<=0 || round.Winner>0 || !_liveRow.Contains(target) || target.Zone!="PLAY")return;
        int source=EffectMinion(false,target);
        if(source<=0 || !_entities.TryGetValue(source,out var actor) || actor.Controller!=target.Controller ||
            string.IsNullOrEmpty(actor.Card))return;
        var key=(frame.Exchange,source);
        var gain=round.Gains.GetValueOrDefault(key)??new CombatGain(source,actor.Card,0,0);
        round.Gains[key]=tag=="ATK"?gain with {Attack=gain.Attack+delta}:gain with {Health=gain.Health+delta};
    }

    internal CombatCredit[] CompletedCredits(int turn,int me)
    {
        if(!_rounds.TryGetValue(turn,out var round) || !round.Complete || round.Exchanges.Count==0 ||
            round.Exchanges.Any(f=>f.Sides.Count!=2 || !f.Sides.Any(s=>s.Controller==me)))return null;
        return round.Credits??=CombatContributions.Read(RecordedEvents(round)
            .Select(e=>BattleReview.Normalize(e,round.Exchanges[e.Exchange-1],me)).ToArray());
    }

    private static BattleMoment[] RecordedEvents(RoundEvidence round)
    {
        var tape=round.Moments.ToArray();
        foreach(var group in round.Gains.GroupBy(x=>x.Key.Exchange)) {
            int i=Array.FindLastIndex(tape,e=>e.Exchange==group.Key);
            if(i>=0)tape[i]=tape[i] with {Gains=group.Select(x=>x.Value).ToArray()};
        }
        return tape;
    }
}
