using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex;

internal sealed partial class StatsWindow
{
    // Positive widths share the available space; negative widths reserve pixels.
    private static Grid InsightRow(params double[] widths)
    {
        var row=new Grid();
        foreach(var w in widths) row.ColumnDefinitions.Add(new ColumnDefinition {
            Width=new GridLength(Math.Abs(w),w<0?GridUnitType.Pixel:GridUnitType.Star)
        });
        return row;
    }

    private static void PutInsight(Grid row,int column,FrameworkElement item)
    {
        Grid.SetColumn(item,column); row.Children.Add(item);
    }

    private static TextBlock Metric(string text,double size,Brush color,bool right=false)
    {
        var t=Skin.Label(text,size,color);
        t.TextAlignment=right?TextAlignment.Right:TextAlignment.Left;
        t.TextTrimming=TextTrimming.CharacterEllipsis;
        if(size>=14)t.FontWeight=FontWeights.SemiBold;
        return t;
    }

    private static Grid RangeBar(double start,double end,double total,Brush color)
    {
        var track=InsightRow(start,end-start,Math.Max(0,total-end));
        track.Background=Skin.LineSoft; track.Height=8; track.VerticalAlignment=VerticalAlignment.Center;
        PutInsight(track,1,new Border {Background=color,CornerRadius=new CornerRadius(2)});
        return track;
    }

    private static FrameworkElement OddsChart(CombatEstimate o)
    {
        var panel=new StackPanel();
        var legend=InsightRow(1,1,1);
        var strip=InsightRow(o.Wins,o.Ties,o.Losses);
        strip.Height=9; strip.Margin=new Thickness(0,5,0,12);
        void Segment(int i,string caption,int count,Brush color)
        {
            var line=new StackPanel {Orientation=Orientation.Horizontal,
                HorizontalAlignment=new[]{HorizontalAlignment.Left,HorizontalAlignment.Center,HorizontalAlignment.Right}[i]};
            line.Children.Add(Metric(caption+"  ",12,color));
            line.Children.Add(Metric($"{100d*count/o.Samples:0.0}%",21,color));
            PutInsight(legend,i,line); PutInsight(strip,i,new Border {Background=color});
        }
        Segment(0,"胜",o.Wins,Skin.Gain); Segment(1,"平",o.Ties,Skin.Muted); Segment(2,"负",o.Losses,Skin.Loss);
        panel.Children.Add(legend); panel.Children.Add(strip);
        int second=o.Samples-o.FirstSamples, laterWins=o.Wins-o.FirstWins;
        var head=InsightRow(1,2);
        PutInsight(head,0,Metric("开局胜率",13,Skin.Text));
        string diff="仅出现一种顺序";
        if(o.FirstSamples>0 && second>0) {
            double gap=100d*o.FirstWins/o.FirstSamples-100d*laterWins/second;
            diff=Math.Abs(gap)<.05?"先后手持平":$"{(gap>0?"先手":"后手")}高 {Math.Abs(gap):0.0} 个百分点";
        }
        PutInsight(head,1,Metric(diff,12,Skin.Accent,true)); panel.Children.Add(head);
        void InitiativeLine(string label,int wins,int count,Brush brush)
        {
            var row=InsightRow(-40,1,-65,-75); row.Height=23;
            PutInsight(row,0,Metric(label,12,Skin.Muted));
            if(count>0)PutInsight(row,1,RangeBar(0,wins,count,brush));
            PutInsight(row,2,Metric(count>0?$"{100d*wins/count:0.0}%":"—",14,brush,true));
            PutInsight(row,3,Metric(count>0?$"{count:N0} 场":"未出现",11,Skin.Muted,true));
            panel.Children.Add(row);
        }
        InitiativeLine("先手",o.FirstWins,o.FirstSamples,Skin.Accent);
        InitiativeLine("后手",laterWins,second,Skin.Text);
        return new Border {Background=Skin.SurfaceRaised,CornerRadius=new CornerRadius(7),
            Margin=new Thickness(0,7,0,6),Padding=new Thickness(14,9,14,10),Child=panel};
    }

