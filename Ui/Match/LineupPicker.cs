using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Data;
using LuguanWang.Game;
using LuguanWang.Ui.Codex;

namespace LuguanWang.Ui.Match;

internal sealed partial class MatchHud
{
    private sealed record Rank(string Kind, string Label, bool Duos, int Samples);
    private sealed record Pick(MinionBuild Build, string Source);
    private static readonly HttpClient Rankings = new() { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 2_000_000 };
    private Rank[] _ranks = [];
    private List<HistoryScoreboard.Result> _past = [];
    private bool _picker, _mine, _loadingRanks;
    private DateTime _nextRanks;
    private int _pageIndex;

    private void Picker(bool open, bool mine = false)
    {
        _picker = open;
        _mine = mine;
        _pageIndex = 0;
        _trackingKey = null;
        RefreshTracking();
        if (open && !mine && !_loadingRanks && DateTime.UtcNow >= _nextRanks) LoadRanks();
    }

    private async void LoadRanks()
    {
        _loadingRanks = true;
        try
        {
            var url = "https://luguanwang.ygpdzd.workers.dev/api/rankings";
            var request = Rankings.GetFromJsonAsync<Rank[]>(url);
            var directory = RecordPaths.Games;
            try { _past = await Task.Run(() => HistoryScoreboard.History(directory)); }
            catch (Exception e) { Diag.Log.Write("lineup history: " + e.Message); }
            if (!_disposed && _picker && !_mine) { _trackingKey = null; RefreshTracking(); }
            _ranks = await request ?? [];
            _nextRanks = DateTime.UtcNow.AddMinutes(10);
        }
        catch (Exception e)
        {
            _nextRanks = DateTime.UtcNow.AddSeconds(30);
            Diag.Log.Write("lineup rankings: " + e.Message);
        }
        finally
        {
            _loadingRanks = false;
            if (!_disposed && _picker && !_mine) { _trackingKey = null; RefreshTracking(); }
        }
    }

