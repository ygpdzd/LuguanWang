using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LuguanWang.Data;
using LuguanWang.Game;
using LuguanWang.Interop;

namespace LuguanWang.Ui.Match;

// Keep the identity separate from the printed card: two copies may exchange slots.
internal readonly record struct TrackingSlot(int Game,int Scene,int Turn,bool Combat,int Owner,
    bool Lower,int Count,int Pos,int Entity,string Card)
{
    internal static IEnumerable<TrackingSlot> Shop(MatchState m)
    {
        if(m.Combat || m.AlternateShop || m.ShopOffers.Count is <1 or >8 ||
           m.ShopEntities.Count!=m.ShopOffers.Count) yield break;
        var row=m.ShopOffers.OrderBy(x=>x.Position).ToArray();
        if(row.Where((x,i)=>x.Position!=i+1 || string.IsNullOrEmpty(x.CardId) ||
            m.ShopEntities.GetValueOrDefault(x.Position)<=0).Any() ||
            m.ShopEntities.Values.Distinct().Count()!=row.Length) yield break;
        foreach(var c in row)
            if(c.Minion) yield return new(m.GameHandle,m.SceneVersion,m.Turn,false,m.LocalPlayerId,
                false,row.Length,c.Position,m.ShopEntities[c.Position],CombatLog.PrintedId(c.CardId));
    }

    internal static void CheckForTest()
    {
        var m=new MatchState { Live=true,LocalPlayerId=1,GameHandle=42,Turn=6,
            RecruitBoard=new(){new(){Position=1,CardId="B_G",EntityId=19}} };
        m.ShopOffers.Add((2,"A",true)); m.ShopOffers.Add((1,"SPELL",false));
        m.ShopEntities[1]=10; m.ShopEntities[2]=11;
        var old=Shop(m).Single();
        if(old.Pos!=2 || old.Count!=2 || Visible(m).Single(t=>t.Lower).Card!="B")
            throw new InvalidOperationException("追踪：法术占位或金色牌归一化错误");
        m.ShopEntities[2]=12;
        if(Visible(m).Contains(old)) throw new InvalidOperationException("追踪：同名换牌未取消");
        m.ShopEntities[2]=10;
        if(Shop(m).Any()) throw new InvalidOperationException("追踪：重复实体");
        m.ShopEntities[2]=11;
        m.ShopOffers[0]=(1,"A",true);
        if(Shop(m).Any()) throw new InvalidOperationException("追踪：重复卡位");
        m.Combat=true;
        m.CurrentFightBoards[2]=new(){new(){Position=1,CardId="A",EntityId=11}};
        if(Visible(m).Single().Owner!=2 || Visible(m).Contains(old))
            throw new InvalidOperationException("追踪：战斗与商店混淆");
    }

    internal static List<TrackingSlot> Visible(MatchState m)
    {
        var slots=new List<TrackingSlot>();
        void Board(int owner,List<MinionInfo> board)
        {
            if(board is not {Count:>0 and <=7} || board.Any(c=>c.EntityId<=0 || string.IsNullOrEmpty(c.CardId)) ||
               board.Select(c=>c.EntityId).Distinct().Count()!=board.Count ||
               board.OrderBy(c=>c.Position).Where((c,i)=>c.Position!=i+1).Any()) return;
            foreach(var c in board) slots.Add(new(m.GameHandle,m.SceneVersion,m.Turn,m.Combat,owner,
                owner==m.LocalPlayerId,board.Count,c.Position,c.EntityId,CombatLog.PrintedId(c.CardId)));
        }
        if(!m.Combat)
        {
            slots.AddRange(Shop(m));
            Board(m.LocalPlayerId,m.RecruitBoard);
        }
        else
        {
            Board(m.LocalPlayerId,m.CurrentFightBoards.GetValueOrDefault(m.LocalPlayerId));
            var enemies=m.CurrentFightBoards.Where(p=>p.Key!=m.LocalPlayerId && p.Value is { Count:>0 }).ToArray();
            if(enemies.Length==1) Board(enemies[0].Key,enemies[0].Value);
        }
        return slots;
    }
}

