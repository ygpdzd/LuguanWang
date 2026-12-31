using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex;

internal sealed partial class StatsWindow
{
    private sealed record LabRound(CombatSide[] Home,CombatSide[] Away,int? Cap,int Seed,BattleMoment[] Events,string Note);
    private static BattleBody FromBoard(CombatMinionSnapshotDoc m)=>new(m.EntityId,m.CardId,m.Attack,m.Health,
        CombatLog.HistoryKeywords.Where(k=>m.Keywords?.Contains(k.Text)==true).Sum(k=>(int)k.Flag),m.Golden);
    private static BoardDoc LabCard(BattleBody m)=>new() { CardId=m.Card,Attack=m.Attack,Health=m.Health,Golden=m.Gold,
        Keywords=CombatLog.HistoryKeywords.Where(k=>(m.Flags&(int)k.Flag)!=0).Select(k=>k.Text).ToList() };

    // The engine numbers units independently on each side. Only the pair is unique.
    private sealed record LabUnit(Grid Host, TranslateTransform Flight, TranslateTransform Shake,
        Border Flash, FrameworkElement Lane, BattleBody Body, BoardTile Before, BoardTile After);

    private sealed record PlaybackStep(BattleMoment Start, BattleMoment End);
    private static int SpawnId(BattleMoment e) => e.Target > 0 ? e.Target : e.Source;

    private static PlaybackStep[] PlaybackSteps(BattleMoment[] tape)
    {
        var steps = new List<PlaybackStep>();
        for (int i = 0; i < tape.Length; i++)
        {
            var start = tape[i];
            // A summon is recorded once when it enters and once after all
            // immediate summon listeners have resolved. Play those snapshots
            // together so the minion appears with its gained stats/keywords.
            if (start.Kind == "summon" && start.Controller is 1 or 2)
            {
                int id = SpawnId(start), side = start.Controller - 1;
                var end = start;
                while (i+1 < tape.Length && tape[i+1] is { Kind: "summonResolve" or "reborn" } next &&
                    next.Exchange == start.Exchange && next.Controller == start.Controller && SpawnId(next) == id)
                    end = tape[++i];
                // In older live tapes the position and buff tags sometimes arrive
                // only in the next pre-attack snapshot. Never consume that attack.
                if (start.Target > 0 && end == start && i+1 < tape.Length &&
                    tape[i+1] is {} boundary && (boundary.Exchange == start.Exchange ||
                        (boundary.Kind=="relay" && boundary.Exchange==start.Exchange+1 &&
                         boundary.Rows[side].Any(v=>v.Id==id && v.Card==start.Cause) &&
                         boundary.Rows[side].Where(v=>v.Id!=id).Select(v=>(v.Id,v.Card))
                            .SequenceEqual(start.Rows[side].Select(v=>(v.Id,v.Card))))))
                {
                    var row = start.Rows[side];
                    var later = boundary.Rows[side];
                    var entered = later.FirstOrDefault(v => v.Id == id);
                    if (entered != null && row.All(v => v.Id != id) && row.Length < 7)
                    {
                        var list = row.ToList();
                        list.Insert(Math.Min(list.Count,Array.IndexOf(later,entered)),entered);
                        var rows = start.Rows.ToArray(); rows[side] = list.ToArray();
                        start = end = start with { Rows = rows };
                        row = rows[side];
                    }
                    // Only pull gains forward. Damage, shield loss and other actions
                    // belong to the following step, even if it also reveals a slot.
                    if (entered != null && boundary.Kind is not ("summon" or "relay" or "opening") &&
                        row.Select(v=>v.Id).SequenceEqual(later.Select(v=>v.Id)))
                    {
                        var rows = start.Rows.ToArray();
                        rows[side] = row.Select((v,j) => later[j].Card == v.Card && later[j].Health >= v.Health &&
                            later[j].Attack >= v.Attack && (later[j].Flags & v.Flags) == v.Flags ? later[j] : v).ToArray();
                        end = start with { Rows = rows };
                    }
                }
                steps.Add(new(start,end));
                continue;
            }
            // A death and the first deathrattle of that same entity are one visible
            // resolution in the client. Keep the following rattle attached so the
            // replay timeline does not show a misleading gap between them.
            if (start.Kind == "death" && i + 1 < tape.Length &&
                tape[i + 1] is { Kind: "rattle" } rattle &&
                rattle.Exchange == start.Exchange &&
                rattle.Controller == start.Controller &&
                start.Controller is 1 or 2 && rattle.Source == start.Source && start.Source > 0)
            {
                steps.Add(new(start, tape[++i]));
                continue;
            }
            // Live logs emit individual hits; the simulator emits a single combined snapshot.
            // Preserve the original tape for comparisons and stop at any new action.
            if (start.Kind == "attack")
                while (i + 1 < tape.Length && tape[i+1] is { Kind: "damage" } hit &&
                    hit.Exchange == start.Exchange && (hit.Source == 0 ||
                    (hit.Controller == start.Controller && hit.Source == start.Source)))
                    i++;
            steps.Add(new(start, tape[i]));
        }
        return steps.ToArray();
    }

    private static int AttackSide(PlaybackStep step)
    {
        var e = step.Start;
        bool Matches(int side) => e.Rows is { Length: 2 } && side is 0 or 1 &&
            (e.Rows[side] ?? Array.Empty<BattleBody>()).Any(x => x.Id == e.Source) &&
            (e.Rows[1-side] ?? Array.Empty<BattleBody>()).Any(x => x.Id == e.Target);
        int preferred = e.Controller is 1 or 2 ? e.Controller - 1 : -1;
        if (Matches(preferred)) return preferred;
        for (int side = 0; side < 2; side++) if (Matches(side)) return side;
        return preferred;
    }

