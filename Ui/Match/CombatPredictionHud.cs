using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LuguanWang.Data;
using LuguanWang.Game;

namespace LuguanWang.Ui.Match
{
    internal sealed class CombatPredictionHud : IDisposable
    {
        private readonly CardStore _store;
        private MatchState _latest;
        private CombatOpening _opening;
        private CancellationTokenSource _pending;
        private bool _disposed;
        private string _view;
        private string _adviceKey;
        private int _waiting = -1;
        private int _finishedTurn;
        private long _summaryUntil;
        private int _summaryGame;
        private void ShowSummary(CombatCredit[] ours,int round)
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            row.Children.Add(Text($"第 {round} 回合  ·  战后    ",12,Skin.Muted));
            void Best(string title,Brush color,Func<CombatCredit,long> metric,Func<CombatCredit,string> format)
            {
                var best=ours.MaxBy(metric);
                if(best==null || metric(best)<=0)return;
                var card=_store.ByExternalId(CombatLog.PrintedId(best.Card));
                var column=new StackPanel {Margin=new Thickness(6,0,6,0)};
                column.Children.Add(Text(title+"  "+format(best),12,color));
                string label=card?.Name??(best.Slot>0?$"{best.Slot} 号随从":"召唤随从");
                int tied=ours.Count(x=>metric(x)==metric(best));
                column.Children.Add(Text(label+(tied>1?$" 等{tied}个":""),12,Skin.Text));
                row.Children.Add(column);
            }
            if(ours.Any(c=>c.BeforeSwing>0))Best("出手前消灭",Skin.Accent,c=>c.BeforeSwing,c=>c.BeforeSwing.ToString());
            else Best("消灭",Skin.Accent,c=>c.Kills,c=>c.Kills.ToString());
            Best("伤害",Skin.Loss,c=>c.Damage,c=>$"{c.Damage:N0}");
            if(ours.Any(c=>c.Gain>0))Best("加成",Skin.Gain,c=>c.Gain,c=>$"+{c.Attack}/+{c.Health}");
            if(ours.Any(c=>c.SummonDamage>0))Best("召唤物伤害",Skin.Gain,c=>c.SummonDamage,c=>$"{c.SummonDamage:N0}");
            if(ours.Any(c=>c.ShieldsBroken>0))Best("破盾",Skin.Gain,c=>c.ShieldsBroken,c=>$"{c.ShieldsBroken} 次");
            if(ours.Any(c=>c.ShieldsSpent>0))Best("圣盾抵挡",Skin.Gain,c=>c.ShieldsSpent,c=>$"{c.ShieldsSpent} 次");
            if(ours.All(c=>c.Targeted==0))Best("承接攻击",Skin.Gain,c=>c.Targeted,c=>$"{c.Targeted} 次");
            Window.SetBody(new Border {Child=row,Background=Skin.HudSurface,CornerRadius=new CornerRadius(8),Padding=new Thickness(10,5,10,5)});
        }
        private async void ResumeRecruit(CancellationToken token)
        {
            try {
                await Task.Delay(4500,token);
                if(!token.IsCancellationRequested && !_disposed) { _summaryUntil=0; Update(_latest); }
            } catch(OperationCanceledException) when(token.IsCancellationRequested) { }
        }
        public HudBlockWindow Window { get; }

        public CombatPredictionHud(CardStore store)
        {
            _store = store;
            Window = new HudBlockWindow(HudBlockWindow.Seat.Prediction, null, null, bare: true, positionKey: "prediction");
            CodexSettings.CombatPredictionChanged += SettingsChanged;
        }

        private void SettingsChanged() => Update(_latest);

        public void Update(MatchState state)
        {
            if (_disposed) return;
            if(state==null || !state.Live || state.GameHandle!=_summaryGame || state.Turn<_finishedTurn) {
                _finishedTurn=0; _summaryUntil=0; _summaryGame=state?.GameHandle??0;
            }
            _latest = state;
            if(state is {Live:true,Combat:false,Spectating:false} && CodexSettings.CombatPrediction) {
                if(_finishedTurn==state.Turn && Environment.TickCount64<_summaryUntil)return;
                if(_finishedTurn!=state.Turn && state.PreviousCredits is {Length:>0} credits) {
                    var mine=credits.Where(c=>c.Seat==state.LocalPlayerId).ToArray();
                    _finishedTurn=state.Turn;
                    if(mine.Length>0) {
                        Cancel(); _pending=new CancellationTokenSource();
                        _summaryUntil=Environment.TickCount64+4500;
                        ShowSummary(mine,state.Turn-1);
                        ResumeRecruit(_pending.Token);
                        return;
                    }
                }
            } else _summaryUntil=0;
            if (CodexSettings.PositionAdvice && state is {Live:true,Combat:false,LocalPlayerId:>0,AlternateShop:false})
            {
                Recommend(state);
                return;
            }
            if (!CodexSettings.CombatPrediction || state is not { Live: true, Combat: true })
            {
                Cancel();
                if (Window.HasBody) Window.SetBody(null);
                return;
            }
            if (state.PredictionOpening is not { } opening)
            {
                if (_waiting == state.Turn) return;
                Cancel(); _waiting = state.Turn;
                ShowStatus("识别中…");
                LuguanWang.Diag.Log.Write($"battle prediction: waiting round={state.Turn} seats={string.Join(",", state.CombatSeats.Values)}");
                return;
            }
            var perspective = opening.Perspective(state.LocalPlayerId);
            var ours = perspective ?? opening.Sides[0];
            var theirs = opening.Sides.First(s => s.Controller != ours.Controller);
            bool paired = opening.Duos || state.Duos;
            string title = paired ? $"第{opening.Exchange}段" : "";
            if (opening.Revision > 0) title += " 已修正";
            if (theirs.Ghost) title += " 幽灵";
            if (perspective == null) title += $" {ours.Seat} vs {theirs.Seat}";
            else if (state.LocalPlayerId <= 0 || ours.Copy) title += $" {ours.Seat}号位";
            title = title.Trim();
            string view = $"{state.GameHandle}|{ours.Controller}|{paired}|{state.WallKey()}|{title}";
            if (ReferenceEquals(opening, _opening) && _view == view) return;
            bool updating = opening.Revision > 0 && ReferenceEquals(_opening?.Audit, opening.Audit);
            Cancel();
            _opening = opening;
            _view = view;
            bool tierKnown = opening.Sides.All(s => s.Tier is >= 1 and <= 7 && s.Minions.All(m => m.Tier is >= 1 and <= 7));
            ours = WithSummonPools(ours, state, paired, opening.Anomaly, opening.Round);
            theirs = WithSummonPools(theirs, state, paired, opening.Anomaly, opening.Round);
            var gaps = Coverage(opening with { Sides = new[] { ours, theirs } });
            if (!tierKnown) gaps.Data.Add("等级");
            // Damage depends on the winner's unused bench as well as the losing seat.
            bool dealtKnown = CombatOpening.DamageKnown(ours, theirs, paired);
            bool takenKnown = CombatOpening.DamageKnown(theirs, ours, paired);
            if (paired && ((theirs.ReserveUsed && !dealtKnown) || (ours.ReserveUsed && !takenKnown)))
                gaps.Data.Add("候场队友伤害");
            if (state.Available.Count == 0 && (ours.RandomShop != null || theirs.RandomShop != null)) gaps.Data.Add("可用种族");
            if (!updating || !Window.HasBody) ShowStatus("计算中…");
            _pending = new CancellationTokenSource();
            CombatSide[] baseline = opening.Original is { } initial && !opening.Audit.HasInitial
                ? initial.Sides.Select(s => WithSummonPools(s, state, paired, initial.Anomaly, initial.Round)).ToArray() : null;
            _ = Compute(opening, ours, theirs, gaps, title, paired, tierKnown, dealtKnown, takenKnown, baseline, _pending.Token);
        }