    private List<Pick> Suggestions(MatchState match)
    {
        bool live = match?.Live == true;
        bool Fits(string id)
        {
            var c = _store.ByExternalId(id);
            return c is { IsShopMinion:true, Timewarped:false, Tier: >=1 and <=6 } &&
                (!live || (!(match.Duos ? c.SolosOnly : c.DuosOnly) &&
                (match.Available.Count == 0 || c.HasNoTribe || c.IsEveryTribe || match.Available.Any(c.IsTribe))));
        }
        string Name(List<string> ids)
        {
            var cards = ids.Select(_store.ByExternalId).ToList();
            var tribe = Tribes.Keys.Where(t => !live || match.Available.Count == 0 || match.Available.Contains(t))
                .Select(t => (Key:t, Count:cards.Count(c => !c.IsEveryTribe && c.IsTribe(t))))
                .OrderByDescending(t => t.Count).FirstOrDefault();
            return ids.Count == 2 ? string.Join(" · ",cards.Select(c=>c.Name)) :
                (tribe.Count >= 2 ? Tribes.Name(tribe.Key) : "混合") + " · " + cards.OrderByDescending(c=>c.Tier).First().Name;
        }
        var picks = new List<Pick>();
        var seen = new HashSet<string>();
        void Add(List<string> ids, string source)
        {
            if (ids.Count is <2 or >7 || !ids.All(Fits) || !seen.Add(string.Join(",", ids.OrderBy(x=>x)))) return;
            picks.Add(new(new MinionBuild { Name=Name(ids), Cards=ids },source));
        }
        var local = _past.Where(g => !g.UnknownOwner && (!live || match.Duos == g.Duos) && g.Place > 0)
            .Take(100).Select(g => (g.Place, Cards:g.Board.OrderBy(m=>m.Position)
                .Where(m=>!string.IsNullOrEmpty(m.CardId)).Select(m=>CombatLog.PrintedId(m.CardId)).Where(Fits).ToList(),
                Total:g.Board.Count)).Where(x=>x.Cards.Count is >= 3 and <= 7).ToList();
        foreach (var r in _ranks.Where(r => r is { Kind:"board" or "pair", Samples:>=2, Label:{Length:>0} } &&
            (!live || r.Duos == match.Duos)).OrderByDescending(r=>r.Kind=="board").ThenByDescending(r=>r.Samples))
        {
            var ids = r.Label.Split(',').ToList();
            if (!ids.All(Fits)) continue;
            if (r.Kind == "pair")
            {
                var example = local.Where(x=>ids.All(x.Cards.Contains)).OrderByDescending(x=>x.Cards.Count).ThenBy(x=>x.Place).FirstOrDefault();
                if (example.Cards != null) Add(example.Cards, $"热门 {r.Samples} 局 · 本机");
                else Add(ids, $"社区核心 · {r.Samples} 局");
            }
            else Add(ids,$"社区阵容 · {r.Samples} 局");
        }
        var freq = local.SelectMany(x=>x.Cards.Distinct()).GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count());
        foreach (var x in local.OrderByDescending(x=>x.Cards.Count).ThenByDescending(x=>x.Cards.Average(id=>freq[id])).ThenBy(x=>x.Place))
            Add(x.Cards, $"本机 #{x.Place}" + (x.Cards.Count == x.Total ? "" : " · 部分"));
        // Keep the highest ranked example of each core ahead of its variants.
        var names = new HashSet<string>();
        return picks.OrderBy(p => !names.Add(p.Build.Name)).ToList();
    }

    private void Choose(MinionBuild b)
    {
        var existing = b.Id ?? BuildLibrary.All().FirstOrDefault(x => x.GoldenMask == b.GoldenMask && x.Cards.SequenceEqual(b.Cards))?.Id;
        _picker = false;
        _foldBuild = false;
        if (existing != null) BuildLibrary.SetActive(existing,true);
        else if (!BuildLibrary.Add(b.Name,b.Cards,3,"",b.GoldenMask,true))
        {
            Picker(true);
            _tray?.ShowBalloonTip(3000,"阵容未保存","无法写入本地阵容库",System.Windows.Forms.ToolTipIcon.Warning);
        }
    }

    private ArtThumb LineupPortrait(Card card, double size, Brush highlight)
    {
        return new ArtThumb(card, _art, size)
        {
            CornerRadius = new CornerRadius(8),
            Clip = new RectangleGeometry(new Rect(0,0,size,size), 8,8),
            BorderBrush = highlight ?? Brushes.Transparent,
            BorderThickness = new Thickness(highlight == null ? 0 : 2)
        };
    }

    private static Border LineupTab(string label, bool active, Action click)
    {
        var tab = Chip(label, click);
        tab.Background = Brushes.Transparent;
        tab.CornerRadius = new CornerRadius(0);
        tab.Padding = new Thickness(7,7,7,8);
        tab.BorderThickness = new Thickness(0,0,0,2);
        tab.BorderBrush = active ? Skin.Accent : Brushes.Transparent;
        var text = (TextBlock)tab.Child;
        text.FontWeight = FontWeights.SemiBold;
        text.FontSize = 13;
        text.Foreground = active ? Skin.Accent : Skin.Muted;
        tab.MouseEnter += (_,_) => text.Foreground = Skin.Text;
        tab.MouseLeave += (_,_) => text.Foreground = active ? Skin.Accent : Skin.Muted;
        return tab;
    }

    private FrameworkElement PickerView(MatchState match, MinionBuild active, bool canSave, out FrameworkElement header)
    {
        var list = _mine ? BuildLibrary.All().OrderByDescending(b=>b.Active).ThenByDescending(b=>b.Rating)
            .Select(b=>new Pick(b,b.Active ? "追踪中" : $"{b.Rating} ★")).ToList() : Suggestions(match);
        var panel = new StackPanel { Width=322, Background=Skin.HudSurface };
        var tools = new StackPanel();
        header = tools;
        var top = new DockPanel();
        top.Children.Add(LineupTab("本局热门", !_mine, ()=>Picker(true)));
        top.Children.Add(LineupTab("我的阵容", _mine, ()=>Picker(true,true)));
        top.Children.Add(new Border());
        tools.Children.Add(top);
        if (!_mine && match?.Available.Count > 0)
        {
            var pool = Skin.Label((match.Duos?"双打    ":"单打    ")+string.Join("  ·  ",match.Available.Select(Tribes.Name)),11,Skin.Muted);
            pool.Margin = new Thickness(7,4,0,0);
            pool.TextTrimming = TextTrimming.CharacterEllipsis;
            tools.Children.Add(pool);
        }
        int size = _rectH is >0 and <800 ? 3 : 4;
        int pages = Math.Max(1,(list.Count+size-1)/size);
        _pageIndex = Math.Clamp(_pageIndex,0,pages-1);
        if (list.Count == 0)
            panel.Children.Add(Skin.Label(_mine ? "暂无保存的阵容" : _loadingRanks ? "读取热门阵容…" : "暂无匹配阵容，可切换到我的阵容",12,Skin.Muted));
        foreach (var pick in list.Skip(_pageIndex*size).Take(size))
        {
            var b = pick.Build;
            bool selected = active != null && active.GoldenMask == b.GoldenMask && b.Cards.SequenceEqual(active.Cards);
            var body = new StackPanel();
            var labels = new DockPanel();
            var source = Skin.Label(selected ? "✓ 追踪中" : pick.Source,11,selected ? Skin.Gain : Skin.Muted);
            DockPanel.SetDock(source,Dock.Right);
            labels.Children.Add(source);
            var title = Skin.Label(b.Name,13,selected ? Skin.Gain : Skin.Text);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0,0,6,0);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            labels.Children.Add(title);
            body.Children.Add(labels);
            var icons = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,6,0,0) };
            for (int i=0;i<b.Cards.Count;i++)
            {
                var card = _store.ByExternalId(b.Cards[i]);
                if (card == null) { icons.Children.Add(Skin.Label(" ? ",12,Skin.Muted)); continue; }
                var art = LineupPortrait(card,41,b.Gold(i)?Skin.Accent:null);
                if (i > 0) art.Margin = new Thickness(4,0,0,0);
                _pickerArt.Add(art);
                art.Loaded += (_,_)=>art.Load();
                icons.Children.Add(art);
            }
            body.Children.Add(icons);
            var normal = selected ? Skin.Alpha(Skin.Gold,0x18) : Brushes.Transparent;
            var row = new Border { Child=body, Cursor=Cursors.Hand, Background=normal, CornerRadius=new CornerRadius(9),
                Padding=new Thickness(5,7,5,8) };
            row.MouseEnter += (_,_)=> { row.Background=Skin.SurfaceRaised; if (!selected) { source.Text="追踪  ›"; source.Foreground=Skin.Accent; } };
            row.MouseLeave += (_,_)=> { row.Background=normal; if (!selected) { source.Text=pick.Source; source.Foreground=Skin.Muted; } };
            row.MouseLeftButtonUp += (_,e)=> { e.Handled=true; Choose(b); };
            panel.Children.Add(row);
            panel.Children.Add(new Border { Height=1, Background=Skin.LineSoft, Margin=new Thickness(6,0,6,0) });
        }
        var foot = new WrapPanel { Margin=new Thickness(5,6,0,0) };
        void Page(int step) { _pageIndex+=step; _trackingKey=null; RefreshTracking(); }
        if (pages>1)
        {
            Border Arrow(string label, int step)
            {
                bool enabled = _pageIndex+step >= 0 && _pageIndex+step < pages;
                var arrow = Chip(label, enabled ? ()=>Page(step) : null);
                arrow.Opacity = enabled ? 1 : .3;
                arrow.Margin = new Thickness(0);
                return arrow;
            }
            foot.Children.Add(Arrow("‹",-1));
            var counter = Skin.Label($"{_pageIndex+1} / {pages}",12,Skin.Text);
            counter.VerticalAlignment = VerticalAlignment.Center;
            counter.Margin = new Thickness(9,0,9,0);
            foot.Children.Add(counter);
            foot.Children.Add(Arrow("›",1));
            foot.Children.Add(new Border { Width=10 });
            panel.MouseWheel += (_,e) => {
                int step = e.Delta > 0 ? -1 : 1;
                if (_pageIndex+step >= 0 && _pageIndex+step < pages) Page(step);
                e.Handled = true;
            };
        }
        if (canSave) foot.Children.Add(Chip("存为目标",()=>{ _picker=false; TrackCurrentBoard(); RefreshTracking(); }));
        if (active!=null) foot.Children.Add(Chip("停止追踪",()=>{ _picker=false; BuildLibrary.SetActive(active.Id,false); }));
        panel.Children.Add(foot);
        return panel;
    }
}