    internal static void CheckPlaybackStepsForTest()
    {
        static BattleBody Body(int id, int health) => new(id, "test", 4, health, 0, false);
        var start = new BattleMoment(1,"attack",1,10,20,
            [[Body(10,8),Body(11,7)],[Body(20,6),Body(21,5),Body(22,4)]],"");
        var hit1 = new BattleMoment(1,"damage",2,0,20,
            [[Body(10,5),Body(11,7)],[Body(20,2),Body(21,5),Body(22,4)]],"");
        var hit2 = new BattleMoment(1,"damage",1,0,10,
            [[Body(10,5),Body(11,7)],[Body(20,2),Body(21,3),Body(22,2)]],"");
        var steps = PlaybackSteps([start,hit1,hit2]);
        var death=start with {Kind="death"};
        var rattle=death with {Kind="rattle"};
        if (PlaybackSteps([death,rattle,rattle]).Length!=2 ||
            PlaybackSteps([death,rattle with {Controller=2}]).Length!=2 ||
            PlaybackSteps([death,rattle with {Exchange=2}]).Length!=2)
            throw new InvalidOperationException("亡语合并跨越了实体或接力边界");
        if (steps.Length != 1 || !ReferenceEquals(steps[0].End,hit2) || AttackSide(steps[0]) != 0 ||
            steps[0].End.Rows[0][0].Health != 5 || steps[0].End.Rows[1][0].Health != 2 ||
            steps[0].End.Rows[1][1].Health != 3 || steps[0].End.Rows[1][2].Health != 2)
            throw new InvalidOperationException("攻击与双方及相邻随从的受击没有合并到撞击时点");
        var summon = new BattleMoment(1,"summon",1,30,0,
            [[Body(10,8),Body(30,2)],[Body(20,6)]],"");
        var resolved = new BattleMoment(1,"summonResolve",1,30,0,
            [[Body(10,9),Body(30,5)],[Body(20,6)]],"");
        var summonSteps = PlaybackSteps([summon,resolved]);
        if (summonSteps.Length != 1 || !ReferenceEquals(summonSteps[0].Start,summon) ||
            !ReferenceEquals(summonSteps[0].End,resolved) || summonSteps[0].End.Rows[0][1].Health != 5)
            throw new InvalidOperationException("召唤后即时联动没有合并到召唤动画");
        var live = summon with { Source=10, Target=30 };
        var real = PlaybackSteps([live,start with { Rows=resolved.Rows }]);
        if (real.Length!=2 || SpawnId(real[0].Start)!=30 || real[0].End.Rows[0][1].Health!=5 ||
            real[1].Start.Kind!="attack" || PlaybackSteps([summon,resolved,resolved with {Kind="reborn"}]).Length!=1)
            throw new InvalidOperationException("实战召唤实体、延迟增益或复生重复");
        var delayed=live with { Rows=[[Body(10,8)],[Body(20,6)]] };
        var damaged=hit1 with {Rows=[[Body(10,4),Body(30,5)],[Body(20,6)]]};
        var delayedSteps=PlaybackSteps([delayed,damaged]);
        if(delayedSteps.Length!=2 || delayedSteps[0].Start.Rows[0][1].Id!=30 ||
            delayedSteps[0].End.Rows[0][0].Health!=8 || delayedSteps[1].End.Rows[0][0].Health!=4)
            throw new InvalidOperationException("延迟入场不能提前结算下一次受伤");
    }

    private FrameworkElement AnimatedFormation(int side, PlaybackStep step,
        Dictionary<(int Side, int Id), LabUnit> units, double width = 58)
    {
        var cards = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        BoardTile Tile(BattleBody body)
        {
            var card = ResolveCard(body.Card) ?? _panel.Art.ArtOnlyCard(body.Card);
            var tile = new BoardTile(card, _panel.Art, width, body.Attack, body.Health,
                CombatLog.HistoryKeywords.Where(k => (body.Flags & (int)k.Flag) != 0).Select(k => k.Text),
                body.Gold, compact: true);
            void Fetched(int id)
            {
                if (card?.Id == id) tile.Dispatcher.BeginInvoke(new Action(() => { if (tile.IsLoaded) tile.Refresh(); }));
            }
            tile.Loaded += (_, _) => { _panel.Art.Fetched += Fetched; tile.Load(); };
            tile.Unloaded += (_, _) => { _panel.Art.Fetched -= Fetched; tile.Unload(); };
            return tile;
        }
        foreach (var body in step.Start.Rows[side] ?? Array.Empty<BattleBody>())
        {
            var flight = new TranslateTransform();
            var shake = new TranslateTransform();
            var host = new Grid { RenderTransform = new TransformGroup { Children = { flight, shake } } };
            var before = Tile(body);
            host.Children.Add(before);
            BoardTile after = null;
            var result = (step.End.Rows[side] ?? Array.Empty<BattleBody>()).FirstOrDefault(b => b.Id == body.Id);
            if (result != null && result != body)
            {
                after = Tile(result);
                after.Opacity = 0;
                host.Children.Add(after);
            }
            var flash = new Border { Background = new SolidColorBrush(Color.FromArgb(180, 235, 74, 77)),
                CornerRadius = new CornerRadius(24), Margin = new Thickness(8,10,8,17), Opacity = 0, IsHitTestVisible = false };
            host.Children.Add(flash);
            units[(side, body.Id)] = new(host, flight, shake, flash, cards, body, before, after);
            cards.Children.Add(host);
        }
        return cards;
    }