        private async void Recommend(MatchState state)
        {
            int enemy=state.OpponentPlayerId;
            var own=state.RecruitBoard?.OrderBy(v=>v.Position).ToArray();
            var other=state.LastBoards.GetValueOrDefault(enemy)?.Where(v=>!v.Deity).OrderBy(v=>v.Position).ToArray();
            string key=$"{state.WallKey()}|{state.GameHandle}|{state.LocalPlayerId}|{state.GemAttack}|{state.GemHealth}|{state.SpellAttack}|{state.SpellHealth}|{state.Players.FirstOrDefault(p=>p.PlayerId==enemy)?.Tier}|"+state.BoardKey()+"|"+state.Turn+"|"+enemy+"|"+state.Tier+"|"+state.Duos+"|"+
                string.Join(';',(other??[]).Select(v=>$"{v.Position}:{v.CardId}:{v.Attack}:{v.Health}:{v.Golden}:{string.Join(',',v.Keywords)}"));
            if(key==_adviceKey) return;
            Cancel(); _adviceKey=key;
            static bool Valid(MinionInfo[] row)=>row is {Length:>0 and <=7} &&
                row.Select((v,i)=>v.Position==i+1 && v.Health>0 && !string.IsNullOrEmpty(v.CardId)).All(ok=>ok);
            if (!Valid(own) || own.Length<2) { Window.SetBody(null); return; }
            if (enemy<=0 || enemy==state.LocalPlayerId || !Valid(other))
            {
                ShowStatus(enemy<=0?"备战 · 等待匹配对手":"备战 · 缺少对手上次阵容，暂不能推荐"); return;
            }
            _pending=new CancellationTokenSource();
            var token=_pending.Token;
            Window.SetBody(null);
            try
            {
                await Task.Delay(550,token);
                CombatSide Build(MinionInfo[] row,int seat,bool local)
                {
                    var units=row.Select(v=>{
                        var id=CombatLog.PrintedId(v.CardId);
                        var card=_store.ByExternalId(id) ?? _store.ByExternalId(v.CardId);
                        if(card==null) throw new InvalidOperationException("缺少随从资料");
                        var printed=CombatLog.PrintedMinion(card);
                        var flags=CombatLog.HistoryKeywords.Where(k=>v.Keywords.Contains(k.Text))
                            .Aggregate(printed.Keywords & CombatKeyword.CantAttack,(acc,k)=>acc|k.Flag);
                        return printed with { Card=v.CardId, Attack=v.Attack, Health=v.Health,
                            Golden=v.Golden || id!=v.CardId, Keywords=flags };
                    }).ToArray();
                    int tier=local?state.Tier:state.Players.FirstOrDefault(p=>p.PlayerId==seat)?.Tier??1;
                    return WithSummonPools(new CombatSide(seat,seat,!local,30,Math.Clamp(tier,1,7),units,[],0,[],true,
                        new(local?state.GemAttack:null,local?state.GemHealth:null,local?state.SpellAttack:null,
                            local?state.SpellHealth:null,0,null),[]),state,state.Duos,0,state.Turn);
                }
                var trial=new CombatNative.Trial(Build(own,state.LocalPlayerId,true),Build(other,enemy,false),null,10000,
                    unchecked(state.Turn*7919+enemy));
                var test=await Task.Run(()=>BattleReview.TestPositions(trial,()=>token.IsCancellationRequested,true),token);
                if(token.IsCancellationRequested || _disposed) return;
                var panel=new StackPanel();
                var line=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                line.Children.Add(Text("备战   "+test.Verdict+"    ",14,test.Recommend?Skin.Accent:Skin.Text));
                if(test.Verified)
                    line.Children.Add(Text($"当前 {100*test.Before:0.0}%  →  推荐 {100*test.After:0.0}%",12,
                        test.Recommend?Skin.Gain:Skin.Muted));
                if(test.Recommend) {
                    for(int i=0;i<own.Length;i++) {
                        bool change=i==test.Left || i==test.Right;
                        line.Children.Add(new Border {Width=21,Height=21,Margin=new Thickness(1,0,1,0),
                            Background=change?Skin.Accent:Skin.SurfaceRaised,CornerRadius=new CornerRadius(4),
                            Child=Text((i+1).ToString(),12,change?Skin.Surface:Skin.Muted)});
                    }
                    line.Children.Add(Text($"   +{100*(test.After-test.Before):0.0} 个百分点",13,Skin.Gain));
                }
                panel.Children.Add(line);
                panel.Children.Add(Text(state.Duos?"按对手上次阵容估算 · 仅首队":"按对手上次阵容估算",11,Skin.Muted));
                Window.SetBody(new Border {CornerRadius=new CornerRadius(8),Background=Skin.HudSurface,
                    Padding=new Thickness(12,5,12,5),Child=panel});
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested) { }
            catch(Exception ex) {
                if(token.IsCancellationRequested || _disposed) return;
                Diag.Log.Write("position advice: "+ex.Message);
                ShowStatus("站位 · 阵容资料不足");
            }
        }

        private CombatPools _pools;
        private CombatSide WithSummonPools(CombatSide side, MatchState state, bool paired, int anomaly, int round) =>
            (_pools ??= new CombatPools(_store)).Build(side,state,paired,anomaly,round);