internal sealed class TrackingTargets : Window
{
    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);
    internal static bool Active => CodexSettings.TrackModifier != 0 &&
        ((GetAsyncKeyState(0x12)<0 ? 1 : 0) | (GetAsyncKeyState(0x11)<0 ? 2 : 0) |
         (GetAsyncKeyState(0x10)<0 ? 4 : 0)) == CodexSettings.TrackModifier;
    private readonly Canvas _canvas=new();
    private string _key;
    private (TrackingSlot Slot,long At)? _pending;
    internal bool Pending => _pending.HasValue;

    internal void Poll(MatchState state,MatchWatcher watcher,CardStore store,IntPtr game)
    {
        long now=Environment.TickCount64;
        if(state is not {Live:true,LocalPlayerId:>0,Settlement:null} || now-state.WatchReadStarted>1500)
        {
            _pending=null;
            if(IsVisible) Hide();
            return;
        }
        if(_pending is { } pending)
        {
            if(now-pending.At>1200) _pending=null;
            else if(state.WatchReadStarted>pending.At)
            {
                _pending=null;
                if(TrackingSlot.Visible(state).Contains(pending.Slot))
                    CodexSettings.ToggleTracking(pending.Slot.Card);
            }
            else watcher.RequestFreshSample();
        }
        if(!Active)
        {
            if(IsVisible) Hide();
            return;
        }
        if(now-state.WatchReadStarted>=250) watcher.RequestFreshSample();
        Update(state,store,game);
    }
    internal TrackingTargets()
    {
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Background=Brushes.Transparent;
        ShowInTaskbar=false; ShowActivated=false; Topmost=true; Focusable=false;
        Content=_canvas;
        SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(this).Handle;
            Native.SetExStyle(h,Native.GetExStyle(h)|Native.WS_EX_TOOLWINDOW|Native.WS_EX_NOACTIVATE);
        };
    }
    private void Update(MatchState m, CardStore store, IntPtr game)
    {
        // Align the actual click window to the live client, including on mixed-DPI monitors.
        var origin = new Native.POINT();
        if (!Native.GetClientRect(game, out var rect) || !Native.ClientToScreen(game, ref origin)
            || rect.Right <= 0 || rect.Bottom <= 0 || Native.IsIconic(game))
        {
            if (IsVisible) Hide();
            return;
        }
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (!Native.GetWindowRect(hwnd, out var current) || current.Left != origin.X ||
            current.Top != origin.Y || current.Right != origin.X + rect.Right ||
            current.Bottom != origin.Y + rect.Bottom)
        {
            const uint noZOrder = 0x0004;
            Native.SetWindowPos(hwnd, IntPtr.Zero, origin.X, origin.Y, rect.Right, rect.Bottom,
                Native.SWP_NOACTIVATE | noZOrder);
        }
        var dpi = VisualTreeHelper.GetDpi(_canvas);
        double w = rect.Right / dpi.DpiScaleX, h = rect.Bottom / dpi.DpiScaleY;
        var slots=TrackingSlot.Visible(m);
        string key=$"{w}:{h}:{string.Join(';',slots)}:{string.Join(';',CodexSettings.TrackedMinions)}";
        if(key!=_key)
        {
            _key=key; _canvas.Children.Clear();
            double scale=ShopGlowWindow.BoardScale(w,h);
            foreach(var s in slots)
            {
                if(store.ByExternalId(s.Card) is not { IsMinion:true } card) continue;
                var point=ShopGlowWindow.Slot(w,h,s.Count,s.Pos,s.Lower);
                bool tracked=CodexSettings.TrackedMinions.Contains(s.Card);
                double width = 118 * scale, height = 150 * scale;
                var b = new Border
                {
                    Width = width, Height = height,
                    CornerRadius = new CornerRadius(width / 2),
                    BorderBrush = tracked ? Skin.Gain : Skin.Accent,
                    BorderThickness = new Thickness(0),
                    Background = Skin.Alpha(Colors.Black, 1),
                    Cursor = Cursors.Hand,
                    Child = new Border
                    {
                        Visibility = Visibility.Hidden,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Background = Skin.HudSurface, CornerRadius = new CornerRadius(5 * scale),
                        Padding = new Thickness(4 * scale, 3 * scale, 4 * scale, 3 * scale),
                        Child = new TextBlock
                        {
                            Text = (tracked ? "✓ " : "＋ ") + card.Name,
                            FontSize = Math.Max(9, 12 * scale),
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            TextAlignment = TextAlignment.Center,
                            Foreground = tracked ? Skin.Gain : Skin.Text
                        }
                    }
                };
                void Highlight(bool hover)
                {
                    b.BorderThickness=new Thickness(hover ? Math.Max(1,2*scale) : 0);
                    ((Border)b.Child).Visibility=hover ? Visibility.Visible : Visibility.Hidden;
                }
                b.MouseEnter+=(_,_)=>Highlight(true);
                b.MouseLeave+=(_,_)=>Highlight(false);
                b.MouseLeftButtonDown+=(_,e)=>{
                    e.Handled=true;
                    if(Active && !Pending) _pending=(s,Environment.TickCount64);
                };
                Canvas.SetLeft(b,point.X-b.Width/2); Canvas.SetTop(b,point.Y-b.Height/2); _canvas.Children.Add(b);
            }
        }
        if(_canvas.Children.Count==0) { if(IsVisible) Hide(); }
        else if(!IsVisible) Show();
    }
}
