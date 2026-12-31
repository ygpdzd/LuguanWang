using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;

namespace LuguanWang.Game;

internal static class BattleReview
{
    private static string ReplayId(string id) => id is "BG23_HERO_201pt2" or "BG23_HERO_201pt3"
        ? "BG23_HERO_201pt" : CombatLog.PrintedId(id);
    internal static BattleMoment[] Actual(BattleFile doc) => doc.Events.Select(e=>
        Normalize(e,doc.Frames[e.Exchange-1].Opening,doc.Local)).ToArray();

    internal static BattleMoment Normalize(BattleMoment e,CombatOpening frame,int local)
    {
        var sides=frame.Sides;
        return e with { Controller=e.Controller==0?0:e.Controller==local?1:2,
            HomeSeat=sides.First(s=>s.Controller==local).Seat,
            AwaySeat=sides.First(s=>s.Controller!=local).Seat,
            Rows=sides[0].Controller==local?e.Rows:e.Rows.Reverse().ToArray(),
            Kind=e.Kind=="opening" && e.Exchange>1?"relay":e.Kind };
    }

    internal static BattleMoment[] Simulate(CombatNative.Trial input,IEnumerable<string> cards)
    {
        return Replay(input,cards,out _);
    }
    internal static (BattleMoment[] Tape,string Note) Guided(CombatNative.Trial input,IEnumerable<string> cards,BattleMoment[] actual)
    {
        var attacks=actual.Where(e=>e.Kind=="attack").ToArray();
        var guide=new List<object[]>();
        var constructs=new List<int[]>();
        var summons=new HashSet<(int Exchange,int Side,int Id)>();
        int pos=0;
        foreach(var e in attacks) {
            if(e.Controller is not (1 or 2) || e.Rows.Length!=2) break;
            int from=Array.FindIndex(e.Rows[e.Controller-1],x=>x.Id==e.Source);
            int to=Array.FindIndex(e.Rows[2-e.Controller],x=>x.Id==e.Target);
            if(from<0 || to<0 || e.Rows.Any(row=>row.Any(x=>string.IsNullOrEmpty(x.Card)))) break;
            // Component tags can arrive after the initial summon. Only use a new
            // entity seen entering this side since the preceding attack.
            while (pos<actual.Length && !ReferenceEquals(actual[pos],e)) {
                var step=actual[pos++];
                if(step.Kind=="summon" && step.Target>0) summons.Add((step.Exchange,step.Controller,step.Target));
            }
            for(int side=0;side<2;side++)
                for(int slot=0;slot<e.Rows[side].Length;slot++) {
                    var body=e.Rows[side][slot];
                    if(body.ConstructPart>0 && !body.Gold && summons.Contains((e.Exchange,side+1,body.Id)))
                        constructs.Add([guide.Count,side+1,slot,body.ConstructPart]);
                }
            summons.Clear();
            guide.Add([e.Exchange,e.Controller,from,to,e.Rows.Select(row=>row.Select(x=>new object[]{x.Card,x.Gold,x.Attack,x.Health}).ToArray()).ToArray(),e.Rows.Select(row=>row.Select(x=>x.Flags).ToArray()).ToArray()]);
        }
        if(guide.Count==0) return (Simulate(input,cards),"缺少可用攻击记录，使用随机模拟");
        CombatSide WithChestEvidence(CombatSide side,int controller)
        {
            int id=side.Counters.ChestEntity;
            if(id<=0 || !actual.Any(e=>e.Exchange>1 && e.Controller==controller && e.Kind=="summon" &&
                e.Source==id && e.Cause=="BG32_330_G")) return side;
            return side with {Counters=side.Counters with {ReplayChestScout=true}};
        }
        var tape=Replay(input with { Guide=guide.ToArray(), Constructs=constructs.ToArray(),
            Ours=WithChestEvidence(input.Ours,1), Theirs=WithChestEvidence(input.Theirs,2),
            OurReserve=WithRelayRattles(input.OurReserve,1,actual),
            TheirReserve=WithRelayRattles(input.TheirReserve,2,actual) },cards.Concat(actual.SelectMany(e=>e.Rows)
                .SelectMany(row=>row).Select(v=>v.Card).Distinct()),out int matched);
        string note=matched<0?"引擎不支持实战对照，使用随机模拟":$"实战攻击已对齐 {matched}/{attacks.Length}"+
            (matched<attacks.Length?" · 后续未锁定":"");
        return (tape,note);
    }
    // A copied magnetic host may expose DEATHRATTLE but omit its component IDs.
    // Infer only the observed summon effect on a private replay copy.
    private static CombatSide WithRelayRattles(CombatSide side, int controller, BattleMoment[] events)
    {
        if (side == null || !side.Minions.Any(Eligible)) return side;
        static bool Eligible(CombatMinion m) => m.Deathrattle && !m.Silenced && ReplayId(m.Card)=="BG26_149" &&
            m.Modifiers is not { Length: > 0 } && m.DarkGifts is not { Length: > 0 };
        var matches = events.Where(e => e.Kind=="relay" && e.Rows.Length==2 &&
            e.Rows[controller-1].Select(v=>(ReplayId(v.Card),v.Gold)).SequenceEqual(
                side.Minions.Select(m=>(ReplayId(m.Card),m.Golden)))).Take(2).ToArray();
        if (matches.Length!=1) return side;
        var opening=matches[0];
        var row=opening.Rows[controller-1];
        var minions=side.Minions.ToArray();
        for (int i=0; i<row.Length; i++) {
            if (!Eligible(minions[i]) || row[i].Id<=0) continue;
            int id=row[i].Id;
            var steps=events.Where(e=>e.Exchange==opening.Exchange && e.Controller==controller && e.Source==id &&
                e.Kind is "death" or "rattle" or "summon").ToArray();
            if (steps.Length<3 || steps[0].Kind!="death") continue;
            var targets=new HashSet<int>();
            int j=1;
            while (j+1<steps.Length && steps[j].Kind=="rattle" && steps[j+1] is { Kind:"summon", Cause:"BG_TTN_401", Target: > 0 } spawn &&
                targets.Add(spawn.Target)) j+=2;
            if (j==1 || targets.Count>7 || (j!=steps.Length && !(j==steps.Length-1 && steps[j].Kind=="summon" && steps[j].Cause==row[i].Card))) continue;
            minions[i]=minions[i] with { Modifiers=Enumerable.Repeat(new CombatModifier("BG32_172e",0),targets.Count).ToArray() };
        }
        return side with { Minions=minions };
    }

