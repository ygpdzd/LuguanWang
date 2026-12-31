using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LuguanWang.Interop;

namespace LuguanWang.Ui.Match;

// Passive: no mouse capture, so the existing modifier + click tracking still works.
internal sealed class SignalWheel : PassiveGameWindow
{
    private static readonly string[] Calls=PingArt.Calls;
    private static readonly string[] Faces={"赞","开心","惊讶","爱心","难过","鼓掌","思考","燃"};
    private static readonly string[] Emotes={"👍","😄","😮","♥","😢","👏","🤔","🔥"};
    private readonly FrameworkElement[] _icons=new FrameworkElement[Calls.Length];
    private readonly Canvas _canvas=new();
    private readonly Border[] _buttons=new Border[Calls.Length];
    private readonly TextBlock[] _labels=new TextBlock[Calls.Length];
    private readonly TextBlock[] _names=new TextBlock[Calls.Length];
    private readonly TextBlock _center=Skin.Label("取消",12,Skin.Muted);
    private WatchTarget _target;
    private Point _start;
    private int _held,_choice=-1;
    private bool _blocked;
    private const double Radius=139;
    internal SignalWheel()
    {
        Width=Height=Radius*2;Content=_canvas;
        // A dark glass disc and two hairline rings make the wheel read over bright game art.
        var disk=new Ellipse{Width=270,Height=270,Fill=Skin.Alpha(Color.FromRgb(12,16,23),0xE8),
            Stroke=Skin.Alpha(Color.FromRgb(215,181,111),0xB0),StrokeThickness=1.2};
        Put(disk,4,4); Canvas.SetZIndex(disk,-3);
        var ring=new Ellipse{Width=206,Height=206,Fill=Brushes.Transparent,
            Stroke=Skin.Alpha(Color.FromRgb(255,255,255),0x26),StrokeThickness=1};
        Put(ring,Radius-103,Radius-103); Canvas.SetZIndex(ring,-2);
        for(int i=0;i<Calls.Length;i++)
        {
            var icon=_labels[i]=Skin.Label("",22,Skin.Text);
            icon.TextAlignment=TextAlignment.Center;
            icon.HorizontalAlignment=HorizontalAlignment.Stretch;
            var name=_names[i]=Skin.Label("",11,Skin.Text);
            name.TextAlignment=TextAlignment.Center;
            name.HorizontalAlignment=HorizontalAlignment.Stretch;
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            stack.Children.Add(_icons[i]=PingArt.Icon(i,31));stack.Children.Add(icon);stack.Children.Add(name);
            var b=_buttons[i]=new Border{Width=60,Height=60,CornerRadius=new CornerRadius(30),
                Background=Skin.Alpha(Color.FromRgb(39,45,56),0xE8),BorderBrush=Skin.Alpha(Color.FromRgb(255,255,255),0x20),
                BorderThickness=new Thickness(1),Child=stack};
            _canvas.Children.Add(b);
        }
        var centerPlate=new Border{Width=82,Height=82,CornerRadius=new CornerRadius(41),
            Background=Skin.Alpha(Color.FromRgb(27,32,41),0xF5),BorderBrush=Skin.Alpha(Color.FromRgb(228,195,140),0x75),BorderThickness=new Thickness(1)};
        _center.VerticalAlignment=VerticalAlignment.Center;_center.TextAlignment=TextAlignment.Center;
        centerPlate.Child=_center;Put(centerPlate,Radius-41,Radius-41);
    }
    private void Put(UIElement child,double x,double y)
    {
        _canvas.Children.Add(child);Canvas.SetLeft(child,x);Canvas.SetTop(child,y);
    }
    private static bool Down(int key)=>TrackingTargets.GetAsyncKeyState(key)<0;
    internal static int Direction(double dx,double dy,int count=8)=>dx*dx+dy*dy<28*28 ? -1 :
        ((int)Math.Floor(Math.Atan2(dx,-dy)*count/Math.Tau+.5)+count)%count;
    internal void Cancel()
    {
        _held=0;_target=null;_choice=-1;_blocked=true;
        if(IsVisible)Hide();
    }
    private const int MarkKey=0x75, EmoteKey=0x76; // F6 / F7
    private static int Gesture(bool watching,bool right,bool alt,bool ctrl,bool f6,bool f7)
    {
        // The passive overlay cannot consume a mouse click. Never bind a mouse
        // button in a playable game, including when a modifier is held.
        if(watching)return alt?0x12:ctrl?0x11:right?2:0;
        if(right || alt || ctrl || (f6 && f7))return -1;
        return f6?MarkKey:f7?EmoteKey:0;
    }
    internal void Poll(bool active,bool watching,Rect bounds,Action<string,double,double,WatchTarget> send,Action type,Func<Point,WatchTarget> hit)
    {
        if(!active || bounds.IsEmpty || bounds.Width<1 || bounds.Height<1){Cancel();return;}
        bool right=Down(2),alt=Down(0x12),ctrl=Down(0x11);
        int key=Gesture(watching,right,alt,ctrl,Down(MarkKey),Down(EmoteKey));
        if(key<0){Cancel();return;}
        if(key==0 && _held==0){_blocked=false;return;}
        if(_blocked)return;
        if(Down(1)||(right&&key!=2)||Down(0x1B)||Down(9)||Down(0x10)||(ctrl&&alt)||Down(0x5B)||Down(0x5C))
        {Cancel();return;}
        if(key==0x12 && Down(0x54)){Cancel();type();return;}
        if(!Native.GetCursorPos(out var pos)){Cancel();return;}
        // Convert screen pixels using the game's DPI, also before the wheel has a handle.
        var point=new Point(pos.X/_scale,pos.Y/_scale);
        if(!bounds.Contains(point)){Cancel();return;}
        if(_held==0)
        {
            if(key is 2 or MarkKey)
            {
                _target=hit(new Point(point.X-bounds.X,point.Y-bounds.Y));
                if(key==2 && _target==null){Cancel();return;}
            }
            _held=key;_start=new(point.X,point.Y);
            return;
        }
        if(key!=0 && key!=_held){Cancel();return;}
        double dx=point.X-_start.X,dy=point.Y-_start.Y;
        bool faces=_held is 0x11 or EmoteKey;
        var options=faces?Faces:Calls;
        int index=Direction(dx,dy,options.Length);
        if(key==0)
        {
            var target=_target;
            string signal=index>=0 ? options[index] : !IsVisible ? target?.Suggestion : null;
            Cancel();_blocked=false;
            if(signal!=null)send(signal,Math.Clamp((_start.X-bounds.X)/bounds.Width,0,1),
                Math.Clamp((_start.Y-bounds.Y)/bounds.Height,0,1),target);
            return;
        }
        if(!IsVisible)
        {
            if(index<0)return;
            Left=_start.X-Radius;Top=_start.Y-Radius;
            LayoutOptions(faces);
            Show();
        }
        if(_choice==index)return;
        _choice=index;
        for(int i=0;i<options.Length;i++)
        {
            _buttons[i].Background=i==index?Skin.Alpha(Color.FromRgb(224,190,121),0xE8):Skin.Alpha(Color.FromRgb(39,45,56),0xE8);
            _buttons[i].BorderBrush=i==index?Skin.Alpha(Color.FromRgb(255,239,194),0xF0):Skin.Alpha(Color.FromRgb(255,255,255),0x20);
            _labels[i].Foreground=i==index?Skin.Canvas:Skin.Text;
            _names[i].Foreground=i==index?Skin.Canvas:Skin.Text;
        }
        _center.Text=index<0?"取消":options[index];
    }
    private void LayoutOptions(bool emotes)
    {
        var options=emotes?Faces:Calls;
        for(int i=0;i<_buttons.Length;i++)
        {
            var button=_buttons[i];
            button.Visibility=i<options.Length?Visibility.Visible:Visibility.Collapsed;
            if(i>=options.Length)continue;
            double angle=i*Math.Tau/options.Length;
            Canvas.SetLeft(button,Radius-30+97*Math.Sin(angle));
            Canvas.SetTop(button,Radius-30-97*Math.Cos(angle));
            _icons[i].Visibility=emotes?Visibility.Collapsed:Visibility.Visible;
            _labels[i].Visibility=emotes?Visibility.Visible:Visibility.Collapsed;
            _labels[i].Text=emotes?Emotes[i]:string.Empty;
            _names[i].Text=options[i];
        }
    }
    internal void CheckLayoutForTest()
    {
        for(int flags=0;flags<16;flags++)
            if(Gesture(false,true,(flags&1)!=0,(flags&2)!=0,(flags&4)!=0,(flags&8)!=0)>=0)
                throw new InvalidOperationException("player right-click must cancel plugin signals");
        if(Gesture(true,true,false,false,false,false)!=2 ||
           Gesture(false,false,false,false,true,false)!=MarkKey ||
           Gesture(false,false,false,false,false,true)!=EmoteKey)
            throw new InvalidOperationException("watch/player gesture routing");
        LayoutOptions(false);
        LayoutOptions(true);
        if(_buttons[8].Visibility!=Visibility.Collapsed || _labels[7].Text!="🔥")
            throw new InvalidOperationException("emote wheel layout");
        LayoutOptions(false);
        if(_buttons[8].Visibility!=Visibility.Visible || _names[8].Text!="注意" || _names[3].Text!="传送")
            throw new InvalidOperationException("signal wheel layout");
    }
    private double _scale=1;
    internal void SetScale(double scale)=>_scale=scale;
}
