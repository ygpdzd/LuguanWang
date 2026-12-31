using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LuguanWang.Data;
using LuguanWang.Game;
using LuguanWang.Ui.Codex;

namespace LuguanWang.Ui.Match;

internal sealed partial class WatchPanel
{
    internal CardStore Cards;
    internal Func<Card,double,Brush,ArtThumb> Portrait;
    private WatchFrame _remote,_local;
    private bool _sharing,_pauseDue,_behind,_waitForHero;
    private long _nextFrame,_expiry,_rejoinUntil,_behindSince;
    private MatchState _rejoin;
    private string _sentFrame,_syncLabel="",_drawnFrame;

    private void ArmRejoin()
    {
        if(_rejoin!=null){_rejoin=null;Draw();return;}
        if(_sample is not {Spectating:true,WatchedSeat:>0,Turn:>0} m ||
           string.IsNullOrEmpty(m.Players.Find(p=>p.PlayerId==m.WatchedSeat)?.HeroCardId))
        { _waitForHero=true;Draw();return; }
        _waitForHero=false;
        _rejoin=m;_rejoinUntil=Environment.TickCount64+45000;
        Diag.Log.Write($"watch rejoin armed: turn={m.Turn} combat={m.Combat}");
        Draw();
    }
    private bool HoldRejoin(MatchState state)
    {
        if(_rejoin is not {} old)return false;
        if(Environment.TickCount64>=_rejoinUntil || state?.Settlement!=null)
        { _rejoin=null; return false; }
        if(state?.Live!=true)return true;
        if(!state.Spectating){_rejoin=null;return false;}
        if(state.SceneVersion==old.SceneVersion)return false;
        var hero=state.Players.Find(p=>p.PlayerId==state.WatchedSeat)?.HeroCardId;
        if(state.WatchedSeat<=0 || state.Turn<=0 || string.IsNullOrEmpty(hero) ||
           (!string.IsNullOrEmpty(old.WatchedName) && string.IsNullOrEmpty(state.WatchedName)))return true;
        _rejoin=null;
        if(state.WatchedSeat!=old.WatchedSeat || state.Turn<old.Turn || state.Turn>old.Turn+2 ||
            hero!=old.Players.Find(p=>p.PlayerId==old.WatchedSeat)?.HeroCardId ||
            (!string.IsNullOrEmpty(old.WatchedName) && old.WatchedName!=state.WatchedName))return false;
        _scene=state.SceneVersion;
        ClearNotes();_wheel.Cancel();
        Diag.Log.Write($"watch rejoin restored: turn={state.Turn} combat={state.Combat} hostPhase={_remote?.Phase} elapsedMs={Environment.TickCount64-_rejoinUntil+45000}");
        Draw();
        return false;
    }

    private void ToggleSharing()
    {
        _sharing=!_sharing;
        _pauseDue=!_sharing;_sentFrame=null;_nextFrame=0;
        Draw();
    }
    private void SyncTick(MatchState state,bool changed,long now)
    {
        if(changed)_local=WatchFrame.Capture(state,Cards);
        if(!_watch)
        {
            if(_queuedMark!=null || (!_sharing && !_pauseDue) || _peers.Count<2 || _sending || now-_last<500)return;
            string wire=_sharing && _beforeReconnect==null && _local!=null?_local.Wire:WatchFrame.Pause;
            if(wire==_sentFrame && now<_nextFrame)return;
            _sentFrame=wire;_nextFrame=now+3000;_pauseDue=false;
            Send(wire);
            return;
        }
        if(_expiry!=0 && now>=_expiry)
        {
            _expiry=0;_remote=null;
            UpdateSync(now);
        }
        else if(changed)UpdateSync(now);
    }
    private void UpdateSync(long now)
    {
        bool behind=false;
        string label="";
        if(_remote==null)label=_expiry>now?"房主重连或已暂停共享":"";
        else if(_local==null)label="等待本地画面";
        else if(_remote.Seat!=_local.Seat)label="观战座位不匹配";
        else if(_remote.Phase>_local.Phase)
        {
            behind=true;
            label=$"画面落后 · 房主第 {_remote.Turn} 回合"+(_remote.Combat?"战斗":"准备");
        }
        else if(_remote.Phase<_local.Phase)label="等待房主更新";
        else if(!_remote.Combat && _remote.Revision!=_local.Revision)
        {behind=true;label="局面有差异 · 房主视角";}
        else label="双方阶段一致";
        string draw=behind?_remote.Wire:null;
        if(label==_syncLabel && draw==_drawnFrame)return;
        if(behind!=_behind)
        {
            if(behind)_behindSince=now;
            Diag.Log.Write($"watch sync: local={_local?.Phase} host={_remote?.Phase} mismatch={behind} durationMs={(behind?0:now-_behindSince)}");
            if(behind)_expanded=true;
            _wheel.Cancel();ClearNotes();
        }
        _behind=behind;_syncLabel=label;_drawnFrame=draw;
        Draw();
    }
    private void DrawSync(StackPanel col)
    {
        if(!_watch)
        {
            col.Children.Add(Chip(_sharing?"停止共享局面":"共享局面给房内所有人",ToggleSharing,Skin.Accent));
            col.Children.Add(Skin.Label("仅本局 · 回合、金币、等级、商店和战队",11,Skin.Muted));
            return;
        }
        if(_syncLabel!="")col.Children.Add(Skin.Label(_syncLabel,12,_behind?Skin.Accent:Skin.Muted));
        if(_behind && _remote is {} frame && !frame.Combat)
        {
            col.Children.Add(Skin.Label($"酒馆 {frame.Tier} 级    金币 {frame.Gold}",12,Skin.Text));
            void CardsRow(string label,int start,int count)
            {
                if(count==0)return;
                var row=Row(Skin.Label(label,11,Skin.Muted));
                for(int i=start;i<start+count;i++)
                {
                    int index=i;
                    var card=Cards?.All.FirstOrDefault(c=>c.Id==frame.CardAt(index) && c.Id>0);
                    var tile=new Border{Width=33,Height=35,Margin=new Thickness(1),Background=Skin.SurfaceRaised};
                    if(card!=null && Portrait!=null)
                    {
                        var art=Portrait(card,32,frame.Golden(index)?Brushes.Gold:null);
                        art.Loaded+=(_,_)=>art.Load();art.Unloaded+=(_,_)=>art.Unload();
                        tile.Child=art;
                    }
                    else tile.Child=Skin.Label("?",15,Skin.Muted);
                    tile.MouseRightButtonUp+=(_,e)=>{
                        e.Handled=true;
                        if(!_behind || _remote?.Revision!=frame.Revision || _expiry<=Environment.TickCount64)return;
                        Send(WatchTarget.Prefix+(index<frame.Shop?"购买":"注意")+"|"+frame.Reference(index));
                    };
                    row.Children.Add(tile);
                }
                col.Children.Add(row);
            }
            CardsRow("商店",0,frame.Shop);CardsRow("战队",frame.Shop,frame.Board);
        }
        col.Children.Add(Chip(_rejoin==null?"准备重进 · 保留房间 45 秒":"取消重进",ArmRejoin));
        if(_waitForHero)col.Children.Add(Skin.Label("正在识别好友英雄，请稍后重试",11,Skin.Accent));
        if(_rejoin!=null)col.Children.Add(Skin.Label("在炉石中退出观战，再观战同一好友",11,Skin.Accent));
    }