    private static BattleMoment[] Replay(CombatNative.Trial input,IEnumerable<string> cards,out int matched)
    {
        var names=new Dictionary<uint,string>();
        foreach(var id in cards.Concat(new[]{input.Ours,input.Theirs,input.OurReserve,input.TheirReserve}
            .Where(x=>x!=null).SelectMany(x=>x.Minions.Concat(x.Hand).Concat(x.RandomShop??[])).Select(x=>x.Card))) {
            if(string.IsNullOrEmpty(id)) continue;
            var normal=ReplayId(id).Replace("_Gt","t");
            uint key=2166136261;
            foreach(byte b in Encoding.UTF8.GetBytes(normal)) key=unchecked((key^b)*16777619);
            names[key]=normal;
        }
        using var doc=JsonDocument.Parse(CombatNative.RunLab(input,true).Trace);
        matched=doc.RootElement.GetArrayLength()>2?doc.RootElement[2].GetInt32():-1;
        int exchange=1, home=input.Ours.Seat, away=input.Theirs.Seat;
        return doc.RootElement[1].EnumerateArray().Select(e=> {
            string kind=e.GetProperty("kind").GetString(); if(kind=="relay") exchange++;
            if(kind=="relay" && e.TryGetProperty("swaps",out var swaps)) {
                if(swaps[0].GetBoolean()) home=input.OurReserve?.Seat??0;
                if(swaps[1].GetBoolean()) away=input.TheirReserve?.Seat??0;
            }
            var rows=e.GetProperty("rows").EnumerateArray().Select(r=>r.EnumerateArray().Select(b=>new BattleBody(
                b[0].GetInt32(),names.GetValueOrDefault(b[1].GetUInt32(),b.GetArrayLength()>6 ? b[6].GetString() : ""),b[2].GetInt32(),b[3].GetInt32(),b[4].GetInt32(),b[5].GetBoolean())).ToArray()).ToArray();
            return new BattleMoment(exchange,kind,e.GetProperty("side").GetInt32(),e.GetProperty("source").GetInt32(),e.GetProperty("target").GetInt32(),rows,"") { HomeSeat=home,AwaySeat=away };
        }).ToArray();
    }
    internal static BattleBody Actor(BattleMoment e,bool target) => e.Controller==0?null:
        e.Rows[target?2-e.Controller:e.Controller-1].FirstOrDefault(b=>b.Id==(target?e.Target:e.Source));
    // Damage tags describe individual victims, whereas the engine emits one post-hit
    // snapshot. Rebirth also emits a summon. Compare only shared event boundaries.
    private sealed record Step(BattleMoment Event,string Card,int Position);
    private static IEnumerable<Step> Steps(BattleMoment[] tape)
    {
        var known=new Dictionary<(int Side,int Entity),string>();
        foreach(var e in tape) {
            if(e.Kind is "opening" or "relay") known.Clear();
            for(int i=0;i<e.Rows.Length;i++) foreach(var body in e.Rows[i])
                if(!string.IsNullOrEmpty(body.Card)) known[(i+1,body.Id)]=ReplayId(body.Card);
            if(e.Kind is not ("attack" or "relay" or "death" or "summon" or "rattle")) continue;
            int id=e.Kind=="summon" && e.Target!=0?e.Target:e.Source;
            var card=string.IsNullOrEmpty(e.Cause)?known.GetValueOrDefault((e.Controller,id)):ReplayId(e.Cause);
            int pos=e.Controller is 1 or 2?Array.FindIndex(e.Rows[e.Controller-1],x=>x.Id==id):-1;
            yield return new(e,card,pos);
        }
    }
    internal static string Compare(BattleMoment[] actual,BattleMoment[] sim)
    {
        static string Label(string kind)=>kind switch {"attack"=>"攻击","death"=>"死亡","rattle"=>"亡语","summon"=>"召唤",_=>"接力"};
        var a=Steps(actual).ToArray(); var b=Steps(sim).ToArray();
        if(a.Length==0) return "没有可核对的实战事件";
        int missing=0;
        for(int i=0;i<Math.Min(a.Length,b.Length);i++) {
            var x=a[i].Event; var y=b[i].Event;
            string prefix=$"第 {i+1} 个事件 · ";
            if(x.Kind!=y.Kind) return prefix+$"实战{Label(x.Kind)}，模拟{Label(y.Kind)}（顺序或记录范围不同）";
            if(x.Exchange!=y.Exchange) return prefix+"接力时点不同";
            if(x.Kind=="relay") continue;
            prefix+=Label(x.Kind)+" · ";
            if(x.Controller is not (1 or 2) || y.Controller is not (1 or 2)) { missing++; continue; }
            if(x.Controller!=y.Controller) return prefix+(x.Kind=="attack"?"攻击方不同，可能受随机先手影响":"所属方不同");
            if(x.Kind!="attack") {
                if(string.IsNullOrEmpty(a[i].Card)||string.IsNullOrEmpty(b[i].Card)) { missing++; continue; }
                if(a[i].Card!=b[i].Card) return prefix+"随从不同，可能受随机选择影响";
                if(x.Kind=="summon") {
                    if(a[i].Position<0||b[i].Position<0) missing++;
                    else if(a[i].Position!=b[i].Position) return prefix+$"位置不同 · 实战 {a[i].Position+1} / 模拟 {b[i].Position+1}";
                }
                continue;
            }
            foreach(bool target in new[]{false,true}) {
                var u=Actor(x,target); var v=Actor(y,target);
                if(string.IsNullOrEmpty(u?.Card)||string.IsNullOrEmpty(v?.Card)) return prefix+"缺少随从身份，无法继续核对";
                if(ReplayId(u.Card)!=ReplayId(v.Card)||u.Gold!=v.Gold) return prefix+(target?"目标不同，可能是随机选择":"攻击随从不同");
                if((u.Attack,u.Health,u.Flags)!=(v.Attack,v.Health,v.Flags)) return prefix+(target?"目标":"攻击者")+"的属性或关键词不同";
            }
        }
        if(a.Length!=b.Length) {
            int i=Math.Min(a.Length,b.Length);
            return $"第 {i+1} 个事件 · "+(a.Length>b.Length?$"模拟记录已结束，实战还有{Label(a[i].Event.Kind)}":$"实战记录已结束，模拟还有{Label(b[i].Event.Kind)}");
        }
        return $"{a.Length} 个可比事件顺序一致"+(missing>0?$" · {missing} 个信息不全":"");
    }
    internal static string Odds(CombatEstimate o)
    {
        if (o.Samples == 0 || o.Attempts == o.Uncertain) return "没有有效样本";
        string Rate(int count, bool win = false)
        {
            if (o.Uncertain == 0) return $"{100d * count / o.Samples:0.0}%";
            var (low, high) = o.OutcomeBounds(count, win);
            return $"{Math.Floor(10000d * low / o.Attempts) / 100:0.##}%–{Math.Ceiling(10000d * high / o.Attempts) / 100:0.##}%";
        }
        var text = $"胜 {Rate(o.Wins,true)}    平 {Rate(o.Ties)}    负 {Rate(o.Losses)}    ·    有效 {o.Attempts-o.Uncertain:N0} / {o.Attempts:N0} 场";
        if (o.IncompleteSamples > 0)
            text += $"\n缺少数据 {o.IncompleteSamples:N0} 场：" + string.Join("、", CombatNative.PoolNames.Where((_,i) => (o.MissingPools & (1UL<<i)) != 0));
        if (o.Unresolved > 0) text += $"    未结算 {o.Unresolved} 场";
        return text;
    }

