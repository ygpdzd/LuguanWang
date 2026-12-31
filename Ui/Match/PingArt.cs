using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace LuguanWang.Ui.Match;

internal static class PingArt
{
    // Clockwise from twelve o'clock. The label is shared by the wheel and room messages.
    private static readonly (string Label, string Color, string Asset)[] Signals={
        ("升本","#BC88FF","Bacon_Button_TechLevelUp"),
        ("冻结","#74E9FF","Bacon_Button_Freeze"),
        ("购买","#54ED99","TeammatePing_Check"),
        ("传送","#42DCFF","TeammatePing_Warp"),
        ("留牌","#FFD34D","Star"),
        ("换位","#A2E247","rerollarrow"),
        ("出售","#FF775B","TeammatePing_X"),
        ("刷新","#55DFCC","Bacon_Button_ReRoll"),
        ("注意","#FFAC27","TeammatePing_Exclamation")
    };
    internal static readonly string[] Calls=Array.ConvertAll(Signals,s=>s.Label);
    internal static Color Tint(int i)=>(Color)ColorConverter.ConvertFromString(Signals[i].Color);
    private static readonly BitmapImage[] Images=new BitmapImage[Signals.Length];

    internal static FrameworkElement Icon(int i,double size)
    {
        if(Images[i]==null)
        {
            using var source=typeof(PingArt).Assembly.GetManifestResourceStream($"Pings.{Signals[i].Asset}.png");
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.StreamSource=source;
            bitmap.EndInit();
            bitmap.Freeze();
            Images[i]=bitmap;
        }
        var icon=new Image{Source=Images[i],Width=size,Height=size,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        return icon;
    }

    internal static FrameworkElement Marker(int i,string sender,Brush color,bool animate=true)
    {
        var c=Tint(i);
        var root=new Grid{Width=136,Height=108};
        var halo=new RadialGradientBrush(Color.FromArgb(145,c.R,c.G,c.B),Color.FromArgb(0,c.R,c.G,c.B));
        root.Children.Add(new Ellipse{Fill=halo,Width=92,Height=86,VerticalAlignment=VerticalAlignment.Top});
        var icon=Icon(i,52);
        icon.VerticalAlignment=VerticalAlignment.Top;
        icon.Margin=new Thickness(0,9,0,0);
        root.Children.Add(icon);
        var foot=new Grid{Width=64,Height=18,Margin=new Thickness(0,62,0,0),VerticalAlignment=VerticalAlignment.Top};
        foot.Children.Add(new Ellipse{Stroke=Skin.Canvas,StrokeThickness=4,Margin=new Thickness(5,1,5,1)});
        foot.Children.Add(new Ellipse{Stroke=Skin.B(c),StrokeThickness=2,Margin=new Thickness(5,1,5,1)});
        foot.Children.Add(new Ellipse{Fill=Skin.B(c),Width=10,Height=4});
        root.Children.Add(foot);
        var name=Skin.Label(sender,12,color);
        name.TextTrimming=TextTrimming.CharacterEllipsis;
        name.FontWeight=FontWeights.Bold;
        root.Children.Add(new Border{Child=name,Background=Skin.HudSurface,CornerRadius=new CornerRadius(4),
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
            Margin=new Thickness(0,83,0,0),Padding=new Thickness(6,1,6,2),MaxWidth=130});
        if(animate)
        {
            var move=new TranslateTransform();
            if(Calls[i] is "传送" or "刷新")
            {
                var spin=new RotateTransform();
                icon.RenderTransformOrigin=new Point(.5,.5);
                icon.RenderTransform=new TransformGroup{Children={spin,move}};
                spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(-150,0,TimeSpan.FromMilliseconds(420))
                    {EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            }
            else
                icon.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimationUsingKeyFrames{KeyFrames={
                new LinearDoubleKeyFrame(Calls[i]=="升本"?16:-22,TimeSpan.Zero),
                new LinearDoubleKeyFrame(Calls[i]=="升本"?-12:4,TimeSpan.FromMilliseconds(110)),
                new LinearDoubleKeyFrame(-5,TimeSpan.FromMilliseconds(205)),
                new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(310))}});
        }
        return root;
    }
}
