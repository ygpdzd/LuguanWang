using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using LuguanWang.Game;

namespace LuguanWang.Ui.Match;

// Room signals and optional live frames are transient.
// This type never receives a recorder, a history file or account credentials.
internal sealed partial class WatchPanel : IDisposable
{
    internal readonly HudBlockWindow Window = new(HudBlockWindow.Seat.TopRight, null, null, bare:true, positionKey:"watch");
    private readonly WatchPins _pins = new();
    private readonly TextBox _alias = Field(""), _code = Field(""), _message = Field("",80);
    private readonly StackPanel _members = new(), _feed = new();
    private readonly TextBlock _status = Skin.Label("",11,Skin.Accent);
    private readonly Dictionary<string,Peer> _peers = new();
    private readonly HashSet<string> _muted = new();
    private static readonly Brush[] Colors = { Brushes.Gold, Brushes.DeepSkyBlue, Brushes.SpringGreen, Brushes.Plum,
        Brushes.Coral, Brushes.Khaki, Brushes.HotPink, Brushes.Turquoise };
    private sealed record Peer(string id,string name,int slot,bool host);
    private ClientWebSocket _socket;
    private bool _watch, _expanded, _all, _sending, _live;
    private string _target, _invite;
    private int _scene,_gameViewerCount;
    private string[] _gameViewerNames=Array.Empty<string>();
    private string _badgeLabel;
    private string EntryLabel=>_watch?(_behind?"看实时":"观战中"):_gameViewerCount>0?"观战 "+_gameViewerCount:"观战";
    private long _last;
    private (string Text,double X,double Y,string Key,long At)? _queuedMark;
    private Rect _bounds;
    private Window _picker;