    private static void AnimateBattle(Dictionary<(int Side, int Id), LabUnit> units, PlaybackStep step,
        BattleMoment previous, FrameworkElement arena, double speed)
    {
        var action = step.Start;
        bool attack = action.Kind == "attack";
        int side = attack ? AttackSide(step) : action.Controller - 1;
        int impact = attack ? 185 : 0;
        KeyTime At(int ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms / speed));
        void Swap(BoardTile tile, double opacity)
        {
            var change = new DoubleAnimationUsingKeyFrames();
            change.KeyFrames.Add(new DiscreteDoubleKeyFrame(opacity, At(impact)));
            tile.BeginAnimation(OpacityProperty, change);
        }
        if (attack && side is 0 or 1 && units.TryGetValue((side, action.Source), out var strike) &&
            units.TryGetValue((1-side, action.Target), out var target))
        {
            Point Center(Grid host) => host.TranslatePoint(new Point(host.ActualWidth/2, host.ActualHeight/2), arena);
            Vector delta = Center(target.Host) - Center(strike.Host);
            // Align with the defender's column, leaving its health gem and adjacent cards visible.
            delta.Y -= Math.Sign(delta.Y) * Math.Min(Math.Abs(delta.Y), target.Host.ActualHeight * .56);
            Panel.SetZIndex(strike.Lane, 10);
            Panel.SetZIndex(strike.Host, 10);
            DoubleAnimationUsingKeyFrames Flight(double distance) => new()
            {
                KeyFrames = {
                    new EasingDoubleKeyFrame(0, At(0)),
                    new EasingDoubleKeyFrame(distance, At(impact), new QuadraticEase { EasingMode=EasingMode.EaseIn }),
                    new LinearDoubleKeyFrame(distance, At(impact+65)),
                    new EasingDoubleKeyFrame(0, At(485), new CubicEase { EasingMode=EasingMode.EaseOut })
                }
            };
            strike.Flight.BeginAnimation(TranslateTransform.XProperty, Flight(delta.X));
            strike.Flight.BeginAnimation(TranslateTransform.YProperty, Flight(delta.Y));
        }
        if (action.Kind == "death" && units.TryGetValue((side, action.Source), out var dead))
            dead.Host.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .12, TimeSpan.FromMilliseconds(360 / speed)));
        if (action.Kind == "summon" && units.TryGetValue((side, SpawnId(action)), out var spawned))
        {
            spawned.Host.Opacity = 0;
            spawned.Host.RenderTransformOrigin = new Point(.5, .5);
            var scale = new ScaleTransform(.55, .55);
            spawned.Host.RenderTransform = scale;
            spawned.Host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(230 / speed)));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(280 / speed)));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(280 / speed)));
        }
        if (!attack && action.Kind is not ("damage" or "summon")) return;
        foreach (var (key, unit) in units)
        {
            if (unit.After != null) { Swap(unit.Before, 0); Swap(unit.After, 1); }
            var before = action.Kind == "damage" ? previous?.Rows[key.Side]?.FirstOrDefault(b => b.Id == key.Id) : unit.Body;
            var after = step.End.Rows[key.Side]?.FirstOrDefault(b => b.Id == key.Id);
            if (before == null || after == null) continue;
            int lost = Math.Max(0, before.Health - after.Health);
            int gainedAttack = Math.Max(0, after.Attack - before.Attack);
            int gainedHealth = Math.Max(0, after.Health - before.Health);
            bool gainedKeyword = (after.Flags & ~before.Flags) != 0;
            bool shield = (before.Flags & ~after.Flags & (int)CombatKeyword.Shield) != 0;
            if (lost == 0 && gainedAttack == 0 && gainedHealth == 0 && !shield && !gainedKeyword && !(attack && key == (1-side, action.Target))) continue;
            unit.Shake.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimationUsingKeyFrames {
                KeyFrames = {
                    new DiscreteDoubleKeyFrame(0, At(impact)),
                    new LinearDoubleKeyFrame(-4, At(impact+30)), new LinearDoubleKeyFrame(4, At(impact+70)),
                    new LinearDoubleKeyFrame(-2, At(impact+110)), new LinearDoubleKeyFrame(0, At(impact+145))
                }
            });
            if (lost == 0 && gainedAttack == 0 && gainedHealth == 0 && !shield && !gainedKeyword) continue;
            if (shield) unit.Flash.Background = Brushes.Gold;
            else if (gainedKeyword || gainedAttack > 0 || gainedHealth > 0) unit.Flash.Background = new SolidColorBrush(Color.FromArgb(210, 61, 190, 118));
            unit.Flash.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames {
                KeyFrames = { new DiscreteDoubleKeyFrame(.78, At(impact)), new LinearDoubleKeyFrame(0, At(impact+170)) }
            });
            if (lost == 0 && gainedAttack == 0 && gainedHealth == 0) continue;
            var rise = new TranslateTransform();
            bool lower = key.Side == 0;
            string delta = lost > 0 ? "-" + lost : "+" + gainedAttack + "/+" + gainedHealth;
            var label = new TextBlock { Text = delta, Foreground = Brushes.White,
                Background = lost > 0 ? Brushes.Firebrick : new SolidColorBrush(Color.FromRgb(36, 133, 80)),
                FontSize = 15, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = lower ? VerticalAlignment.Bottom : VerticalAlignment.Top,
                IsHitTestVisible = false, Opacity = 0, RenderTransform = rise };
            var overlay = new Canvas { IsHitTestVisible = false };
            overlay.Children.Add(label);
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, (unit.Host.ActualWidth-label.DesiredSize.Width)/2);
            Canvas.SetTop(label, lower ? unit.Host.ActualHeight-label.DesiredSize.Height : 0);
            unit.Host.Children.Add(overlay);
            rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames {
                KeyFrames = { new DiscreteDoubleKeyFrame(0, At(impact)), new LinearDoubleKeyFrame(lower ? 16 : -16, At(impact+400)) }
            });
            label.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames {
                KeyFrames = { new DiscreteDoubleKeyFrame(1, At(impact)), new LinearDoubleKeyFrame(1, At(impact+200)),
                    new LinearDoubleKeyFrame(0, At(impact+400)) }
            });
        }
    }
    private static CombatPlayerSnapshotDoc OwnBoard(GameDoc game,TurnDoc t)
    {
        bool Mine(CombatPlayerSnapshotDoc s)=>s.Local&&!s.Teammate&&s.Board?.Count>0&&
            (game.LocalPlayerId>0?s.PlayerId==game.LocalPlayerId:!game.Duos);
        if(t?.RecruitBoard is {Count:>0}) return new() {Local=true,PlayerId=game.LocalPlayerId,Hero=game.Hero,Board=t.RecruitBoard};
        var opening=t?.Opening?.FirstOrDefault(Mine);
        if(opening!=null || game.Duos&&!game.SeatAware)return opening;
        return t?.Combat?.SelectMany(f=>f.Players??[]).Where(Mine).OrderByDescending(s=>s.Board.Count).FirstOrDefault();
    }
    private LabRound LoadLab(GameDoc game,int number,bool ownOnly=false)
    {
        var t=game.Turns?.FirstOrDefault(x=>x.Turn==number);
        string note="旧战绩 · 按可见阵容和当前卡表估算";
        try {
            var doc=BattleArchive.Load(t?.ArchiveStart??game.StartedAt,game.Hero,game.LocalPlayerId,number);
            if(doc!=null) {
                var known=OpeningSides(game,t,number);
                var seats=doc.Frames.SelectMany(f=>f.Opening.Sides).Where(s=>!s.Continuing).Select(s=>{
                    var recorded=known.FirstOrDefault(x=>x.PlayerId==s.Seat && s.Seat>0);
                    return s with {HeroCard=s.HeroCard??recorded?.Hero??(s.Seat==game.LocalPlayerId?game.Hero:null),
                        HeroPower=s.HeroPower>0?s.HeroPower:recorded?.HeroPower??0};
                }).ToArray();
                var home=seats.Where(s=>s.Controller==doc.Local).ToArray();
                var away=seats.Where(s=>s.Controller!=doc.Local).ToArray();
                foreach(var team in new[]{home,away})
                    if(team.Length==2) team[1]=CombatNative.BeforeRelay(team[0],team[1]);
                if(home.Length>0 && away.Length>0 && (!ownOnly||home.Any(x=>x.Seat==doc.Local))) return new(home,away,doc.Frames[0].Opening.Cap,doc.Frames[0].Seed,
                    BattleReview.Actual(doc),BattleArchive.SameEngine(doc)?"已载入原始快照与卡池":"引擎版本不同 · 使用当前规则复算");
            }
        } catch(Exception ex) { note="快照读取失败 · 按可见阵容估算"; Diag.Log.Write(ex.Message); }
        var all=OpeningSides(game,t,number); var enemy=RoundOpponent(t,all);
        var state=new MatchState(); if(game.Available!=null) state.Available.AddRange(game.Available);
        var pools=new CombatPools(_panel.Store);
        CombatSide Build(CombatPlayerSnapshotDoc side) {
            bool recruitLock=side.Local && side.Board.Count>0 && side.Board.All(m=>m.Keywords?.Contains("无法攻击")==true);
            var row=side.Board.OrderBy(x=>x.Position).Take(7).Select(m=> {
                var card=ResolveCard(m.CardId); var b=FromBoard(m);
                var v=card==null?new CombatMinion(m.CardId??"",0,1,1,0,false,false,false):CombatLog.PrintedMinion(card);
                var flags=m.Keywords==null?v.Keywords:(CombatKeyword)b.Flags;
                if(recruitLock && card!=null && card.PlainText?.Contains("无法攻击")!=true && card.PlainText?.Contains("不能攻击")!=true)
                    flags&=~CombatKeyword.CantAttack;
                return v with {Card=m.CardId??"",Attack=m.Attack,Health=m.Health,Golden=m.Golden||m.CardId?.EndsWith("_G")==true,
                    Keywords=flags};
            }).ToArray();
            int tier=side.Local? game.Tier:game.Opponents?.FirstOrDefault(r=>r.Turn==number)?.Players?.FirstOrDefault(p=>p.PlayerId==side.PlayerId)?.Tier??1;
            var info=all.FirstOrDefault(x=>side.PlayerId>0 && x.PlayerId==side.PlayerId)??side;
            return pools.Build(new CombatSide(side.PlayerId,side.PlayerId,!side.Local,30,Math.Clamp(tier,1,7),row,info.OpeningEffects??[],info.HeroPower,[],true,new(null,null,null,null,0,null),[], HeroCard: info.Hero??side.Hero),state,game.Duos,0,number);
        }
        var mine=OwnBoard(game,t);
        var homeSide=mine; var awaySide=enemy;
        var events=new List<BattleMoment>();
        foreach(var f in t?.Combat??[]) {
            homeSide=f.Players?.FirstOrDefault(s=>s.Local||s.Teammate)??homeSide;
            awaySide=f.Players?.FirstOrDefault(s=>!s.Local&&!s.Teammate)??awaySide;
            events.Add(new BattleMoment(1,"sample",0,0,0,[(homeSide?.Board??[]).Select(FromBoard).ToArray(),(awaySide?.Board??[]).Select(FromBoard).ToArray()],f.At)
                { HomeSeat=homeSide?.PlayerId??0,AwaySeat=awaySide?.PlayerId??0 });
        }
        if(game.Duos && game.SeatAware && t?.Opening is {Count:4} four && four.All(x=>x.Board!=null) &&
            four.Select(x=>x.PlayerId).Distinct().Count()==4 && four.Count(x=>x.Teammate)==1 && four.Count(x=>x.Local)==1 &&
            four.Any(x=>x.Local&&!x.Teammate&&x.PlayerId==game.LocalPlayerId)) {
            CombatSide[] Team(bool friendly)=>four.Where(x=>(x.Local||x.Teammate)==friendly).Select((x,i)=> {
                var side=Build(x);
                return i==0?side:side with {Counters=side.Counters with {ReserveUsed=true}};
            }).ToArray();
            return new(Team(true),Team(false),null,101,events.ToArray(),note);
        }
        return new(mine==null?[]:[Build(mine)],enemy?.Board==null?[]:[Build(enemy)],null,101,events.ToArray(),note);
    }

    private async void ShowLab(GameDoc game,int turn,bool direct)
    {
        int request=++_request; ClearRoundNavigation(); _body.Children.Clear(); _scroll.ScrollToTop();
        var bar=new WrapPanel(); _body.Children.Add(bar);
        bar.Children.Add(Chip("‹  返回战绩",false,()=>{_request++;ShowDetail(game,direct);}));
        bar.Children.Add(Skin.Label($"  第 {turn} 回合   ·   模拟与回放",16,Skin.Text));
        _status.Text="正在读取阵容…";
        try {
            var games=direct?await Task.Run(ReadLocalGames):_games;
            if(request!=_request)return;
            var choices=games.Where(g=>g.Duos==game.Duos && g.Final && LastTurn(g)>0 &&
                (g.Files!=null || g.Turns?.Count>0 && OwnBoard(g,g.Turns.MaxBy(t=>t.Turn))!=null && g.Turns.Max(t=>t.Turn)==LastTurn(g))).ToArray();
            var labels=choices.Select(g=>$"{g.StartedAt}  {NameOf(g.Hero)}  #{g.Place}").ToArray();
            var pick=new WrapPanel {Margin=new Thickness(0,10,0,5)}; _body.Children.Add(pick);
            ComboBox Selector(string initial) {
                var list=new ComboBox {Foreground=System.Windows.Media.Brushes.Black,Width=260,Margin=new Thickness(0,0,8,0),ItemsSource=labels.Prepend(initial).ToArray(),SelectedIndex=0};
                pick.Children.Add(list); return list;
            }
            var left=Selector("本回合 · 我方"); var right=Selector("本回合 · 对方");
            var content=new StackPanel(); _body.Children.Add(content);
            int generation=0;
            async void Refresh() {
                int gen=++generation; bool Stale()=>request!=_request||gen!=generation;
                content.Children.Clear(); _status.Text="正在读取阵容…";
                try {
                    int l=left.SelectedIndex,r=right.SelectedIndex;
                    LabRound Load(int i)=>i==0?LoadLab(game,turn,l==0&&r>0):LoadLab(ExpandGame(choices[i-1]) ??
                        throw new InvalidOperationException("本局记录已变化，请刷新战绩"),LastTurn(choices[i-1]),true);
                    var a=await Task.Run(()=>Load(l)); if(Stale())return;
                    var b=l==r?a:await Task.Run(()=>Load(r)); if(Stale())return;
                    _status.Text="";
                    var us=a.Home; var them=r==0?b.Away:b.Home;
                    bool original=l==0&&r==0;
                    if(!original && l==0 && game.Duos && !us.Any(s=>s.Seat==game.LocalPlayerId))us=[];
                    if(!original) {
                        us=us.OrderByDescending(s=>s.Seat==(l==0?game:choices[l-1]).LocalPlayerId).ToArray();
                        if(r>0) them=them.OrderByDescending(s=>s.Seat==choices[r-1].LocalPlayerId).ToArray();
                    }
                    bool homeReserve=game.Duos&&us.Length==2, awayReserve=game.Duos&&them.Length==2;
                    bool relay=homeReserve&&awayReserve;
                    var actual=original?a.Events:Array.Empty<BattleMoment>();
                    content.Children.Add(Hint(string.Join(" · ",new[]{a.Note,b.Note}.Distinct())+(game.Duos?
                        relay?" · 四人接力，后备按首次出场估算":homeReserve||awayReserve?
                        " · 仅载入已记录的一方后备，胜率为估算":" · 四人资料不全，仅模拟首组阵容":"") ));
                    if(us.Length==0||them.Length==0) {
                        content.Children.Add(Hint("缺少开战阵容，可从上方另选一局。"));
                        if(actual.Length>0) LabPlayer(content,actual,[],a.Home,a.Away); return;
                    }
                    CombatSide First(CombatSide s)=>original?s:s with {ReserveUsed=false,Partner=null,Counters=s.Counters with {ReserveUsed=false,PartnerPending=false}};
                    var originalTrial=new CombatNative.Trial(First(us[0]),First(them[0]),original?a.Cap:null,10000,a.Seed,homeReserve?us[1]:null,awayReserve?them[1]:null);
                    var trial=originalTrial;
                    var board=new StackPanel(); var controls=new WrapPanel(); var score=Hint(""); var player=new StackPanel();
                    var factors=new StackPanel(); var insights=new StackPanel(); var positions=new StackPanel();
                    bool expanded=false; CombatEstimate result=null;
                    var tabs=new WrapPanel {Margin=new Thickness(0,5,0,7)};
                    var prep=new StackPanel(); var fight=new StackPanel(); var post=new StackPanel();
                    var phases=new[]{prep,fight,post};
                    content.Children.Add(tabs);
                    foreach(var phase in phases)content.Children.Add(phase);
                    prep.Children.Add(board); prep.Children.Add(controls); prep.Children.Add(positions); prep.Children.Add(factors);
                    var fightControls=new WrapPanel();
                    fight.Children.Add(fightControls); fight.Children.Add(score); fight.Children.Add(insights); fight.Children.Add(player);
                    var verdict=RoundVerdict(game.Turns?.FirstOrDefault(t=>t.Turn==turn));
                    if(original) {
                        post.Children.Add(Metric($"第 {turn} 回合   ·   实战  {verdict.Caption}",15,verdict.Ink));
                        var credits=CombatContributions.Read(actual);
                        post.Children.Add(ContributionChart(credits,game.LocalPlayerId,game.Duos,card=>NameOf(card),
                            (line,card)=>AddThumb(line,card,false,32)));
                    } else post.Children.Add(Hint("自选对战没有实战记录，切回本回合可查看关键贡献。"));
                    void Phase(int index) {
                        tabs.Children.Clear();
                        string[] labels=["备战 · 站位","战斗 · 预测与回放","战后 · 关键贡献"];
                        for(int n=0;n<phases.Length;n++) {
                            int k=n; phases[k].Visibility=k==index?Visibility.Visible:Visibility.Collapsed;
                            tabs.Children.Add(Chip(labels[k],k==index,()=>Phase(k)));
                        }
                    }
                    Phase(original && actual.Any(e=>e.Kind=="damage")?2:0);
                    int selected=-1,run=0;
                    void Draw() {
                        board.Children.Clear();
                        void Row(string title,CombatSide side,bool edit) {
                            var line=new WrapPanel(); board.Children.Add(line);
                            line.Children.Add(Skin.Label(title,12,Skin.Muted));
                            for(int j=0;j<side.Minions.Count;j++) {
                                int k=j;var m=side.Minions[k];
                                var card=Formation([LabCard(new(0,m.Card,m.Attack,m.Health,(int)m.Keywords,m.Golden))],58);
                                if(edit) {
                                    var tile=new Border {Child=card,BorderThickness=new Thickness(0,0,0,3),BorderBrush=selected==k?Skin.Accent:Skin.Surface,Cursor=System.Windows.Input.Cursors.Hand};
                                    tile.MouseLeftButtonUp+=(_,_)=> {
                                        if(selected<0){selected=k;Draw();return;}
                                        var row=trial.Ours.Minions.ToArray(); (row[selected],row[k])=(row[k],row[selected]); selected=-1;
                                        trial=trial with {Ours=trial.Ours with {Minions=row}}; Draw(); Calculate();
                                    };line.Children.Add(tile);
                                } else line.Children.Add(card);
                            }
                        }
                        Row("敌方   ",trial.Theirs,false); if(awayReserve) Row("后备   ",trial.TheirReserve,false);
                        bool mate=game.Duos && original && trial.Ours.Seat!=game.LocalPlayerId;
                        Row(mate?"队友   ":"我方   ",trial.Ours,true); if(homeReserve) Row(mate?"本人   ":"队友   ",trial.OurReserve,false);
                    }
                    async void ShowFactors() {
                        factors.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
                        if(!expanded || result==null || factors.Children.Count>0)return;
                        var input=trial; var odds=result; int id=run;
                        bool Gone()=>Stale()||run!=id;
                        if(odds.Uncertain!=0 || odds.Samples!=input.Iterations) {
                            factors.Children.Add(Hint("样本不完整，无法对比随从效果。")); return;
                        }
                        factors.Children.Add(Hint("正在逐张复算首发随从…"));
                        try {
                            var effects=await Task.Run(()=>BattleReview.Factors(input,odds,Gone));
                            if(Gone())return;
                            factors.Children.Clear();
                            factors.Children.Add(FactorChart(input,odds,effects,game.Duos && original && input.Ours.Seat!=game.LocalPlayerId,
                                card=>NameOf(card),(line,card)=>AddThumb(line,card,false,28)));
                        } catch(Exception ex) {
                            if(Gone())return;
                            factors.Children.Clear(); factors.Children.Add(Hint(ex.Message));
                        }
                    }
                    async void ComparePositions(CombatNative.Trial input,Func<bool> gone) {
                        positions.Children.Add(Hint("推荐站位 · 正在比较单次换位…"));
                        try {
                            var test=await Task.Run(()=>BattleReview.TestPositions(input,gone,false));
                            if(gone())return;
                            positions.Children.Clear();
                            positions.Children.Add(SwapChart(test,game.Duos && original && input.Ours.Seat!=game.LocalPlayerId,()=>{
                                if(gone() || !test.Recommend)return;
                                trial=test.Best; selected=-1; Draw(); Calculate();
                            }));
                        } catch(Exception ex) {
                            if(gone())return;
                            positions.Children.Clear(); positions.Children.Add(Hint("站位复测失败 · "+ex.Message));
                        }
                    }
                    async void Calculate(bool guided=false) {
                        int id=++run;bool Gone()=>Stale()||run!=id;
                        factors.Children.Clear(); insights.Children.Clear(); positions.Children.Clear(); result=null;
                        score.Visibility=Visibility.Visible;
                        positions.Children.Add(Hint("正在计算站位…"));
                        player.Children.Clear();score.Text="正在模拟 10,000 场…";
                        try {
                            var input=trial;
                            var odds=await Task.Run(()=>CombatNative.RunLab(input).Odds); if(Gone())return;
                            positions.Children.Clear(); score.Visibility=Visibility.Collapsed; score.Text="";
                            var heading=new WrapPanel {Margin=new Thickness(0,6,0,0)};
                            heading.Children.Add(Metric((input.Ours==originalTrial.Ours && original?"开战阵容":"自选阵容")+
                                $"模拟  ·  {odds.Attempts:N0} 场",12,Skin.Muted));
                            insights.Children.Add(heading);
                            if(odds.Uncertain==0 && odds.Samples==input.Iterations && odds.MissingPools==0)
                                ComparePositions(input,Gone);
                            else positions.Children.Add(Hint("推荐站位 · 样本不完整，暂不建议换位"));
                            if(odds.Uncertain==0 && odds.Samples>0) insights.Children.Add(OddsChart(odds));
                            else { score.Visibility=Visibility.Visible; score.Text=BattleReview.Odds(odds); }
                            result=odds; ShowFactors();
                            var (tape,note)=await Task.Run(()=> {
                                var cards=_panel.Store.All.Select(c=>c.ExternalId);
                                return guided?BattleReview.Guided(input,cards,actual):(BattleReview.Simulate(input,cards),"");
                            }); if(Gone())return;
                            if(note.Length>0)player.Children.Add(Hint(note+" · 胜率仍按随机模拟计算"));
                            if(actual.Length>0)player.Children.Add(Hint("单场对照 · "+BattleReview.Compare(actual,tape)));
                            LabPlayer(player,actual,tape,a.Home,a.Away,trial);
                        } catch(Exception ex) {if(Gone())return; if(result==null){positions.Children.Clear();positions.Children.Add(Hint(ex.Message));} score.Visibility=Visibility.Visible; score.Text+="\n"+ex.Message;if(actual.Length>0) LabPlayer(player,actual,[],a.Home,a.Away);}
                    }
                    if(actual.Any(e=>e.Kind=="attack")) fightControls.Children.Add(Chip("按实战对照",false,()=>{
                        trial=originalTrial;selected=-1;Draw();Calculate(guided:true);
                    }));
                    fightControls.Children.Add(Chip("换一场模拟",false,()=>{trial=trial with {Seed=Random.Shared.Next()};Calculate();}));
                    var toggle=new ContentControl();
                    void ToggleLabel()=>toggle.Content=Chip(expanded?"收起效果模拟 ▴":"效果模拟 ▾",expanded,()=>{
                        expanded=!expanded; ToggleLabel(); ShowFactors();
                    });
                    ToggleLabel(); controls.Children.Add(toggle);
                    controls.Children.Add(Chip("复原",false,()=>{trial=originalTrial;selected=-1;Draw();Calculate();}));
                    controls.Children.Add(Hint("点两张我方首发随从交换站位")); Draw(); Calculate();
                } catch(Exception ex) {if(!Stale())_status.Text="读取失败："+ex.Message;}
            }
            left.SelectionChanged+=(_,_)=>Refresh();right.SelectionChanged+=(_,_)=>Refresh(); Refresh();
        } catch(Exception ex) {if(request==_request)_status.Text=ex.Message;}
    }
    private FrameworkElement OpeningEffects(CombatSide side)
    {
        var line = new WrapPanel { Margin = new Thickness(0, 1, 0, 4) };
        if (side == null) return line;
        if (!string.IsNullOrWhiteSpace(side.HeroCard))
        {
            AddThumb(line, side.HeroCard, true, 28);
            line.Children.Add(Skin.Label(NameOf(side.HeroCard) + "  ", 10, Skin.Text));
        }
        var power = side.HeroPower > 0 ? _panel.Store.All.FirstOrDefault(card => card.Id == side.HeroPower) : null;
        if (power != null)
        {
            AddThumb(line, power.ExternalId, true, 24);
            line.Children.Add(Skin.Label("技能  " + power.Name + "    ", 10, Skin.Accent));
        }
        var effects = (side.Effects ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal)
            .Select(id => (Id: id, Card: ResolveCard(id)))
            .Where(x => x.Card != null && x.Card.Type != "minion" &&
                (x.Card.IsSpell || x.Card.IsHeroPower || x.Card.IsType("battleground_trinket") || x.Card.IsType("battleground_objective")))
            .ToArray();
        foreach (var effect in effects)
        {
            string name = effect.Card.Name;
            if (power != null && effect.Card.Id == power.Id) continue;
            line.Children.Add(Skin.Label("开战  " + name + "    ", 10, Skin.Text));
        }
        if (line.Children.Count == 0) line.Children.Add(Skin.Label("开局技能与法术未记录", 10, Skin.Muted));
        return line;
    }

    private void LabPlayer(Panel host,BattleMoment[] real,BattleMoment[] simulated,
        CombatSide[] actualHome = null, CombatSide[] actualAway = null,
        CombatNative.Trial simulation = null)
    {
        bool showActual=real.Length>0;
        var actualSteps = PlaybackSteps(real);
        var simulatedSteps = PlaybackSteps(simulated);
        var events = showActual ? actualSteps : simulatedSteps;
        double rate = 1;
        int current=-1;
        var mode=new WrapPanel { Margin=new Thickness(0,2,0,4) }; host.Children.Add(mode);
        var nav=new WrapPanel(); host.Children.Add(nav);
        var slider=new Slider {Minimum=0,Maximum=Math.Max(0,events.Length-1),TickFrequency=1,
            IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Margin=new Thickness(0,6,0,6)};
        host.Children.Add(slider);
        var arena=new Border { Background=Skin.Surface, BorderBrush=Skin.Line,
            BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(10),
            Padding=new Thickness(10,8,10,8), Margin=new Thickness(0,5,0,8) };
        var board=new StackPanel(); arena.Child=board; host.Children.Add(arena);
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};
        var status=Hint(""); var play=Skin.Label("▶ 播放",13,Skin.Accent);play.Cursor=System.Windows.Input.Cursors.Hand;
        void Stop(){timer.Stop();play.Text="▶ 播放";}
        void Draw()
        {
            if(events.Length==0){board.Children.Clear();status.Text="没有可播放的战斗事件";return;}
            int i=Math.Clamp((int)slider.Value,0,events.Length-1);
            if(current==i)return;current=i;
            var step=events[i]; var e=step.Start;
            string Unit(bool target)
            {
                string id=BattleReview.Actor(e,target)?.Card;
                if(e.Kind=="death"&&id==null&&e.Controller>0)
                    for(int j=i-1;j>=0&&events[j].End.Exchange==e.Exchange&&id==null;j--)
                        id=events[j].End.Rows[e.Controller-1]?.FirstOrDefault(x=>x.Id==e.Source)?.Card;
                if(string.IsNullOrEmpty(id))id=e.Cause;
                return string.IsNullOrEmpty(id)?"随从":NameOf(id);
            }
            string text=e.Kind switch {"opening"=>"开战","relay"=>"队友接力","attack"=>$"{Unit(false)} → {Unit(true)}",
                "damage"=>Unit(e.Source!=0)+" 受到伤害","death"=>Unit(false)+" 阵亡","summon"=>"召唤 · "+(e.Cause==null?Unit(false):NameOf(e.Cause)),"rattle"=>Unit(false)+" · 亡语",
                "reborn"=>Unit(false)+" 复生","end"=>"战斗结束",_=>"战斗画面"};
            if (e.Kind == "death" && step.End?.Kind == "rattle") text = Unit(false) + " 阵亡 · 亡语";
            string actor=e.Kind is "attack" or "rattle" or "death" or "summon" or "reborn" ? e.Controller==1?"我方 · ":"敌方 · ":"";
            status.Text=$"   {i+1} / {events.Length}";
            board.Children.Clear();board.Children.Add(Hint($"{e.Time}   {actor}{text}"));
            var units = new Dictionary<(int Side, int Id), LabUnit>();
            foreach(int side in new[]{1,0})
            {
                var row=e.Rows[side];
                int seat=side==0?e.HomeSeat:e.AwaySeat;
                var team=side==0?actualHome:actualAway;
                var first=showActual?team?.FirstOrDefault():side==0?simulation?.Ours:simulation?.Theirs;
                var reserve=showActual?team?.ElementAtOrDefault(1):side==0?simulation?.OurReserve:simulation?.TheirReserve;
                var detail=seat==0 || first?.Seat==seat?first:reserve?.Seat==seat?reserve:null;
                string caption=side==1?"敌方":"我方";
                if(detail!=null && detail==reserve) caption+=" · 接力";
                board.Children.Add(Skin.Label(caption+(row.Length==0?" · 空场":""),11,Skin.Muted));
                board.Children.Add(OpeningEffects(detail));
                board.Children.Add(AnimatedFormation(side,step,units));
            }
            var prior = i > 0 ? events[i-1].End : null;
            var frame = board.Children[0];
            board.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!board.IsLoaded || frame != board.Children[0]) return;
                board.UpdateLayout();
                AnimateBattle(units,step,prior,board,rate);
            }));
        }
        void Select(bool actual)
        {
            if((actual&&real.Length==0)||(!actual&&simulated.Length==0))return;
            Stop();showActual=actual;events=actual?actualSteps:simulatedSteps;current=-1;
            mode.Children.Clear();
            if(real.Length>0)mode.Children.Add(Chip("实战回放",showActual,()=>Select(true)));
            if(simulated.Length>0)mode.Children.Add(Chip("模拟回放",!showActual,()=>Select(false)));
            slider.Maximum=Math.Max(0,events.Length-1);slider.Value=0;Draw();
        }
        play.MouseLeftButtonUp+=(_,_)=>{if(timer.IsEnabled){Stop();return;}if(slider.Value>=slider.Maximum)slider.Value=0;play.Text="Ⅱ 暂停";timer.Start();};
        nav.Children.Add(play);
        foreach(double speed in new[]{0.5,1,2,4})nav.Children.Add(Chip(speed+"×",false,()=>{rate=speed; timer.Interval=TimeSpan.FromMilliseconds(700/speed);}));
        nav.Children.Add(status);
        timer.Tick+=(_,_)=>{if(slider.Value>=slider.Maximum)Stop();else slider.Value++;};
        host.Unloaded+=(_,_)=>Stop();
        if(real.Length>0)mode.Children.Add(Chip("实战回放",showActual,()=>Select(true)));
        if(simulated.Length>0)mode.Children.Add(Chip("模拟回放",!showActual,()=>Select(false)));
        slider.ValueChanged+=(_,_)=>Draw();Draw();
    }
}