    private static void CheckSyncForTest()
    {
        var store=new CardStore();
        store.ReplaceCards(new[]{new Card{Id=123456,ExternalId="TEST",Name="测试"}});
        var host=new MatchState{Live=true,Turn=7,LocalPlayerId=1,Tier=3,Gold=8,RecruitBoard=new()};
        for(int i=1;i<=8;i++)
        {
            host.ShopOffers.Add((i,"TEST",true));host.ShopEntities[i]=100+i;
            if(i<=7)host.RecruitBoard.Add(new MinionInfo{Position=i,EntityId=200+i,CardId="TEST",Golden=i==7});
        }
        var frame=WatchFrame.Capture(host,store);
        var parsed=WatchFrame.Parse(frame.Wire);
        if(frame.Wire.Length!=80 || parsed?.Board!=7 || parsed.Shop!=8 || parsed.CardAt(14)!=123456 ||
           !parsed.Golden(14) || parsed.Gold!=8 || parsed.Tier!=3 || WatchFrame.Parse(frame.Wire[..^2])!=null)
            throw new Exception("watch full frame");
        string mark=parsed.Reference(0);
        if(frame.Resolve(mark)!=frame.Keys[0])throw new Exception("watch remote mark");
        host.ShopEntities[1]=888;
        if(WatchFrame.Capture(host,store).Resolve(mark)!=null)throw new Exception("watch old shop mark");
        using var viewer=new WatchPanel{Cards=store};
        MatchState View(int turn,int scene)
        {
            var m=new MatchState{Live=true,Spectating=true,WatchedSeat=1,WatchedName="A",Turn=turn,SceneVersion=scene,Combat=true};
            m.Players.Add(new PlayerInfo{PlayerId=1,HeroCardId="H"});
            return m;
        }
        viewer.Update(View(6,1));
        viewer._sample=View(6,1);
        viewer._socket=new System.Net.WebSockets.ClientWebSocket();
        viewer._peers["h"]=new Peer("h","host",0,true);
        viewer._local=WatchFrame.Capture(viewer._sample,store);
        viewer.Receive(System.Text.Json.JsonSerializer.SerializeToElement(new{type="note",id="h",text=frame.Wire,x=.5,y=.5}));
        if(!viewer._behind || !viewer._expanded || viewer._feed.Children.Count!=0)throw new Exception("watch phase lag");
        viewer.ArmRejoin();viewer.Update(null);viewer.Update(View(7,2));
        if(viewer._scene!=2 || viewer._socket==null || viewer._rejoin!=null)throw new Exception("watch viewer rejoin");
        host.ShopEntities[1]=101;
        viewer.SyncTick(host,true,Environment.TickCount64);
        if(viewer._behind)throw new Exception("watch caught up");
        viewer.SyncTick(host,true,viewer._expiry+1);
        if(viewer._remote!=null || viewer._behind)throw new Exception("watch expiry");
    }
}