        private async Task Compute(CombatOpening opening, CombatSide ours, CombatSide theirs, PredictionGaps gaps, string title, bool paired, bool tierKnown, bool dealtKnown, bool takenKnown, CombatSide[] blindSides, CancellationToken token)
        {
            try
            {
                int seed = unchecked((int)opening.At.Ticks ^ (opening.Round << 16));
                var result = await Task.Run(() =>
                {
                    // A whole batch may arrive before the first render. Simulate the
                    // original input independently, including its own candidate pools.
                    if (blindSides != null && opening.Original is { } initial && !opening.Audit.HasInitial)
                    {
                        CombatSide Blind(CombatSide side) => blindSides.Single(x => x.Controller == side.Controller);
                        var baseline = CombatSimulation.Estimate(Blind(ours), Blind(theirs), opening.Cap, 10000, seed, token);
                        opening.Audit.Predict(initial, ours.Controller, baseline, seed, ours.Counters.AvailableTribes, tierKnown);
                    }
                    return CombatSimulation.Estimate(ours, theirs, opening.Cap, 10000, seed, token);
                }, token);
                if (_disposed || token.IsCancellationRequested || !ReferenceEquals(_opening, opening)) return;
                if (result.Samples - result.IncompleteSamples < 500)
                {
                    ShowStatus(result.IncompleteSamples > 0 ? "缺少候选池 · 有效样本不足" : "有效样本不足");
                    return;
                }
                LuguanWang.Diag.Log.Write($"battle prediction: round={opening.Round} paired={paired} seats={ours.Seat}/{theirs.Seat} units={ours.Minions.Count}/{theirs.Minions.Count} samples={result.Samples}");
                void Render(CombatEstimate odds)
                {
                    bool approximate=Show(odds, opening.Round, gaps, title, tierKnown,
                        opening.Cap, takenKnown, dealtKnown, ours.Health, theirs.Health, theirs.Ghost);
                    opening.Audit.Displayed(opening,ours.Controller,odds,approximate);
                }
                opening.Audit.Predict(opening, ours.Controller, result, seed, ours.Counters.AvailableTribes, tierKnown);
                Render(result);
                if (result.ShouldRefine && !gaps.Any)
                {
                    // Same seed: the longer simulation includes the original trials.
                    // Never add both totals or overwrite a newer exchange.
                    try
                    {
                        var refined = await Task.Run(() => CombatSimulation.Estimate(ours, theirs,
                            opening.Cap, 40000, seed, token), token);
                        if (_disposed || token.IsCancellationRequested || !ReferenceEquals(_opening, opening)) return;
                        if (refined.Samples - refined.IncompleteSamples < 500) return;
                        Render(refined);
                        Diag.Log.Write($"battle refinement: round={opening.Round} exchange={opening.Exchange} samples={refined.Samples} ms={refined.Milliseconds}");
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                    catch (Exception ex) { Diag.Log.Write("battle refinement: " + ex.Message); }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e)
            {
                LuguanWang.Diag.Log.Write("battle prediction: " + e.Message);
                if (!_disposed && !token.IsCancellationRequested && ReferenceEquals(_opening, opening))
                    ShowStatus(e is NotSupportedException ? "引擎不可用" : "预测失败");
            }
        }

        // These labels follow the Rust Pool discriminants.
        private static readonly Regex KeywordMarkup = new(@"[<][^>]*[>]", RegexOptions.Compiled);
        private static readonly Regex SimpleRules = new(@"^(?:(?:嘲讽|圣盾|风怒|超级风怒|复生|烈毒|剧毒|潜行|坚韧|坚毅|不能攻击)[\s，、。,.]*|磁力)*$", RegexOptions.Compiled);
        private static readonly HashSet<string> OpeningPowers = new(StringComparer.Ordinal)
        {
            "BG22_HERO_001p_t1", "BG22_HERO_001p_t2", "BG22_HERO_001p_t3", "BG22_HERO_001p_t4",
            "TB_BaconShop_HP_086", "TB_BaconShop_HP_061", "BG20_HERO_282p",
            "TB_BaconShop_HP_069", "TB_BaconShop_HP_103", "BG25_HERO_103p",
            "TB_BaconShop_HP_037a", "BGDUO_HERO_101p", "BG22_HERO_000p", "BG22_HERO_000p_Alt", "BG23_HERO_201p"
        };

        private static readonly HashSet<string> KnownExtras = new(StringComparer.Ordinal)
        {
            "BG36_MagicItem_363", "BG36_MagicItem_801", "BG36_MagicItem_830", "BG32_MagicItem_360", "BG30_MagicItem_995", "BG35_MagicItem_754",
            "BG32_MagicItem_306", "BG30_MagicItem_411", "BG30_MagicItem_902",
            "BG30_MagicItem_403", "BG36_MagicItem_213", "BG35_MagicItem_711",
            "BG30_MagicItem_310", "BGDUO_MagicItem_003", "BG30_MagicItem_962",
            "BG24_Reward_111", "BG24_Reward_109", "TB_Bacon_Secrets_01",
            "TB_Bacon_Secrets_01b", "TB_Bacon_Secrets_02", "TB_Bacon_Secrets_04",
            "TB_Bacon_Secrets_07", "TB_Bacon_Secrets_07b", "TB_Bacon_Secrets_15",
            "TB_Bacon_Secrets_08", "TB_Bacon_Secrets_10", "TB_Bacon_Secrets_10b",
            "TB_Bacon_Secrets_11", "TB_Bacon_Secrets_12", "BG35_MagicItem_701",
            "TB_Bacon_Secrets_14", "BG35_MagicItem_732", "TB_Bacon_Secrets_05", "BG30_MagicItem_952",
            "TB_Bacon_Secrets_15b", "BG30_MagicItem_706", "TB_Bacon_Secrets_13",
        };

        private sealed class PredictionGaps
        {
            public SortedSet<string> Data { get; } = new(StringComparer.Ordinal);
            public SortedSet<string> Rules { get; } = new(StringComparer.Ordinal);
            public bool Any => Data.Count + Rules.Count > 0;
        }

        private PredictionGaps Coverage(CombatOpening opening)
        {
            var gaps = new PredictionGaps();
            if (opening.Anomaly > 0) gaps.Rules.Add("异常规则");
            foreach (var side in opening.Sides)
            {
                var power = side.HeroPower > 0 ? _store.All.FirstOrDefault(c => c.Id == side.HeroPower) : null;
                bool chosen = side.Effects.Any(id => id is "BG22_HERO_001p_t1" or "BG22_HERO_001p_t2" or "BG22_HERO_001p_t3" or "BG22_HERO_001p_t4");
                bool Known(string id) => id is "TB_BaconShop_HP_101" or "TB_BaconShop_HP_042" || (id == "BG22_HERO_001p" && chosen) || OpeningPowers.Contains(id);
                if (power == null && !side.Effects.Any(OpeningPowers.Contains)) gaps.Data.Add("英雄技能");
                if (power != null && OpeningPowers.Contains(power.ExternalId) && !side.Effects.Contains(power.ExternalId) && !side.Continuing)
                    gaps.Data.Add("开战技能实体");
                if ((power != null && !Known(power.ExternalId)) || side.Effects.Any(id => !Known(id) && !KnownExtras.Contains(id) && id is not ("BG28_573" or "BG34_889" or "BG31_889")))
                    gaps.Rules.Add("英雄技能／附加效果");
                if (side.Effects.Count(OpeningPowers.Contains) > 1) gaps.Rules.Add("多技能顺序");
                if (side.Effects.Contains("BG31_889")) gaps.Rules.Add("分享关爱站位");
                if (side.Effects.Count(id => id is "BG28_573" or "BG34_889" or "BG31_889") > 1) gaps.Rules.Add("开战法术顺序");
                if (!side.Continuing && side.Effects.Contains("TB_BaconShop_HP_037a") && side.Counters.WaxBonus is not > 0)
                    gaps.Data.Add("蜡油战队成长值");
                if (side.Effects.Contains("BG35_MagicItem_732")) gaps.Rules.Add(side.Continuing ? "酵罐跨场次记录" : "酵罐重召顺序");
                if (side.Effects.Contains("TB_Bacon_Secrets_14")) gaps.Rules.Add("清算触发顺序");
                if (side.Effects.Contains("TB_Bacon_Secrets_05"))
                {
                    gaps.Rules.Add("轮回召唤池");
                    if (side.Minions.Any(m => m.ManaCost == null)) gaps.Data.Add("轮回法力费用");
                }
                if ((side.Effects.Contains("BG30_MagicItem_952") || side.Minions.Any(m => m.Modifiers?.Any(x => x.Card == "BG30_MagicItem_952e") == true)) &&
                    side.Counters.ElementalsPlayed is null or < 0) gaps.Data.Add("元素使用次数");
                if (side.Effects.Contains("BG35_MagicItem_701"))
                {
                    if (side.Counters.FangAttack == null || side.Counters.FangHealth == null) gaps.Data.Add("獠牙脚链成长值");
                    else gaps.Rules.Add("獠牙脚链局内成长");
                }
                if (side.Effects.Contains("TB_Bacon_Secrets_12") && side.Health <= 0) gaps.Data.Add("寒冰屏障血量");
                if (side.Effects.Contains("TB_Bacon_Secrets_11") && side.Continuing) gaps.Data.Add("拯救之手死亡计数");
                if (side.Effects.Any(id => id is "TB_Bacon_Secrets_08" or "TB_Bacon_Secrets_10" or "TB_Bacon_Secrets_10b" or "TB_Bacon_Secrets_11") &&
                    side.Minions.Any(m => m.Deathrattle || m.Keywords.HasFlag(CombatKeyword.Reborn))) gaps.Rules.Add("死亡奥秘顺序");
                if (side.Effects.Contains("BG30_MagicItem_995")) gaps.Rules.Add("时钟取整");
                if (side.Effects.Count(id => KnownExtras.Contains(id) && id.StartsWith("TB_Bacon_Secrets_", StringComparison.Ordinal)) > 1)
                    gaps.Rules.Add("奥秘顺序");
                bool orb = !side.Continuing && side.Effects.Contains("BGDUO_MagicItem_003");
                bool gloop = !side.Continuing && side.Effects.Contains("BGDUO_HERO_101p");
                IEnumerable<CombatMinion> candidates = side.Minions;
                if (side.SleepingGod != null) candidates = candidates.Append(side.SleepingGod);
                if (!side.Continuing && side.Effects.Contains("BG23_HERO_201p") && side.Counters.Tentacle == null)
                    gaps.Data.Add("触须召唤状态");
                if (side.Counters.ShotReady && side.LoadedShot == null) gaps.Data.Add("子弹上膛的随从");
                if (side.LoadedShot != null) candidates = candidates.Append(side.LoadedShot);
                if (orb && side.Partner == null) gaps.Data.Add("队友阵容");
                if (orb && side.Partner is { Count: > 0 })
                {
                    int highestHealth = side.Partner.Max(m => m.Health);
                    candidates = candidates.Concat(side.Partner.Where(m => m.Health == highestHealth));
                }
                if (gloop)
                {
                    if (side.Minions.Count(m => !m.Silenced && m.Modifiers?.Any(x => x.Card == "BGDUO_HERO_101pe2") == true) != 1)
                        gaps.Data.Add("神奇黏液目标");
                    else if (side.Partner == null) gaps.Data.Add("队友阵容");
                    else if (side.Partner.Any(m => m.Tier is < 1 or > 7)) gaps.Data.Add("队友随从等级");
                    else if (side.Partner.Count > 0)
                    {
                        int highest = side.Partner.Max(m => m.Tier);
                        candidates = candidates.Concat(side.Partner.Where(m => m.Tier == highest));
                    }
                }
                var units = CombatLog.IncludeStored(candidates).Where(m => !m.Silenced).ToArray();
                bool maySell = units.Concat(side.BattlecryHistory ?? Array.Empty<CombatMinion>()).Any(m => !m.Silenced &&
                    (CombatNative.RuleStatus(m.Card) == 25 || (m.Card is "BG33_890t" or "BG33_890t_G" && m.Script1 is 100899 or 136070)));
                static string BaseId(string id) => CombatLog.PrintedId(id);
                if (!side.Continuing && side.Effects.Contains("BG25_HERO_103p") &&
                    side.Minions.Count(m => !m.Silenced && m.Modifiers?.Any(x => x.Card == "BG25_HERO_103pe") == true) != 1)
                    gaps.Data.Add("飞速复活目标");
                bool rage = !side.Continuing && side.Effects.Contains("TB_BaconShop_HP_103");
                if (rage) gaps.Rules.Add("随机召唤池");
                bool needsHand = rage || (!side.Continuing && side.Effects.Any(id => id is "BG35_MagicItem_754" or "BG30_MagicItem_411")) || units.Any(m => CombatNative.RuleStatus(m.Card) is 3 or 10 or 11 or 21 or 22 or 24 or 27 or 29 or 33 or 37 or 41 or 43 or 45 or 49 or 50 or 51 or 54 or 55 or 56 or 62 or 64 or 73 or 75 ||
                    (CombatNative.RuleStatus(m.Card) == 46 && BaseId(m.Card) != "BGS_012") ||
                    m.Modifiers?.Any(x => x.Card is "BG36_MidGameEffect_000t3e2" or "BG36_MidGameEffect_000t5e2" or "BG36_MidGameEffect_000t80e") == true ||
                    (maySell && CombatNative.RuleStatus(m.Card) is 26 or 44 or 53 or 69 or 70) ||
                    (maySell && BaseId(m.Card) is "BG34_Giant_072" or "BG34_Giant_676" or "BG22_202" or "BG24_715" or
                        "BG34_Giant_333" or "BG36_098" or "BG37_013" or "BG37_Giant_170" or "BGS_115"));
                if (needsHand && side.HandIncomplete) gaps.Data.Add("手牌");
                var relevant = candidates.Concat(side.Hand.Where(m => needsHand || m.Card is "BG32_330" or "BG32_330_G" or "BG34_Giant_801" or "BG34_Giant_801_G"));
                foreach (var m in CombatLog.IncludeStored(relevant))
                {
                    if (m.Silenced) continue;
                    if ((m.Card is "BGDUO_125" or "BGDUO_125_G") && !side.Continuing && side.Partner == null && m.StoredMinion == null)
                        gaps.Data.Add("队友阵容");
                    uint status = CombatNative.RuleStatus(m.Card);
                    if (m.Modifiers?.Any(x => x.Card == "BG36_MidGameEffect_000t61e") == true) gaps.Rules.Add("魔像等级及类型");
                    if (m.Keywords.HasFlag(CombatKeyword.Reborn) && (m.BaseAttack == null || m.BaseKeywords == null))
                        gaps.Data.Add("复生基础属性");
                    if (status == 5 && (side.Counters.GemAttack == null || side.Counters.GemHealth == null)) gaps.Data.Add("宝石加成");
                    if (status == 6 && (side.Counters.SpellAttack == null || side.Counters.SpellHealth == null)) gaps.Data.Add("法术加成");
                    if (m.Modifiers?.Any(x => x.Card == "BG32_172e" && x.Value == 4 && x.HealthValue == 4) == true &&
                        m.Modifiers.Count(x => x.Card == "BG32_172e") == 1)
                        gaps.Rules.Add("装配机4/4附魔按两次估算");
                    else if (m.Modifiers?.Any(x => x.Card == "BG32_172e" && x.HealthValue > 0 && (x.Value > 2 || x.HealthValue > 2)) == true)
                        gaps.Data.Add("装配机附魔层数");
                    if (side.Counters.ScribesLost == null && BaseId(m.Card) == "BGDUO31_208") gaps.Data.Add("队伍铭文师死亡数");
                    if (side.Counters.KnightsLost == null && BaseId(m.Card) is "BG25_008" or "BG25_009") gaps.Data.Add("永恒骑士死亡数");
                    if (side.Counters.Automatons == null && (status == 7 || m.Modifiers?.Any(x => x.Card is "BG32_172e" or "BG32_172_Ge") == true)) gaps.Data.Add("自动机历史");
                    if ((BaseId(m.Card)=="BG35_602" && m.Script2 is not > 0) ||
                        (BaseId(m.Card)=="BG34_PreMadeChamp_004" && (m.Script1 is not > 0 || m.Script2 is not > 0)) ||
                        (status == 8 && BaseId(m.Card) != "BG35_602" && (m.Script1 == null || m.Script2 == null)) || (status == 9 && m.Script1 == null) ||
                        (BaseId(m.Card) is "BG37_864" or "BG37_330" or "BG32_822" && (m.Script1 is not > 0 || m.Script2 is not > 0)))
                        gaps.Data.Add((_store.ByExternalId(BaseId(m.Card))?.Name ?? "随从") + "成长值");
                    if (status == 74)
                    {
                        if (!m.Battlecry) continue;
                        if (side.Counters.GemAttack == null || side.Counters.GemHealth == null) gaps.Data.Add("宝石加成");
                        if (m.Script1 is not > 0) gaps.Data.Add("旧版冒险者宝石数");
                        gaps.Rules.Add("旧版冒险者战吼");
                        continue;
                    }
                    if (status == 75)
                    {
                        if (side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (side.Counters.AvailableTribes == CombatTribe.None) gaps.Data.Add("可用种族");
                        gaps.Rules.Add("缺少种族的发现选择");
                        continue;
                    }
                    if (status == 42)
                    {
                        if (side.Tavern == null) gaps.Data.Add("酒馆随从");
                        if (BaseId(m.Card) != "BG31_871" && (m.Script1 is not > 0 || m.Script2 is not > 0))
                            gaps.Data.Add("酒馆强化值");
                        continue;
                    }
                    if (status == 56)
                    {
                        if (side.HandSlots == null) gaps.Data.Add("手牌容量");
                        gaps.Rules.Add("发现法术仅计入手");
                        continue;
                    }
                    if (status == 57)
                    {
                        gaps.Rules.Add("回响咆哮目标");
                        continue;
                    }
                    if (status == 59)
                    {
                        string id = BaseId(m.Card);
                        bool cries = id is "BG37_Giant_300" or "BG34_Giant_041";
                        bool rattles = id != "BG37_Giant_300";
                        if (units.Any(v => (cries && v.Battlecry || rattles && v.Deathrattle) && CombatNative.RuleStatus(v.Card) == 0))
                            gaps.Rules.Add("未识别的战吼或亡语");
                        if (side.Continuing && id is "TB_BaconShop_HP_105t" or "TB_BaconShop_HP_105t_SKIN_A" or "BG21_HERO_030_Buddy")
                            gaps.Data.Add("此前复制的亡语");
                        continue;
                    }
                    if (status == 60)
                    {
                        if (m.Script2 is not > 0) gaps.Data.Add("拦截机攻防");
                        if (side.Continuing) gaps.Data.Add("复仇进度");
                        continue;
                    }
                    if (maySell && m.Modifiers?.Any(x => x.Value <= 0 && x.Card is "TB_BaconShop_HP_042e" or "TB_BaconShop_HERO_36_Buddy_e") == true)
                        gaps.Data.Add("帽子层数");
                    if (status == 25)
                    {
                        if (side.Minions.Count > 2) gaps.Rules.Add("随机出售目标");
                        continue;
                    }
                    if (status is 68 or 69 or 70)
                    {
                        if (!maySell) continue;
                        string id = BaseId(m.Card);
                        if (status != 68 && side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (id == "TB_BaconShop_HERO_38_Buddy" && (m.Script1 is not (1 or 2) || m.Script2 is not > 0))
                            gaps.Data.Add("香蕉数量与施法进度");
                        if (status == 68) gaps.Rules.Add(id == "TB_BaconShop_HERO_38_Buddy" ? "香蕉逐次增益" : "帽子传递目标");
                        if (status == 69) gaps.Rules.Add("发现选择");
                        if (id == "TB_BaconShop_HERO_91_Buddy" && side.Minions.Any(v => v.BaseAttack == null || v.BaseHealth == null || v.BaseKeywords == null))
                            gaps.Data.Add("原始复制基础属性");
                        if (id == "BG31_HERO_811_Buddy" && units.Any(v => BaseId(v.Card) == "TB_BaconShop_HERO_90_Buddy"))
                            gaps.Rules.Add("异虫发现加成顺序");
                        if (id == "BG36_308") gaps.Data.Add("共享卡池余量");
                        if (id == "BG36_100") gaps.Rules.Add("出售法术仅计入手");
                        continue;
                    }
                    if (status == 66) continue; // Incoming magnets are checked at their source.
                    if (status == 67)
                    {
                        bool shop = BaseId(m.Card) == "BG31_HERO_005_Buddy";
                        if (shop && side.Tavern == null) gaps.Data.Add("酒馆随从");
                        var targets = shop ? side.Tavern : side.Minions;
                        if (m.Golden && targets?.Any(v => !v.Golden && (v.BaseAttack == null || v.BaseHealth == null ||
                            v.GoldenAttack == null || v.GoldenHealth == null)) == true) gaps.Data.Add("变形目标基础属性");
                        if (m.Golden && side.Counters.Automatons == null && targets?.Any(v => BaseId(v.Card) == "BG_TTN_401") == true)
                            gaps.Data.Add("自动机历史");
                        continue;
                    }
                    if (status == 62)
                    {
                        if (side.HandSlots == null || side.HandIncomplete) gaps.Data.Add("宝箱手牌顺序");
                        if (side.HandSlots?.Contains(-2) == true) gaps.Data.Add("宝箱倒计时");
                        gaps.Data.Add("共享卡池余量");
                        continue;
                    }
                    if (status == 63)
                    {
                        if (m == side.SleepingGod && m.Script1 is not (>= 1 and <= 4)) gaps.Data.Add("神明唤醒进度");
                        if (BaseId(m.Card) == "BGFYM_011" && side.Continuing) gaps.Data.Add("此前死亡的畸变怪");
                        continue;
                    }
                    if (status == 64)
                    {
                        if (m.Script1 == null) gaps.Data.Add("遗物学会侍从剩余次数");
                        if (m.Script1 != 0 && side.HandSlots == null) gaps.Data.Add("手牌容量");
                        continue;
                    }
                    if (status == 65)
                    {
                        if (BaseId(m.Card) == "BG32_892" && (m.Script1 is not > 0 || m.Script2 is not > 0))
                            gaps.Data.Add("审判官恶魔加成");
                        continue;
                    }
                    if (status == 61)
                    {
                        if (BaseId(m.Card) is "BG37_173" or "BG36_640" &&
                            (side.Counters.SpellAttack == null || side.Counters.SpellHealth == null)) gaps.Data.Add("法术加成");
                        continue;
                    }
                    if (status == 58)
                    {
                        if (side.Minions.Any(v => !v.Golden && (v.GoldenAttack == null || v.GoldenHealth == null ||
                            v.BaseAttack == null || v.BaseHealth == null))) gaps.Data.Add("变金基础属性");
                        if (BaseId(m.Card) != "TB_BaconShop_HERO_41_Buddy") gaps.Rules.Add("变金目标");
                        continue;
                    }
                    if (status is 43 or 44 or (>= 50 and <= 55))
                    {
                        if (status is 44 or 53 && !maySell) continue;
                        if (status != 52 && side.HandSlots == null) gaps.Data.Add("手牌容量");
                        string id = BaseId(m.Card);
                        if (id is "BG37_008" or "BG37_180" && m.Script1 == null) gaps.Data.Add("使命进度");
                        if (id is "BG31_835" or "BG34_Giant_302" && side.Continuing) gaps.Data.Add("复仇进度");
                        if (id == "BG31_835" && side.Continuing) gaps.Data.Add("已获取的亡灵");
                        if (id == "BG34_Giant_201" && m.Script1 is not (>= 1 and <= 3)) gaps.Data.Add("野猪死亡进度");
                        if (id is "BG24_715" or "BG34_Giant_676" && m.Script1 is not > 0) gaps.Data.Add("出售进度");
                        if (status is 53 or 55) gaps.Rules.Add("发现选择");
                        if (BaseId(m.Card) == "BG37_324" && m.Script1 == null) gaps.Data.Add("伤害使命进度");
                        if (BaseId(m.Card) == "BG34_Giant_333" && m.Script1 is not > 0) gaps.Data.Add("七星奖励数量");
                        if (BaseId(m.Card) == "TB_BaconShop_HERO_40_Buddy")
                        {
                            if (side.BuddyId == 0) gaps.Data.Add("当前技能对应的伙伴");
                        }
                        else gaps.Data.Add("共享卡池余量");
                        continue;
                    }
                    if (status == 45)
                    {
                        if (side.Counters.OozeStep is not > 0 && !side.Hand.Concat(side.Minions).Any(v =>
                            BaseId(v.Card) == "BG36_305" && v.Script2 is > 0 && v.Script1 == 2L * v.Script2))
                            gaps.Data.Add("软泥怪成长值");
                        continue;
                    }
                    if (status == 46)
                    {
                        bool kill = BaseId(m.Card) is "BG34_Giant_593" or "TB_BaconShop_HERO_45_Buddy";
                        var targets = kill ? opening.Sides.Where(s => s.Controller != side.Controller).SelectMany(s => s.Minions) : side.Minions;
                        if (targets.Any(v => v.BaseAttack == null || v.BaseHealth == null || v.BaseKeywords == null))
                            gaps.Data.Add("复制目标原始属性");
                        if (side.Continuing && BaseId(m.Card) != "BG28_303") gaps.Data.Add(kill ? "此前击杀次数" : "此前阵亡机械");
                        continue;
                    }
                    if (status == 48)
                    {
                        if (m.Deathrattle && m.StoredMinion == null) gaps.Data.Add("盗墓贼保存的随从");
                        continue;
                    }
                    if (status == 49)
                    {
                        if (side.Continuing) gaps.Data.Add("复仇进度");
                        if (side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (m.Script1 is not > 0) gaps.Data.Add("复仇门槛");
                        continue;
                    }
                    if (status == 47)
                    {
                        if (m.Script2 is not > 0) gaps.Data.Add("布尔斯发现加成");
                        continue;
                    }
                    if (status is >= 37 and <= 41)
                    {
                        if (status == 39 && !maySell) continue;
                        string label = _store.ByExternalId(BaseId(m.Card))?.Name ?? "随从";
                        if (status == 41)
                        {
                            if (m.Script1 is not > 0 || m.Script2 is not > 0) gaps.Data.Add(label + "成长值");
                            continue;
                        }
                        if (m.Script1 == null) gaps.Data.Add(label + (status is 39 or 40 ? "进度" : "剩余次数"));
                        if (status == 37 && side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (status is 39 or 40 && m.Script1 != 0 && (m.RewardAttack is not > 0 || m.RewardHealth is not > 0))
                            gaps.Data.Add(label + "奖励值");
                        if (status == 39 && m.Script2 is not > 0) gaps.Data.Add("出售目标次数");
                        if (status == 39 && (side.Counters.SpellAttack == null || side.Counters.SpellHealth == null)) gaps.Data.Add("法术加成");
                        if (status == 40 && (side.Counters.GemAttack == null || side.Counters.GemHealth == null)) gaps.Data.Add("宝石加成");
                        continue;
                    }
                    if (status == 33)
                    {
                        bool ship = BaseId(m.Card) == "BG34_Giant_598";
                        if (side.RandomShop?.Any(c => ship ? c.RewardPool == "protoss" : c.RewardPool is "minor_spell" or "minor_minion") != true)
                            gaps.Data.Add(ship ? "星灵奖励池" : "小型时空扭曲奖励池");
                        if (side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (m.Script1 is not (>= 1 and <= 255)) gaps.Data.Add("复仇门槛");
                        if (side.Continuing) gaps.Data.Add("复仇进度");
                        continue;
                    }
                    if (status is 34 or 35 or 36)
                    {
                        if (status == 34 && m.Script2 is not > 0) gaps.Data.Add("生命加成");
                        if (status == 35 && m.Script1 == null) gaps.Data.Add("磁力使命进度");
                        if (status == 36 && (m.Script1 is not > 0 || m.Script2 is not > 0 || m.GrowthStep is not > 0))
                            gaps.Data.Add("进击成长值");
                        continue;
                    }
                    if (status is 29 or 30 or 31 or 32)
                    {
                        if (status == 29 && m.Script1 == null) gaps.Data.Add("使命进度");
                        if (status == 31 && maySell && (BaseId(m.Card) == "BG31_816" ? m.Script1 : m.Script2) is not > 0)
                            gaps.Data.Add("投球手成长值");
                        if (status == 32 && (BaseId(m.Card) == "BG35_814" ? m.Script2 : m.Script1) == null)
                            gaps.Data.Add("使命完成状态");
                        continue;
                    }
                    if (status is 1 or 3 or 5 or 6 or 7 or 8 or 9 or (>= 12 and <= 17)) continue;
                    var card = _store.ByExternalId(m.Card) ?? _store.ByExternalId(BaseId(m.Card));
                    string rules = KeywordMarkup.Replace((m.Golden ? card?.GoldenText ?? card?.Text : card?.Text) ?? "", "").Trim();
                    string name = card?.Name ?? "未知随从";
                    if (status == 28) continue; // Its one-shot magnetic effect is already reflected in a logged host.
                    if (status == 79) continue; // Partner sales are evaluated on the other seat.
                    if (status == 78)
                    {
                        if (BaseId(m.Card) != "BG20_HERO_242_Buddy" && side.Tavern == null) gaps.Data.Add("酒馆随从");
                        gaps.Rules.Add("酒馆替换候选权重");
                        continue;
                    }
                    if (status == 77)
                    {
                        if (maySell || units.Any(v => BaseId(v.Card) == "BG33_890t" && v.Script1 is 100911 or 104494 or 136070))
                            gaps.Rules.Add("恶魔饲料刷新顺序");
                        continue;
                    }
                    if (status == 76)
                    {
                        if (maySell || units.Any(v => BaseId(v.Card) == "BG33_890t" && v.Script1 is 100911 or 136070))
                            gaps.Rules.Add("刷新候选与悬赏令占位");
                        continue;
                    }
                    if (status == 27)
                    {
                        if (side.HandSlots == null) gaps.Data.Add("手牌容量");
                        gaps.Data.Add(m.Crew is { Length: > 0 } ? $"奈利的船仅计已公开的{m.Crew.Length}名船员" : "奈利的船员未公开");
                    }
                    else if (BaseId(m.Card) == "BG32_HERO_002_Buddy")
                    {
                        gaps.Data.Add("拉链奖励牌种");
                    }
                    else if (status == 24 && m.Card is "BG33_890t" or "BG33_890t_G")
                    {
                        if (m.Script1 is not > 0) gaps.Data.Add("学徒保存的法术");
                        if (m.Script1 is 100911 or 104502 or 119470 or 132903 or 110407 or 105903 or 105276 or 104448 or 130311 or 130312 or 136070 && side.Tavern == null) gaps.Data.Add("酒馆随从");
                        if (m.Script1 is 110642 or 136070 && (side.Counters.GemAttack == null || side.Counters.GemHealth == null)) gaps.Data.Add("宝石加成");
                        if (m.Script1 is 100596 or 103791 or 104445 or 104472 or 105271 or 105276 or 105667 or 105752 or 105903
                            or 109230 or 109232 or 117573 or 117575 or 117584 or 117585 or 117586 or 120900 or 120940
                            or 122182 or 122183 or 122184 or 122899 or 127506 or 130311 or 130312 or 130527 or 130713
                            or 131152 or 131218 or 133369 or 133711 or (>= 135222 and <= 135225) or 136070 or 136104 &&
                            (side.Counters.SpellAttack == null || side.Counters.SpellHealth == null)) gaps.Data.Add("法术加成");
                        if (m.Script1 is 110406 or 136070 && side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (m.Script1 is 103785 or 136070 && side.Counters.Armor == null) gaps.Data.Add("当前护甲");
                        if (m.Script1 == 136070) gaps.Rules.Add("随机法术池");
                        else if (m.Script1 == 130311) gaps.Rules.Add("奥术吸收同血目标");
                    }
                    else if (status == 26)
                    {
                        if (!maySell) continue;
                        if (BaseId(m.Card) == "BGDUO_HERO_100_Buddy" && side.PartnerBuddyId == 0) gaps.Data.Add("队友技能对应的伙伴");
                        if (BaseId(m.Card) == "BG37_Giant_895")
                        {
                            if (m.Script1 is not (>= 1 and <= 7)) gaps.Data.Add("侦查员发现等级");
                            gaps.Rules.Add("黑暗之赐候选及权重");
                        }
                        if (BaseId(m.Card) == "BGDUO_115" && m.Script1 == null) gaps.Data.Add("跳跳娃娃是否已出售");
                        if (BaseId(m.Card) == "BG24_HERO_100_Buddy") gaps.Data.Add("出售任务目标与进度");
                        if (BaseId(m.Card) == "TB_BaconShop_HERO_94_Buddy") gaps.Data.Add("暗月奖品选择");
                        if (m.Script1 is not > 0 && BaseId(m.Card) is "BG34_Giant_676" or "BG24_715" or "BGDUO31_201") gaps.Data.Add("出售进度");
                        gaps.Rules.Add("出售联动");
                    }
                    else if (status == 71 && BaseId(m.Card) == "BG22_HERO_001_Buddy")
                    {
                        var memories = m.Modifiers?.Where(x => x.Card.StartsWith("BG22_HERO_001_Buddy_e", StringComparison.Ordinal)).ToArray();
                        if (memories is not { Length: > 0 } || memories.Any(x => x.Card == "BG22_HERO_001_Buddy_e" &&
                            x.Value is not (>= 79721 and <= 79724 or >= 80867 and <= 80870 or >= 82344 and <= 82347)))
                            gaps.Data.Add("迅猛龙元素记忆");
                    }
                    else if (status == 71)
                    {
                        var upgrades = m.Modifiers?.Where(x => x.Card.StartsWith("BG31_HERO_801pt", StringComparison.Ordinal)).ToArray();
                        if (upgrades is not { Length: > 0 }) gaps.Data.Add("巡航舰升级记录");
                        else if (upgrades.Any(x => x.Value <= 0 && x.Card is "BG31_HERO_801ptce" or "BG31_HERO_801ptde" or "BG31_HERO_801ptee"))
                            gaps.Data.Add("巡航舰升级数值");
                    }
                    else if (status == 72)
                    {
                        if (side.Continuing) gaps.Data.Add("恩佐斯沉睡前属性");
                        if (units.Count(v => BaseId(v.Card) == "BGFYM_009") > 1) gaps.Data.Add("恩佐斯印记归属");
                    }
                    else if (status == 73)
                    {
                        if (side.Tier is < 1 or > 7) gaps.Data.Add("亡灵造物的酒馆等级");
                        if (side.HandSlots == null) gaps.Data.Add("手牌容量");
                        if (side.Tier >= 5 && side.Counters.KnightsLost == null) gaps.Data.Add("永恒骑士死亡数");
                        gaps.Rules.Add("亡灵造物候选权重");
                    }
                    else if (status == 24)
                    {
                        var sources = m.Modifiers?.Where(x => x.Card == "BG37_321e" ||
                            _store.ByExternalId(BaseId(x.Card))?.HasKeyword("Deathrattle") == true).ToArray();
                        if (sources?.Any(x => x.Card == "BG37_321e") == true || (m.Deathrattle && (sources?.Length ?? 0) == 0))
                            gaps.Data.Add("变色龙亡语来源");
                        if (sources?.Any(x => x.Card != "BG37_321e" && CombatNative.RuleStatus(x.Card) == 0) == true)
                            gaps.Rules.Add("变色龙未建模亡语");
                        else if (m.Deathrattle) gaps.Rules.Add("变色龙复制效果");
                    }
                    else if (status == 22)
                    {
                        if (side.BattlecryHistory == null) gaps.Data.Add("战吼历史");
                        else if (side.BattlecryHistory.Any(v => v.Battlecry && !v.Silenced && CombatNative.RuleStatus(v.Card) == 0))
                            gaps.Rules.Add("沙德灵未建模战吼");
                        gaps.Rules.Add("沙德灵战吼");
                    }
                    else if (status is 19 or 20 or 21) { gaps.Data.Add("队友手牌"); gaps.Rules.Add("队友联动"); }
                    else if (status == 18)
                    {
                        if (side.Tavern == null) gaps.Data.Add("酒馆随从");
                        gaps.Rules.Add("仅计本方可见吞食");
                    }
                    else if (status is 4 or 11) gaps.Rules.Add("随机随从池");
                    else if (status is 2 or 10 || m.Deathrattle || card == null || !SimpleRules.IsMatch(rules)) gaps.Rules.Add(name);
                }
            }
            return gaps;
        }


        private static TextBlock Text(string text, double size, Brush color) => new()
        {
            Text = text, Foreground = color, FontFamily = Skin.Face, FontSize = size,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center
        };

        private void ShowStatus(string text) => Window.SetBody(new Border
        {
            CornerRadius = new CornerRadius(8), Background = Skin.HudSurface,
            Padding = new Thickness(14, 6, 14, 6), Child = Text(text, 13, Skin.Text)
        });

        private bool Show(CombatEstimate r, int round, PredictionGaps gaps, string title, bool tierKnown, int? cap,
            bool oursFinal, bool theirsFinal, int ourHealth, int theirHealth, bool ghost)
        {
            // Keep the diagnostics in the log; only an uncertainty marker belongs over the board.
            // Display ranges once the input uncertainty reaches one percentage point.
            bool ranges = r.ShowRanges;
            bool approximate = r.Uncertain > 0 || r.MissingPools != 0 || gaps.Any || r.Unresolved != 0 || !cap.HasValue;
            if (r.Gifts.ReserveAttack != 0 || r.Gifts.ReserveHealth != 0 || r.Gifts.Overflow != 0)
                LuguanWang.Diag.Log.Write($"battle prediction: round={round} samples={r.Samples} " +
                    $"reserveGain={r.Gifts.ReserveAttack}/{r.Gifts.ReserveHealth} estimatedOverflow={r.Gifts.Overflow}");
            if (approximate)
            {
                var pools = CombatNative.PoolNames.Where((_, i) => (r.MissingPools & (1UL << i)) != 0);
                LuguanWang.Diag.Log.Write($"battle prediction: round={round} unresolved={r.Unresolved} " +
                    $"incomplete={r.IncompleteSamples} pools={string.Join(',', pools)} data={string.Join(',', gaps.Data)} rules={string.Join(',', gaps.Rules)}");
            }
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Height = 50 };
            // During a relay only a side's last combat can produce hero damage or a knockout.
            StackPanel Damage(bool final, DamageRange damage, int count, int hp, int deaths, bool dealt)
            {
                var side = new StackPanel { Width = 81, VerticalAlignment = VerticalAlignment.Center };
                if (ranges || !final || !tierKnown || count == 0 || (dealt && ghost)) return side;
                var label = dealt ? "胜时均伤" : "败时均受";

                if (cap.HasValue && hp > 0)
                    side.Children.Add(Text((dealt ? "斩杀 " : "出局 ") + CombatEstimate.Percent(deaths, r.Samples), 13,
                        deaths == 0 ? Skin.Muted : dealt ? Skin.Gain : Skin.Loss));
                side.Children.Add(Text($"{label} {damage.Total / (double)count:0.#}", 11, Skin.Muted));
                return side;
            }
            var left = Damage(theirsFinal, r.Dealt, r.Wins, theirHealth, r.TheirDeaths, true);
            var right = Damage(oursFinal, r.Taken, r.Losses, ourHealth, r.OurDeaths, false);
            if (left.Children.Count > 0) strip.Children.Add(left);
            var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var odds = new StackPanel { Orientation = Orientation.Horizontal };
            var bar = new Grid { Height = 3, Margin = new Thickness(6, 4, 6, 0) };
            void Outcome(string label, int count, Brush color)
            {
                var metric = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                metric.Children.Add(Text(label, 12, color));
                string range = r.Rate(count,label=="胜",true);
                var value = Text(r.Rate(count,label=="胜"), ranges ? 15 : 18, color);
                metric.ToolTip = $"有效样本 {r.Attempts - r.Uncertain:N0} / {r.Attempts:N0}" +
                    (r.Uncertain > 0 ? $"\n{label}率范围 {range}（将缺失和未完成样本视为未知）" : "\n仅代表模拟结果");
                value.Margin = new Thickness(4, 0, 0, 0);
                metric.Children.Add(value);
                odds.Children.Add(new Viewbox { Width = 96, Height = 24, StretchDirection = StretchDirection.DownOnly,
                    Child = metric, Margin = new Thickness(2, 0, 2, 0) });
                if (count <= 0) return;
                var segment = new Border { Background = color };
                Grid.SetColumn(segment, bar.ColumnDefinitions.Count);
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(count, GridUnitType.Star) });
                bar.Children.Add(segment);
            }
            Outcome("胜", r.Wins, Skin.Gain);
            Outcome("平", r.Ties, Skin.Text);
            Outcome("负", r.Losses, Skin.Loss);
            center.Children.Add(odds);
            if (!ranges) center.Children.Add(bar);
            strip.Children.Add(center);
            if (right.Children.Count > 0) strip.Children.Add(right);
            if (title.Length > 0 || approximate)
            {
                var flags = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 8, 0) };
                if (title.Length > 0) flags.Children.Add(Text(title, 11, Skin.Muted));
                if (approximate)
                {
                    var reasons = new List<string>();
                    if (r.Unresolved != 0) reasons.Add($"未完成样本 {r.Unresolved}");
                    if (r.IncompleteSamples != 0) reasons.Add($"缺少输入样本 {r.IncompleteSamples}");
                    if (r.MissingPools != 0)
                    {
                        var pools = CombatNative.PoolNames.Where((_, i) => (r.MissingPools & (1UL << i)) != 0);
                        reasons.Add("缺少候选池：" + string.Join("、", pools));
                    }
                    if (gaps.Data.Count > 0) reasons.Add("缺少状态：" + string.Join("、", gaps.Data));
                    if (gaps.Rules.Count > 0) reasons.Add("未完全复刻：" + string.Join("、", gaps.Rules));
                    if (ranges) reasons.Insert(0, "区间表示缺失和未完成样本可能造成的波动，不包含规则偏差。");
                    var estimate = Text(ranges ? "范围估算" : "估算", 11, Skin.Accent);
                    estimate.ToolTip = reasons.Count == 0 ? "当前结果为估算" : string.Join("\n", reasons);
                    flags.Children.Add(estimate);
                }
                strip.Children.Add(flags);
            }
            Window.SetBody(new Border { Background = Skin.HudSurface, CornerRadius = new CornerRadius(8), Child = strip });
            return approximate;
        }

        private void Cancel()
        {
            _pending?.Cancel();
            _pending?.Dispose();
            _pending = null;
            _opening = null;
            _adviceKey = null;
            _waiting = -1;
        }

        public void Dispose()
        {
            _disposed = true;
            CodexSettings.CombatPredictionChanged -= SettingsChanged;
            Cancel();
            Window.Close();
        }
    }
}