    private static FrameworkElement SwapChart(BattleReview.PositionTest test,bool mate,Action apply)
    {
        var panel=new StackPanel();
        var title=new DockPanel();
        var count=Metric($"已对比 {test.Tested}/{test.Total} 种换位",11,Skin.Muted,true);
        DockPanel.SetDock(count,Dock.Right); title.Children.Add(count);
        title.Children.Add(Metric((mate?"队友推荐站位":"推荐站位")+"    "+test.Verdict,14,
            test.Recommend?Skin.Gain:Skin.Accent));
        panel.Children.Add(title);
        if(test.Verified) {
            var line=new WrapPanel {Margin=new Thickness(0,5,0,0)};
            double delta=100*(test.After-test.Before);
            line.Children.Add(Metric($"独立复测    原位 {test.Before:P2}    →    {test.Left+1} ↔ {test.Right+1} 号位  {test.After:P2}     ",12,Skin.Text));
            line.Children.Add(Metric($"{delta:+0.00;-0.00;0.00} 个百分点    ",13,test.Recommend?Skin.Gain:Skin.Muted));
            if(test.Recommend) line.Children.Add(Chip("试用站位",true,apply));
            else if(delta>0)line.Children.Add(Metric("提升不足 2 个百分点",11,Skin.Muted));
            panel.Children.Add(line);
        }
        return new Border {Background=Skin.SurfaceRaised,CornerRadius=new CornerRadius(7),
            Margin=new Thickness(0,0,0,6),Padding=new Thickness(14,9,14,10),Child=panel};
    }