    internal static string Initiative(CombatEstimate odds)
    {
        if (odds.Uncertain != 0 || odds.Samples == 0) return "";
        static string Rate(int wins,int count) => count == 0 ? "未出现" : $"{100d*wins/count:0.0}%（{count:N0} 场）";
        return $"开局先手胜率  {Rate(odds.FirstWins,odds.FirstSamples)}    后手胜率  {Rate(odds.Wins-odds.FirstWins,odds.Samples-odds.FirstSamples)}";
    }

    internal static List<(int Slot,double Delta)> Factors(CombatNative.Trial trial, CombatEstimate baseline,Func<bool> stale)
    {
        var result = new List<(int Slot,double Delta)>();
        if (baseline.Uncertain != 0 || baseline.Samples != trial.Iterations) return result;
        for (int i=0;i<trial.Ours.Minions.Count;i++)
        {
            if(stale()) throw new OperationCanceledException();
            var row=trial.Ours.Minions.ToArray();
            row[i]=row[i] with { Silenced=true, Keywords=CombatKeyword.None, Deathrattle=false,
                Battlecry=false, Rally=false, Modifiers=null, DarkGifts=null, Crew=null, StoredMinion=null };
            var test=CombatNative.RunLab(trial with { Ours=trial.Ours with { Minions=row } }).Odds;
            if(test.Uncertain==0 && test.Samples==baseline.Samples)
                result.Add((i,100d*(baseline.Wins-test.Wins)/baseline.Samples));
        }
        return result.OrderByDescending(x=>Math.Abs(x.Delta)).ToList();
    }