    private static TextBox Field(string text,int length=16) => new() { Text=text,MaxLength=length, Background=Skin.SurfaceRaised,
        Foreground=Skin.Text, CaretBrush=Skin.Text, BorderThickness=new Thickness(0),Padding=new Thickness(6),
        Margin=new Thickness(0,3,0,3), Cursor=Cursors.IBeam };
    private static Border Chip(string label, Action action, Brush color=null)
    {
        var b=new Border { Background=Skin.SurfaceRaised, CornerRadius=new CornerRadius(6), Padding=new Thickness(7,5,7,5),
            Margin=new Thickness(2), Cursor=Cursors.Hand, Child=Skin.Label(label,12,color??Skin.Text) };
        b.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;action();};
        return b;
    }
    private static StackPanel Row(params UIElement[] children)
    {
        var row=new StackPanel {Orientation=Orientation.Horizontal};
        foreach(var item in children)row.Children.Add(item);
        return row;
    }
    internal WatchPanel()
    {
        Window.ClickAction=()=>{_expanded=!_expanded;Draw();};
        _message.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;SendText();}};
    }
    private MatchState _sample, _beforeReconnect;
    internal Action RefreshTarget;
    private readonly Dictionary<string,(long At,JsonElement Data)> _pending=new();
    private long _resumeUntil;
    private Size _layoutSize;
    internal void BeginReconnect(MatchState state)
    {
        if(_socket==null || _watch || state==null)return;
        _beforeReconnect=state;
        _local=null;_sample=null;_pins.Targets.Clear();
        _resumeUntil=Environment.TickCount64+20000;
        _wheel.Cancel();ClearNotes();
    }
    internal void CancelReconnect()=>_beforeReconnect=null;
    private static bool SamePlayer(MatchState a,MatchState b)
    {
        string hero=a.Players.Find(p=>p.PlayerId==a.LocalPlayerId)?.HeroCardId;
        return !string.IsNullOrEmpty(hero) && a.LocalPlayerId==b.LocalPlayerId &&
            b.Turn>=a.Turn && b.Turn<=a.Turn+1 && b.Settlement==null &&
            b.Players.Find(p=>p.PlayerId==b.LocalPlayerId)?.HeroCardId==hero;
    }
    internal void Update(MatchState state)
    {
        if(HoldRejoin(state))return;
        bool watch=state?.Spectating==true;
        bool live=state?.Live==true && (watch || state.LocalPlayerId>0);
        string target=watch ? state.WatchedName ?? "识别中" : null;
        if(_beforeReconnect is {} previous && Environment.TickCount64<_resumeUntil)
        {
            if(!live && state?.Settlement==null)return;
            if(live && !watch && state.SceneVersion!=_scene && state.Settlement==null &&
                (state.Turn<=0 || string.IsNullOrEmpty(state.Players.Find(p=>p.PlayerId==state.LocalPlayerId)?.HeroCardId)))return;
            if(live && !watch && state.SceneVersion!=_scene && SamePlayer(previous,state))
            {
                _scene=state.SceneVersion;
                _beforeReconnect=null;
            }
        }
        if(!live){if(_live)Leave();_live=false;Window.SetDetails(null);Window.SetBody(null);return;}
        if(!_live || _scene!=state.SceneVersion || _watch!=watch)
        {
            Leave();_watch=watch;_expanded=false;_scene=state.SceneVersion;_live=true;
            _code.Clear();_status.Text="";
        }
        else if(_target==target && _gameViewerCount==state.ViewerCount && _gameViewerNames.SequenceEqual(state.ViewerNames))return;
        _target=target;
        _gameViewerCount=state.ViewerCount;
        _gameViewerNames=state.ViewerNames;
        Draw();
    }

    private readonly SignalWheel _wheel=new();
    private Window _dialog;
    private bool _typing;
    private void Draw()
    {
        if(_members.Parent is Panel parent)parent.Children.Remove(_members);
        if(!Window.HasBody || _badgeLabel!=EntryLabel)
        {
            _badgeLabel=EntryLabel;
            Window.SetBody(MatchHud.FoldedBadge(_badgeLabel,
                "M2,15 Q17,-6 32,15 Q17,36 2,15 Z M22,15 A5,5 0 1 1 12,15 A5,5 0 1 1 22,15 Z"));
        }
        if(!_expanded){Window.SetDetails(null);return;}
        var col=new StackPanel();
        var title=Chip("交流  "+_peers.Values.Count(p=>!p.host),()=>OpenDialog(false),Skin.Accent);
        title.ToolTip="房间管理 · 邀请好友";
        var mute=Chip(_all?"恢复全部":"全部屏蔽",()=>{
            _all=!_all;if(_all)ClearNotes();Draw();
        });
        mute.IsEnabled=_peers.Count>0;
        if(_watch)
        {
            var target=Skin.Label("正在观战 · "+_target,13,Skin.Accent);
            target.MaxWidth=276;target.TextTrimming=TextTrimming.CharacterEllipsis;
            col.Children.Add(target);
        }
        else if(_gameViewerCount>0)
        {
            col.Children.Add(Skin.Label($"炉石观战者  {_gameViewerCount}",12,Skin.Accent));
            var viewers=new StackPanel();
            foreach(string alias in _gameViewerNames)
            {
                var label=Skin.Label(alias,13,Skin.Text);
                label.MaxWidth=250;label.TextTrimming=TextTrimming.CharacterEllipsis;
                viewers.Children.Add(label);
            }
            if(_gameViewerCount>_gameViewerNames.Length)
                viewers.Children.Add(Skin.Label($"昵称待识别 · {_gameViewerCount-_gameViewerNames.Length} 人",11,Skin.Muted));
            col.Children.Add(new ScrollViewer{Content=viewers,MaxHeight=140,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }
        else col.Children.Add(Skin.Label("暂未识别到炉石观战者",12,Skin.Muted));
        if(!_watch)col.Children.Add(Skin.Label("F6 标记 · 按住移动选信号 · F7 表情",11,Skin.Muted));
        if(_peers.Count>0)DrawSync(col);
        if(_members.Children.Count>0)col.Children.Add(Skin.Label("交流房间",11,Skin.Muted));
        col.Children.Add(_members);
        Window.SetDetails(new Border{MinWidth=242,Padding=new Thickness(6,0,6,3),Child=col},Row(title,mute));
    }

    private void OpenDialog(bool typing)
    {
        if(_dialog!=null){_dialog.Activate();return;}
        _typing=typing;
        var w=_dialog=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowInTaskbar=false,Topmost=true,SizeToContent=SizeToContent.WidthAndHeight,
            Background=Skin.Surface,Owner=Window,WindowStartupLocation=WindowStartupLocation.Manual};
        w.Closed+=(_,_)=>{_dialog=null;_typing=false;w.Content=null;};
        w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close();};
        w.SourceInitialized+=(_,_)=>Interop.Native.SetToolWindow(new System.Windows.Interop.WindowInteropHelper(w).Handle);
        DialogBody();
        w.Show();w.Activate();
        if(typing)_message.Focus();else if(_socket==null)_alias.Focus();
    }
    private void DialogBody()
    {
        var w=_dialog;
        if(w==null)return;
        foreach(FrameworkElement item in new FrameworkElement[]{_alias,_code,_message,_status})
            if(item.Parent is Panel p)p.Children.Remove(item);
        var col=new StackPanel{Width=285,Margin=new Thickness(16)};
        var heading=Skin.Label(_typing?"画面批注":_watch?"观战 · "+_target:"观战交流",15,Skin.Accent);
        heading.Width=245;heading.TextTrimming=TextTrimming.CharacterEllipsis;
        col.Children.Add(Row(heading,Chip("×",w.Close)));
        if(_socket==null)
        {
            col.Children.Add(Skin.Label("交流昵称",12));col.Children.Add(_alias);
            if(_watch){col.Children.Add(Skin.Label("好友发来的邀请码",12));col.Children.Add(_code);}
            col.Children.Add(Chip(_watch?"加入交流":"创建本局邀请",Connect));
        }
        else
        {
            if(!_typing && !_watch)col.Children.Add(Chip(_invite+"  ·  复制邀请码",()=>{
                try{Clipboard.SetText(_invite);_status.Text="邀请码已复制";}catch{_status.Text="复制失败，请手动复制";}
            }));
            col.Children.Add(Skin.Label(_watch?"右键标记卡牌或按钮 · 按住拖动选信号":"指向卡牌或按钮按 F6 · 按住移动选信号",12,Skin.Accent));
            col.Children.Add(Skin.Label(_watch?"按住 Alt 移动发信号 · Ctrl 表情 · Alt + T 批注":"按住 F7 移动选表情 · 下方输入批注",12,Skin.Text));
            col.Children.Add(_message);
            col.Children.Add(Row(Chip("发送",SendText),Chip("点选画面批注",()=>{w.Close();Pick();},Skin.Accent)));
            if(!_typing)col.Children.Add(Chip(_watch?"离开":"结束交流",()=>{Leave();Draw();}));
        }
        _status.TextWrapping=TextWrapping.Wrap;
        col.Children.Add(_status);
        w.Content=col;
        col.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        w.Left=_bounds.Left+Math.Max(0,(_bounds.Width-col.DesiredSize.Width)/2);
        w.Top=_bounds.Top+Math.Max(0,(_bounds.Height-col.DesiredSize.Height)/2);
    }
    internal void CollapseFixed()
    {
        _expanded = false;
        Draw();
        Window.SetDetails(null);
    }

    internal void PollKeys(bool active,MatchState state)
    {
        long now=Environment.TickCount64;
        if(_rejoin!=null && now>=_rejoinUntil)
        {
            _rejoin=null;Update(state);
            if(_live)Draw();
        }
        if(_beforeReconnect!=null && Environment.TickCount64>=_resumeUntil)
        {
            _beforeReconnect=null;
            Update(state);
        }
        bool online=_socket?.State==WebSocketState.Open;
        if(!_live){_wheel.Cancel();return;}
        if(!_live || _beforeReconnect!=null || state?.SceneVersion!=_scene || state?.Spectating!=_watch)state=null;
        var size=_bounds.Size;
        bool changed=_sample!=state;
        if(changed || size!=_layoutSize)
        {
            _sample=state;_layoutSize=size;
            _pins.Targets=WatchTarget.Layout(state,size);
            if(_pins.IsVisible)_pins.Place(_bounds,active);
        }
        if(_queuedMark is {} mark)
        {
            if(!online || state==null || now-mark.At>1000 || _behind ||
                (mark.Key!=null && !_pins.Targets.Any(t=>t.Key==mark.Key)))_queuedMark=null;
            else if(!_sending && now-_last>=400)
            {
                _queuedMark=null;
                Send(mark.Text,mark.X,mark.Y);
            }
        }
        if(online)SyncTick(state,changed,now);
        if(_pending.Count>0)
        {
            foreach(var (id,pending) in _pending.ToArray())
            {
                if(state==null || Environment.TickCount64-pending.At>1400){_pending.Remove(id);continue;}
                if(state.WatchReadStarted<pending.At)continue;
                _pending.Remove(id);
                Receive(pending.Data,true);
            }
        }
        _wheel.Poll(active && !Picking && !_behind && state!=null,_watch,_bounds,
            Mark,()=>OpenDialog(online),p=>_pins.Targets.Find(t=>t.Hit(p)));
    }

    private void Mark(string text,double x,double y,WatchTarget target)
    {
        if(target!=null && !_pins.Targets.Any(t=>t.Key==target.Key))return;
        bool online=_socket?.State==WebSocketState.Open;
        // Render the host's own clicks immediately, including during room snapshot sends.
        if(!online || (!_watch && target!=null))
        {
            _pins.Add("local","我",text,Colors[0],x,y,target?.Key);
            _pins.Place(_bounds,!_bounds.IsEmpty && _bounds.Width>0 && _bounds.Height>0);
        }
        if(!online)return;
        string message=target==null ? text : WatchTarget.Prefix+text+"|"+target.Key;
        long now=Environment.TickCount64;
        if(_sending || now-_last<400)_queuedMark=(message,x,y,target?.Key,now);
        else
        {
            _queuedMark=null;
            Send(message,x,y);
        }
    }

    private async void Connect()
    {
        if(_socket!=null)return;
        _wheel.Cancel();
        _pins.Clear("local");
        _sample=null;
        string alias=_alias.Text.Trim();
        if(alias.Length==0){_status.Text="请输入交流昵称";return;}
        _invite=_watch?_code.Text.Trim().ToUpperInvariant():Convert.ToHexString(RandomNumberGenerator.GetBytes(6));
        if(_invite.Length!=12 || !_invite.All(Uri.IsHexDigit)){_status.Text="邀请码为 12 位";return;}
        var socket=_socket=new ClientWebSocket();
        _status.Text="连接中…";
        try
        {
            socket.Options.Proxy=System.Net.Http.HttpClient.DefaultProxy;
            socket.Options.SetRequestHeader("X-Watch-Code",_invite);
            socket.Options.SetRequestHeader("X-Watch-Name",Uri.EscapeDataString(alias));
            socket.Options.SetRequestHeader("X-Watch-Role",_watch?"viewer":"host");
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await socket.ConnectAsync(new Uri("wss://luguanwang.ygpdzd.workers.dev/api/watch"),timeout.Token);
            if(_socket!=socket)return;
            _status.Text="在线 · 名单仅显示加入交流的用户";
            var buf=new byte[8192];
            while(socket.State==WebSocketState.Open)
            {
                int n=0;
                WebSocketReceiveResult part;
                do{
                    part=await socket.ReceiveAsync(new ArraySegment<byte>(buf,n,buf.Length-n),CancellationToken.None);
                    if(part.MessageType==WebSocketMessageType.Close || _socket!=socket)return;
                    n+=part.Count;
                    if(n==buf.Length)return;
                }while(!part.EndOfMessage);
                using var doc=JsonDocument.Parse(buf.AsMemory(0,n));
                Receive(doc.RootElement);
            }
        }
        catch(Exception e) when(e is WebSocketException or OperationCanceledException or ObjectDisposedException or JsonException or ArgumentException)
        { }
        finally
        {
            if(socket==_socket){
                bool retry=_dialog!=null;
                Leave();_status.Text="连接已断开，请检查邀请码或昵称后重试";Draw();
                if(retry && _live)OpenDialog(false);
            }
        }
    }
    private void Receive(JsonElement data,bool verified=false)
    {
        if(data.GetProperty("type").GetString()=="roster")
        {
            var joining=_peers.Count==0;
            _peers.Clear();
            foreach(var peer in data.GetProperty("users").Deserialize<Peer[]>())_peers.Add(peer.id,peer);
            _nextFrame=0;Members();Draw();
            if(joining && _dialog!=null){if(_watch)_dialog.Close();else DialogBody();}
            return;
        }
        if(!_peers.TryGetValue(data.GetProperty("id").GetString(),out var from) || _all || _muted.Contains(from.id))return;
        _pending.Remove(from.id);
        var color=Colors[from.slot];
        string message=data.GetProperty("text").GetString(),key=null;
        if(message.StartsWith(WatchFrame.Prefix,StringComparison.Ordinal))
        {
            if(!from.host || !_watch)return;
            var frame=WatchFrame.Parse(message);
            if(frame==null && message!=WatchFrame.Pause)return;
            _remote=frame;
            long now=Environment.TickCount64;
            _expiry=now+6500;
            UpdateSync(now);
            return;
        }
        if(message.StartsWith(WatchTarget.Prefix,StringComparison.Ordinal))
        {
            var parts=message.Split('|');
            if((from.host && !_watch) || parts.Length!=3 || !PingArt.Calls.Contains(parts[1]))return;
            if(!verified && RefreshTarget!=null)
            {
                if(_sample==null || _beforeReconnect!=null)return;
                _pending[from.id]=(Environment.TickCount64,data.Clone());
                RefreshTarget();
                return;
            }
            key=parts[2];
            if(key.StartsWith("R:",StringComparison.Ordinal))
            {
                if(_watch || !_sharing)return;
                key=_local?.Resolve(key);
            }
            if(key==null || !_pins.Targets.Any(t=>t.Key==key))return;
            message=parts[1];
        }
        string text=from.name+" · "+message;
        var line=Skin.Label(text,12,color);line.TextWrapping=TextWrapping.Wrap;line.Tag=from.id;
        _feed.Children.Add(line);if(_feed.Children.Count>4)_feed.Children.RemoveAt(0);
        _pins.Add(from.id,from.name,message,color,data.GetProperty("x").GetDouble(),data.GetProperty("y").GetDouble(),key);
        if(Window.IsVisible && !_bounds.IsEmpty && _bounds.Width>0)_pins.Place(_bounds,true);
    }
    private void Members()
    {
        _members.Children.Clear();
        foreach(var p in _peers.Values.Where(p=>!p.host).OrderBy(p=>p.slot))
        {
            var name=Skin.Label("● "+p.name+(p.host?" · 房主":""),12,Colors[p.slot]);
            name.Width=110;name.TextTrimming=TextTrimming.CharacterEllipsis;
            var row=Row(name);
            if(p.name!=_alias.Text.Trim())row.Children.Add(Chip(_muted.Contains(p.id)?"恢复":"屏蔽",()=>{
                if(!_muted.Remove(p.id)){_muted.Add(p.id);ClearNotes(p.id);}Members();
            }));
            _members.Children.Add(row);
        }
    }
    internal static void CheckForTest()
    {
        var slots=new byte[64];
        BitConverter.GetBytes(500L).CopyTo(slots,8);
        BitConverter.GetBytes(-1).CopyTo(slots,16);
        BitConverter.GetBytes(501L).CopyTo(slots,24);
        BitConverter.GetBytes(502L).CopyTo(slots,56);
        if(!MatchReader.SpectatorSlots(slots).SequenceEqual(new long[]{500,502}) ||
            MatchReader.DisplayAlias("好友#1234")!="好友" || MatchReader.DisplayAlias("#1234")!=null)
            throw new Exception("watch native roster");
        WatchTarget.CheckForTest();
        CheckSyncForTest();
        int warp=SignalWheel.Direction(87,50,PingArt.Calls.Length);
        if(warp<0 || PingArt.Calls[warp]!="传送" || SignalWheel.Direction(87,50,8)!=3)
            throw new Exception("watch wheel: portal and emote directions");
        if(SignalWheel.Direction(0,-60)!=0 || SignalWheel.Direction(60,0)!=2 ||
            SignalWheel.Direction(-60,60)!=5 || SignalWheel.Direction(5,7)!=-1)
            throw new Exception("signal direction");
        var game=new Interop.Native.RECT{Left=0,Top=0,Right=1920,Bottom=1080};
        if(!Overlay.GameLocator.Separate(game,new Interop.Native.RECT{Left=-1928,Right=8,Bottom=1080}) ||
            Overlay.GameLocator.Separate(game,game))throw new Exception("overlay visibility");
        using var panel=new WatchPanel();
        panel._wheel.CheckLayoutForTest();
        panel.Update(new MatchState{Live=true,LocalPlayerId=1,ViewerCount=2,ViewerNames=new[]{"甲"}});
        var measure=new Size(double.PositiveInfinity,double.PositiveInfinity);
        var reference=MatchHud.BuildHistoryPill();reference.Measure(measure);
        panel.Window.Button.Measure(measure);
        if(panel.Window.Button.DesiredSize!=reference.DesiredSize)throw new Exception("watch badge size");
        panel.Window.ClickAction();
        if(panel._badgeLabel!="观战 2" || panel._peers.Count!=0)throw new Exception("game roster independent of room");
        panel.Update(new MatchState{Live=true,LocalPlayerId=1,ViewerCount=2,ViewerNames=new[]{"甲","乙"}});
        if(panel._gameViewerNames.Length!=2)throw new Exception("watch name arrival");
        panel.Update(new MatchState{Live=true,LocalPlayerId=1});
        if(panel._badgeLabel!="观战" || panel._gameViewerNames.Length!=0)throw new Exception("watch viewer left");
        var solo=new MatchState{Live=true,LocalPlayerId=1,Turn=5};
        solo.ShopOffers.Add((1,"A",true));solo.ShopEntities[1]=42;
        panel._bounds=new Rect(0,0,1920,1080);
        panel.PollKeys(false,solo);
        var offer=panel._pins.Targets.Single(t=>t.Suggestion=="购买");
        panel._bounds=Rect.Empty;
        panel.Mark("购买",.5,.4,offer);
        if(!panel._pins.HasMark("local"))throw new Exception("offline player mark");
        panel._pins.Clear();
        panel.PollKeys(false,null);
        panel.Mark("购买",.5,.4,offer);
        if(panel._pins.HasMark("local"))throw new Exception("stale player mark");
        panel.Update(new MatchState{Live=true,Spectating=true,WatchedName="好友"});
        panel._expanded=true;
        panel._socket=new ClientWebSocket();
        panel.Receive(JsonSerializer.SerializeToElement(new{type="roster",users=new[]{
            new Peer("host","房主",0,true),new Peer("a","甲",1,false),new Peer("b","乙",2,false)}}));
        if(panel._members.Children.Count!=2)throw new Exception("viewers only");
        panel._expanded=false;panel.Draw();
        if(panel.Window.ClickAction==null)throw new Exception("watch collapse");
        panel.Window.ClickAction();
        if(panel._members.Children.Count!=2 || !panel._expanded)throw new Exception("watch expand");
        void Note(string id)=>panel.Receive(JsonSerializer.SerializeToElement(new{type="note",id,text="留牌",x=.3,y=.5}));
        Note("a");Note("b");
        if(panel._feed.Children.Count!=2 || ((TextBlock)panel._feed.Children[0]).Foreground==((TextBlock)panel._feed.Children[1]).Foreground)
            throw new Exception("watch colors");
        panel._muted.Add("a");panel.ClearNotes("a");Note("a");
        if(panel._feed.Children.Count!=1 || !Equals(((TextBlock)panel._feed.Children[0]).Tag,"b"))
            throw new Exception("watch mute");
        panel.ClearNotes();
        var sample=new MatchState{Live=true,Turn=3,LocalPlayerId=2,SceneVersion=1};
        sample.Players.Add(new PlayerInfo{PlayerId=2,HeroCardId="HERO"});
        sample.ShopOffers.Add((1,"TEST",true));sample.ShopEntities[1]=51;
        panel._pins.Targets=WatchTarget.Layout(sample,new Size(1920,1080));
        var signal=JsonSerializer.SerializeToElement(new{type="note",id="b",text=WatchTarget.Prefix+"传送|"+panel._pins.Targets[0].Key,x=.5,y=.5});
        panel._sample=sample;
        panel.Receive(JsonSerializer.SerializeToElement(new{type="note",id="host",text=WatchTarget.Prefix+"购买|"+panel._pins.Targets[0].Key,x=.5,y=.4}));
        if(!panel._pins.HasMark("host"))throw new Exception("viewer receives player mark");
        panel.ClearNotes();
        bool refreshed=false;
        panel.RefreshTarget=()=>refreshed=true;
        panel.Receive(signal);
        if(!refreshed || panel._pending.Count!=1 || panel._feed.Children.Count!=0)throw new Exception("watch signal waits for fresh state");
        panel.RefreshTarget=null;
        panel.Receive(signal,true);
        if(panel._feed.Children.Count!=1)throw new Exception("watch portal target");
        panel.ClearNotes();
        sample.ShopEntities[1]=52;
        panel._pins.Targets=WatchTarget.Layout(sample,new Size(1920,1080));
        panel.Receive(signal);
        if(panel._feed.Children.Count!=0)throw new Exception("watch stale entity");
        panel._all=true;panel.ClearNotes();Note("b");
        if(panel._feed.Children.Count!=0)throw new Exception("watch mute all");
        panel.Update(null);
        if(panel.Window.HasBody || panel._socket!=null)throw new Exception("watch cleanup");
        panel.Update(sample);
        panel._socket=new ClientWebSocket();
        panel.BeginReconnect(sample);
        panel.Update(null);
        var restored=new MatchState{Live=true,Turn=4,LocalPlayerId=2,SceneVersion=2};
        restored.Players.Add(new PlayerInfo{PlayerId=2,HeroCardId="HERO"});
        panel.Update(restored);
        if(panel._socket==null || panel._scene!=2)throw new Exception("watch reconnect");
        panel.BeginReconnect(restored);
        restored=new MatchState{Live=true,Turn=1,LocalPlayerId=2,SceneVersion=3};
        restored.Players.Add(new PlayerInfo{PlayerId=2,HeroCardId="OTHER"});
        panel.Update(restored);
        if(panel._socket!=null)throw new Exception("watch new lobby");
    }
    private void ClearNotes(string id=null)
    {
        if(id==null)_pending.Clear();else _pending.Remove(id);
        _pins.Clear(id);
        foreach(var line in _feed.Children.OfType<TextBlock>().Where(t=>id==null || Equals(t.Tag,id)).ToArray())
            _feed.Children.Remove(line);
    }
    private void SendText(){if(!string.IsNullOrWhiteSpace(_message.Text)){Send(_message.Text.Trim());_dialog?.Close();}}
    private async void Send(string text,double x=.5,double y=.25)
    {
        var socket=_socket;
        if(socket?.State!=WebSocketState.Open || _sending || Environment.TickCount64-_last<400)return;
        _sending=true;_last=Environment.TickCount64;
        try
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new{text,x,y});
            await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,CancellationToken.None);
            if(socket==_socket && text==_message.Text.Trim())_message.Clear();
        }
        catch(Exception e) when(e is WebSocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {if(socket==_socket)_status.Text="发送失败";}
        finally{_sending=false;}
    }
    private void Pick()
    {
        if(_bounds.IsEmpty || _bounds.Width<=0 || _picker!=null)return;
        var w=_picker=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,
            Background=new SolidColorBrush(Color.FromArgb(18,0,0,0)),Topmost=true,ShowInTaskbar=false,
            Left=_bounds.Left,Top=_bounds.Top,Width=_bounds.Width,Height=_bounds.Height,
            ResizeMode=ResizeMode.NoResize,Cursor=Cursors.Cross,Owner=Window};
        w.MouseLeftButtonDown+=(_,e)=>{
            var pt=e.GetPosition(w);
            Send(string.IsNullOrWhiteSpace(_message.Text)?"看这里":_message.Text.Trim(),
                Math.Clamp(pt.X/w.ActualWidth,0,1),Math.Clamp(pt.Y/w.ActualHeight,0,1));
            w.Close();
        };
        w.MouseRightButtonDown+=(_,_)=>w.Close();
        w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close();};
        w.Deactivated+=(_,_)=>w.Dispatcher.InvokeAsync(()=>{if(_picker==w && !w.IsActive)w.Close();});
        w.Closed+=(_,_)=>_picker=null;
        w.Show();
    }
    internal bool Picking => _picker?.IsActive==true || _dialog?.IsActive==true;
    internal void Follow(Rect bounds,bool visible,double scale=1)
    {
        _wheel.SetScale(scale);
        _bounds=bounds;
        _pins.Place(bounds,visible && _live);
    }
    private void Leave()
    {
        _wheel.Cancel();_dialog?.Close();_picker?.Close();
        _queuedMark=null;_sample=null;_beforeReconnect=null;_pins.Targets.Clear();
        _sharing=_behind=_pauseDue=_waitForHero=false;_local=_remote=null;_rejoin=null;_expiry=0;
        _sentFrame=_drawnFrame=null;_syncLabel="";
        var old=_socket;_socket=null;old?.Dispose();
        _peers.Clear();_members.Children.Clear();_muted.Clear();_all=false;ClearNotes();_message.Clear();_status.Text="";
    }
    public void Dispose(){Leave();_wheel.Close();_pins.Close();Window.Close();}
}