    private static FrameworkElement ContributionChart(CombatCredit[] credits,int local,bool duos,
        Func<string,string> name,Action<Panel,string> thumb)
    {
        var panel=new StackPanel {Margin=new Thickness(0,10,0,0)};
        if(credits.Length==0) {
            panel.Children.Add(Metric("缺少可归因的战斗事件，无法评选关键随从。",12,Skin.Muted));
            return panel;
        }
        foreach(var team in credits.GroupBy(x=>x.Seat).OrderByDescending(g=>g.Key==local)) {
            if(duos)panel.Children.Add(Metric(team.Key==local?"本人":team.Key>0?"队友":"席位未知",14,Skin.Text));
            var highlights=new Dictionary<CombatCredit,List<(string Text,Brush Ink)>>();
            void Lead(Func<CombatCredit,long> metric,Brush ink,Func<CombatCredit,string> describe) {
                long max=team.Max(metric);
                if(max<=0)return;
                foreach(var c in team.Where(c=>metric(c)==max)) {
                    if(!highlights.TryGetValue(c,out var list)) highlights[c]=list=new();
                    list.Add((describe(c),ink));
                }
            }
            long damage=team.Sum(c=>c.Damage);
            Lead(c=>c.Damage,Skin.Loss,c=>$"有效伤害 {c.Damage:N0}  ·  占 {c.Damage/(double)damage:P0}");
            Lead(c=>c.Kills,Skin.Accent,c=>$"消灭 {c.Kills} 个");
            Lead(c=>c.BeforeSwing,Skin.Accent,c=>$"{c.BeforeSwing} 个敌人未出手即阵亡");
            Lead(c=>c.Targeted,Skin.Text,c=>$"承接 {c.Targeted} 次攻击");
            Lead(c=>c.ShieldsSpent,Skin.Gain,c=>$"圣盾抵挡 {c.ShieldsSpent} 次");
            Lead(c=>c.ShieldsBroken,Skin.Accent,c=>$"打破 {c.ShieldsBroken} 个圣盾");
            Lead(c=>c.Gain,Skin.Gain,c=>$"施加 +{c.Attack:N0} / +{c.Health:N0}");
            foreach(var source in team.Where(c=>c.SummonDamage>0)) {
                if(!highlights.TryGetValue(source,out var list)) highlights[source]=list=new();
                string label=source.Descendants>source.Summons?$"连锁召唤 {source.Descendants} 个":source.SameCardReturn?"同名衍生":$"召唤 {source.Summons} 个";
                list.Add(($"{label}  ·  造成 {source.SummonDamage:N0} 伤害"+
                    (source.SummonKills>0?$"，消灭 {source.SummonKills} 个":""),Skin.Gain));
            }
            foreach(var (unit,details) in highlights) {
                var row=InsightRow(-40,1,1.8);
                var art=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                thumb(art,unit.Card); PutInsight(row,0,art);
                var title=Metric((unit.Slot>0?$"{unit.Slot} 号  ":"召唤  ")+name(unit.Card),13,Skin.Text);
                title.Margin=new Thickness(0,0,8,0); PutInsight(row,1,title);
                var list=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};
                foreach(var (text,brush) in details) {
                    var value=Metric(text,12,brush);
                    value.Margin=new Thickness(0,2,14,2); list.Children.Add(value);
                }
                PutInsight(row,2,list);
                panel.Children.Add(new Border {Child=row,Background=Skin.SurfaceRaised,CornerRadius=new CornerRadius(6),
                    Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,3,0,3)});
            }
        }
        panel.Children.Add(new TextBlock {Text="展示各项领先随从与召唤战果。占比按该玩家可归因的有效伤害计算；召唤物战果不重复计入。旧记录可能缺少来源。",
            Foreground=Skin.Muted,FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)});
        return panel;
    }

    private static FrameworkElement FactorChart(CombatNative.Trial input,CombatEstimate odds,
        List<(int Slot,double Delta)> effects,bool mate,Func<string,string> name,Action<Panel,string> thumb)
    {
        var panel=new StackPanel {Margin=new Thickness(0,6,0,8)};
        if(effects.Count==0)return Metric("缺少有效的随从对照样本",12,Skin.Muted);
        double zero=Math.Max(0,-effects.Min(e=>e.Delta));
        double span=Math.Max(2,zero+Math.Max(0,effects.Max(e=>e.Delta)));
        double baseline=100d*odds.Wins/odds.Samples;
        Grid Row()=>InsightRow(-29,-34,1.1,1.7,-70,-86);
        var header=Row(); header.Height=28;
        var title=Metric(mate?"效果模拟 · 队友首发":"效果模拟 · 我方首发",14,Skin.Text);
        Grid.SetColumnSpan(title,3); PutInsight(header,0,title);
        PutInsight(header,3,Metric("模拟差值 · 百分点",11,Skin.Muted));
        PutInsight(header,4,Metric("胜率差",11,Skin.Muted,true));
        PutInsight(header,5,Metric("无效果胜率",11,Skin.Muted,true));
        panel.Children.Add(header);
        foreach(var (slot,delta) in effects) {
            var m=input.Ours.Minions[slot];
            var row=Row(); row.Height=35;
            var color=Math.Abs(delta)<2?Skin.Muted:delta>0?Skin.Gain:Skin.Loss;
            PutInsight(row,0,Metric($" {slot+1}",13,Skin.Muted));
            var icon=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            thumb(icon,m.Card); PutInsight(row,1,icon);
            var label=Metric((m.Golden?"金色·":"")+name(m.Card),12,m.Golden?Skin.Accent:Skin.Text);
            label.Margin=new Thickness(0,0,8,0); PutInsight(row,2,label);
            var bar=RangeBar(zero+Math.Min(0,delta),zero+Math.Max(0,delta),span,color);
            if(zero>0) {
                var axis=InsightRow(zero,span-zero);
                PutInsight(axis,0,new Border {Width=1,Height=16,HorizontalAlignment=HorizontalAlignment.Right,Background=Skin.Muted});
                PutInsight(row,3,axis);
            }
            PutInsight(row,3,bar);
            PutInsight(row,4,Metric($"{delta:+0.00;-0.00;0.00}",14,color,true));
            PutInsight(row,5,Metric($"{baseline-delta:0.00}%",13,Skin.Text,true));
            panel.Children.Add(row);
        }
        panel.Children.Add(new TextBlock {Text="只关闭单张效果和关键词，保留身材与站位。模拟差值不代表实战表现，灰色差异可能来自抽样波动，各项不可相加。"+
            (effects.Count<input.Ours.Minions.Count?" 部分随从样本不足，已跳过。":""),TextWrapping=TextWrapping.Wrap,
            Margin=new Thickness(0,6,0,0),Foreground=Skin.Muted,FontSize=11});
        return panel;
    }
}
