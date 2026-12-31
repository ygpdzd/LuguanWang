using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using LuguanWang.Data;
using LuguanWang.Game;
using LuguanWang.Interop;

namespace LuguanWang.Ui.Match;

internal sealed class RecruitShortcuts
{
    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Native.POINT p);
    private static bool Down(int vk) => vk != 0 && TrackingTargets.GetAsyncKeyState(vk)<0;
    private bool _armed;
    private enum Step { Idle, Verify, Grabbed, Moved, Released }
    private Step _step;
    private WatchTarget _source;
    private int _action;
    private IntPtr _game;
    private long _started, _changed;
    private string _lastKey;
    private long _lastAt;

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X,Y;
        public uint Data,Flags,Time;
        public UIntPtr Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public MouseInput Mouse; }
    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count,ref Input input,int size);
    private static bool Left(bool down)
    {
        var input=new Input { Mouse=new MouseInput { Flags=down ? 2u : 4u } };
        return SendInput(1,ref input,Marshal.SizeOf<Input>())==1;
    }
    private int _held, _turn, _handle;
    private Native.POINT _from, _to, _origin;
    private Native.RECT _rect;

    internal static bool Ready(MatchState state) => state is
        { Live:true, Combat:false, Spectating:false, AlternateShop:false, Settlement:null,
          LocalPlayerId:>0, Turn:>0, GameHandle:not 0 };

    internal static string HoverCard(MatchState state, Size size, Point point)
    {
        if (!Ready(state)) return null;
        var hits=WatchTarget.Layout(state,size).Where(t=>t.Hit(point)).ToArray();
        return hits.Length==1 && hits[0].MinionId is string id ? CombatLog.PrintedId(id) : null;
    }

    private static WatchTarget Source(MatchState state,Size size,Point cursor)
    {
        if (!Ready(state)) return null;
        var matches=WatchTarget.Layout(state,size)
            .Where(t=>t.Suggestion is "购买" or "注意" && t.Hit(cursor)).ToArray();
        return matches.Length==1 ? matches[0] : null;
    }

    private static Point? Destination(MatchState state,Size size,Point cursor,WatchTarget source,int action)
    {
        if (source==null || !Ready(state) || !source.Hit(cursor)) return null;
        if (action==4 && source.Suggestion=="购买" && state.Hand.Count>=10) return null;
        if (!(action==4 && source.Suggestion=="购买" || action==5 && source.Suggestion=="注意")) return null;
        var now=Source(state,size,cursor);
        if (now?.Key!=source.Key || now.Center!=source.Center) return null;
        double scale=ShopGlowWindow.BoardScale(size.Width,size.Height);
        return new Point(size.Width/2,size.Height/2+(action==4 ? 300 : -333)*scale);
    }

    internal void Cancel()
    {
        _armed=false;
        _held=0;
        if(_step is Step.Grabbed or Step.Moved && !Left(false)) return;
        _step=Step.Idle;
        _source=null;
    }

    private static bool Near(Native.POINT a,Native.POINT b) =>
        Math.Abs(a.X-b.X)<=10 && Math.Abs(a.Y-b.Y)<=10;

    private void BeginTrade(IntPtr game,MatchState state,int action,Native.POINT cursor,
        Native.POINT origin,Native.RECT rect)
    {
        var size=new Size(rect.Right,rect.Bottom);
        var point=new Point(cursor.X-origin.X,cursor.Y-origin.Y);
        var source=Source(state,size,point);
        if(Destination(state,size,point,source,action) is not Point p) return;
        long now=Environment.TickCount64;
        if(source.Key==_lastKey && now-_lastAt<650) return;
        _to=new Native.POINT { X=origin.X+(int)Math.Round(p.X), Y=origin.Y+(int)Math.Round(p.Y) };
        if(WindowFromPoint(_to)!=game) return;
        _game=game; _turn=state.Turn; _handle=state.GameHandle;
        _origin=origin; _rect=rect; _from=cursor; _source=source; _action=action;
        _started=_changed=now;
        _step=Step.Verify;
    }

    private void Advance(IntPtr game,MatchState state)
    {
        long now=Environment.TickCount64;
        var origin=new Native.POINT();
        if(game!=_game || _turn!=state.Turn || _handle!=state.GameHandle || now-_started>550 ||
           !Native.GetCursorPos(out var cursor) || WindowFromPoint(cursor)!=game ||
           !Native.GetClientRect(game,out var rect) || !Native.ClientToScreen(game,ref origin) ||
           _rect.Right!=rect.Right || _rect.Bottom!=rect.Bottom || origin.X!=_origin.X || origin.Y!=_origin.Y ||
           !Near(cursor,_step is Step.Verify or Step.Grabbed ? _from : _to))
        { Cancel(); return; }

        if(_step==Step.Released)
        {
            if(now-_changed<50) return;
            if(!Down(1) && WindowFromPoint(_from)==game && Native.GetForegroundWindow()==game)
                SetCursorPos(_from.X,_from.Y);
            Cancel();
            return;
        }
        if(_step==Step.Moved)
        {
            if(now-_changed<40) return;
            if(!Left(false)) { Cancel(); return; }
            _lastKey=_source.Key; _lastAt=now;
            _step=Step.Released; _changed=now;
            return;
        }
        var point=new Point(cursor.X-origin.X,cursor.Y-origin.Y);
        if(Destination(state,new Size(rect.Right,rect.Bottom),point,_source,_action)==null ||
           WindowFromPoint(_to)!=game || Native.GetForegroundWindow()!=game)
        { Cancel(); return; }
        if(_step==Step.Verify)
        {
            if(Down(1) || !Left(true)) { Cancel(); return; }
            _step=Step.Grabbed; _changed=now;
            return;
        }
        if(now-_changed<40) return;
        if(!Down(1) || !SetCursorPos(_to.X,_to.Y)) { Cancel(); return; }
        _step=Step.Moved; _changed=now;
    }

    internal static void CheckForTest()
    {
        var m=new MatchState { Live=true, LocalPlayerId=2, GameHandle=1, Turn=5,
            RecruitBoard=new(){new(){EntityId=9,CardId="A",Position=1}} };
        m.ShopOffers.Add((1,"SPELL",false));
        m.ShopOffers.Add((2,"B",true));
        m.ShopEntities[1]=10; m.ShopEntities[2]=11;
        var size=new Size(1920,1080);
        string At(int x,int y)=>HoverCard(m,size,new Point(x,y));
        if(At(891,402)!=null || At(1029,402)!="B" || At(960,586)!="A")
            throw new InvalidOperationException("备战快捷键：随从与法术识别异常");
        var shop=new Point(1029,402);
        var board=new Point(960,586);
        var offer=Source(m,size,shop);
        var own=Source(m,size,board);
        if(Destination(m,size,shop,offer,4)!=new Point(960,840) ||
           Destination(m,size,board,own,5)!=new Point(960,207) ||
           Destination(m,size,shop,offer,5)!=null || Destination(m,size,board,own,4)!=null)
            throw new InvalidOperationException("买卖拖动：方向错误");
        m.ShopEntities[2]=12;
        m.RecruitBoard[0].EntityId=13;
        if(Destination(m,size,shop,offer,4)!=null || Destination(m,size,board,own,5)!=null)
            throw new InvalidOperationException("买卖拖动：卡牌已替换");
        using var legacy=System.Text.Json.JsonDocument.Parse("[112,113,116,117]");
        if(!CodexSettings.TryRecruitBindings(legacy.RootElement,out var migrated) ||
           !migrated.SequenceEqual(new[]{112,113,116,120,121,122}))
            throw new InvalidOperationException("快捷键旧版迁移失败");
        m.ShopEntities.Clear();
        if(At(1029,402)!=null) throw new InvalidOperationException("备战快捷键：刷新中的商店");
        m.Spectating=true;
        if(Ready(m)) throw new InvalidOperationException("备战快捷键：观战");
        m.Spectating=false; m.Combat=true;
        if(Ready(m)) throw new InvalidOperationException("备战快捷键：战斗");
    }

    internal void Poll(IntPtr game, MatchState state)
    {
        if (!CodexSettings.RecruitKeysEnabled || game==IntPtr.Zero || !Ready(state) ||
            Native.GetForegroundWindow()!=game || Native.IsIconic(game) ||
            Down(0x10) || Down(0x11) || Down(0x12) || Down(0x5B) || Down(0x5C) || Down(2) || Down(4) || Down(0x1B) || Down(0x75) || Down(0x76))
        {
            Cancel(); return;
        }
        var keys=CodexSettings.RecruitKeys;
        int action=-1;
        for(int i=0;i<keys.Count;i++)
            if(Down(keys[i]))
            {
                if(action>=0) { Cancel(); return; }
                action=i;
            }
        if(_step!=Step.Idle)
        {
            if(action>=0 && action!=_action) { Cancel(); return; }
            Advance(game,state);
            return;
        }
        if (_held==0 && action<0) { _armed=!Down(1); return; }
        if (_held==0 && !_armed) return;
        _armed=false;
        var origin=new Native.POINT();
        if(!Native.GetCursorPos(out var cursor) || WindowFromPoint(cursor)!=game ||
           !Native.GetClientRect(game,out var rect) || !Native.ClientToScreen(game,ref origin) ||
           cursor.X<origin.X || cursor.Y<origin.Y || cursor.X>=origin.X+rect.Right || cursor.Y>=origin.Y+rect.Bottom)
        { _held=0; return; }
        if(_held!=0)
        {
            // Never pull the pointer back after a manual move, drag, scene or window change.
            if(_turn!=state.Turn || _handle!=state.GameHandle || _origin.X!=origin.X || _origin.Y!=origin.Y ||
               _rect.Right!=rect.Right || _rect.Bottom!=rect.Bottom ||
               Math.Abs(cursor.X-_to.X)>12 || Math.Abs(cursor.Y-_to.Y)>12 ||
               (action>=0 && keys[action]!=_held))
            { _held=0; return; }
            if(action<0)
            {
                _held=0;
                if(!Down(1) && WindowFromPoint(_from)==game && Native.GetForegroundWindow()==game)
                    SetCursorPos(_from.X,_from.Y);
            }
            return;
        }
        if(Down(1)) return;
        var size=new Size(rect.Right,rect.Bottom);
        if(action is 4 or 5)
        {
            BeginTrade(game,state,action,cursor,origin,rect);
            return;
        }
        if(action==3)
        {
            var id=HoverCard(state,size,new Point(cursor.X-origin.X,cursor.Y-origin.Y));
            if(!string.IsNullOrEmpty(id)) CodexSettings.ToggleTracking(id);
            return;
        }
        var target=WatchTarget.Layout(state,size).FirstOrDefault(t=>t.Suggestion==CodexSettings.RecruitActions[action]);
        if(target==null) return;
        _to=new Native.POINT { X=origin.X+(int)Math.Round(target.Center.X), Y=origin.Y+(int)Math.Round(target.Center.Y) };
        if(WindowFromPoint(_to)!=game || Native.GetForegroundWindow()!=game || Down(1) || !SetCursorPos(_to.X,_to.Y)) return;
        _from=cursor; _origin=origin; _rect=rect;
        _turn=state.Turn; _handle=state.GameHandle; _held=keys[action];
    }
}