internal sealed class WatchPins : PassiveGameWindow
{
    internal List<WatchTarget> Targets=new();
    private readonly Canvas _canvas=new();
    private readonly Dictionary<string,(FrameworkElement view,Ellipse ring,bool ping,double x,double y,long until,string key)> _items=new();
    internal WatchPins(){Content=_canvas;}
    internal bool HasMark(string id)=>_items.ContainsKey(id);
    internal void Clear(string id=null)
    {
        if(id==null){_items.Clear();_canvas.Children.Clear();}
        else if(_items.Remove(id,out var old)){_canvas.Children.Remove(old.view);_canvas.Children.Remove(old.ring);}
        if(_items.Count==0 && IsVisible)Hide();
    }
    internal void Add(string id,string sender,string text,Brush color,double x,double y,string key=null)
    {
        Clear(id);
        int index=Array.IndexOf(PingArt.Calls,text);
        bool ping=index>=0;
        FrameworkElement marker;
        if(ping)
        {
            marker=key==null ? PingArt.Marker(index,sender,color) :
                new Grid{Width=52,Height=52,Children={
                    new Ellipse{Fill=Skin.HudSurface,Stroke=color,StrokeThickness=2},
                    PingArt.Icon(index,43)}};

            color=Skin.B(PingArt.Tint(index));
        }
        else
        {
            var copy=Skin.Label(sender+" · "+text,13,color);
            copy.MaxWidth=220;copy.TextWrapping=TextWrapping.Wrap;
            marker=new StackPanel{Children={
                new Border{Child=copy,Background=Skin.HudSurface,CornerRadius=new CornerRadius(7),Padding=new Thickness(8,5,8,5)},
                new TextBlock{Text="▼",Foreground=color,HorizontalAlignment=HorizontalAlignment.Center,FontSize=15}
            }};
        }
        var scale=new ScaleTransform();
        var ring=new Ellipse{Width=46,Height=ping?14:46,Stroke=color,StrokeThickness=2.5,
            RenderTransformOrigin=new Point(.5,.5),RenderTransform=scale};
        var grow=new DoubleAnimation(.20,1.65,TimeSpan.FromMilliseconds(720)){RepeatBehavior=new RepeatBehavior(2)};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,grow);
        ring.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(720)){RepeatBehavior=new RepeatBehavior(2)});
        marker.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(520)){BeginTime=TimeSpan.FromMilliseconds(ping?1550:4000)});
        _items[id]=(marker,ring,ping,x,y,Environment.TickCount64+(ping?2100:4700),key);
        _canvas.Children.Add(ring);
        _canvas.Children.Add(marker);
    }
    internal void Place(Rect bounds,bool visible)
    {
        foreach(var id in _items.Where(p=>p.Value.until<=Environment.TickCount64 || (p.Value.key!=null && !Targets.Any(t=>t.Key==p.Value.key))).Select(p=>p.Key).ToArray())Clear(id);
        if(!visible || _items.Count==0){if(IsVisible)Hide();return;}
        Left=bounds.Left;Top=bounds.Top;Width=bounds.Width;Height=bounds.Height;
        int signals=0;
        var stacks=new Dictionary<string,int>();
        foreach(var item in _items.Values)
        {
            if(item.key!=null)
            {
                var at=Targets.Find(t=>t.Key==item.key).Anchor;
                int index=stacks.GetValueOrDefault(item.key);
                stacks[item.key]=index+1;
                at.Offset(-43*(index%3),43*(index/3));
                Canvas.SetLeft(item.view,at.X-26);Canvas.SetTop(item.view,at.Y-26);
                Canvas.SetLeft(item.ring,at.X-23);Canvas.SetTop(item.ring,at.Y-7);
                continue;
            }
            Canvas.SetLeft(item.ring,item.x*Width-23);
            Canvas.SetTop(item.ring,item.y*Height-item.ring.Height/2);
            var v=item.view;
            v.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double offset=!item.ping && item.x==.5 && item.y==.25 ? signals++*52 : 0;
            Canvas.SetLeft(v,Math.Clamp(item.x*Width-v.DesiredSize.Width/2,0,Math.Max(0,Width-v.DesiredSize.Width)));
            Canvas.SetTop(v,Math.Clamp(item.y*Height-(item.ping?71:v.DesiredSize.Height+4)+offset,0,Math.Max(0,Height-v.DesiredSize.Height)));
        }
        if(!IsVisible)Show();
    }
}