    internal sealed record PositionTest(CombatNative.Trial Best,int Left,int Right,int Tested,int Total,
        double Before,double After,bool Recommend)
    {
        public bool Verified => Left>=0 && Before>=0 && After>=0;
        public string Verdict => Recommend ? $"交换 {Left+1} ↔ {Right+1} 号位" :
            Total==0 ? "无需换位" : !Verified || Tested<Total ? "阵容资料不足" : "保留当前站位";
    }

    internal static (CombatNative.Trial Best,string Text) Improve(CombatNative.Trial trial,Func<bool> stale, bool live=false)
    {
        var r=TestPositions(trial,stale,live);
        return (r.Best,!r.Recommend?r.Verdict:live?$"{r.Before:P1} → {r.After:P1}":
            $"单次换位 · 独立复测 {r.Before:P1} → {r.After:P1}");
    }

    internal static PositionTest TestPositions(CombatNative.Trial trial,Func<bool> stale,bool live)
    {
        static double Rate(CombatEstimate x,int n)=>x.Samples!=n || x.Uncertain!=0 || x.MissingPools!=0
            ? -1 : (double)x.Wins/n;
        int count=trial.Ours.Minions.Count, total=count*(count-1)/2, tested=0,left=-1,right=-1;
        var sample=trial with {Iterations=live?640:trial.Iterations};
        var best=trial; double score=-1;
        double Run(CombatNative.Trial t) {
            if(stale()) throw new OperationCanceledException();
            return Rate(CombatNative.RunLab(t).Odds,t.Iterations);
        }
        for(int i=0;i<count;i++) for(int j=i+1;j<count;j++) {
            var row=trial.Ours.Minions.ToArray(); (row[i],row[j])=(row[j],row[i]);
            var side=trial.Ours with {Minions=row};
            var rate=Run(sample with {Ours=side});
            if(rate<0)continue;
            tested++;
            if(rate>score) {left=i;right=j;best=trial with {Ours=side}; score=rate;}
        }
        if(left<0)return new(trial,-1,-1,tested,total,-1,-1,false);
        int seed=trial.Seed^0x315162;
        var before=Run(trial with {Seed=seed});
        var after=Run(best with {Seed=seed});
        bool recommend=before>=0 && after>=0 && after-before>=0.02-1e-10;
        return new(recommend?best:trial,left,right,tested,total,before,after,recommend);
    }
}
