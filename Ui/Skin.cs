using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuguanWang.Ui
{
    /// <summary>
    /// The overlay's ink and paper.
    ///
    /// Everything here is a frozen brush or a plain effect-free Border, for one reason: the overlay
    /// is a layered (per-pixel alpha) window, and WPF falls back to software rendering for some
    /// bitmap effects on layered windows. A drop shadow that looks nice over a screenshot can cost
    /// frames over a game. Depth comes from a gradient and a hairline instead.
    /// </summary>
    internal static class Skin
    {
        public static readonly Color Gold = Color.FromRgb(0xC6, 0xA7, 0x72);
        public static readonly Color GoldHot = Color.FromRgb(0xE4, 0xC3, 0x8C);
        public static readonly Color TextTone = Color.FromRgb(0xF2, 0xF3, 0xF5);
        public static readonly Color Dim = Color.FromRgb(0xA0, 0xA6, 0xAF);

        public static readonly FontFamily Face = new FontFamily("Microsoft YaHei UI, Segoe UI, Arial");

        public static readonly Brush Text = Frozen(new SolidColorBrush(TextTone));
        public static readonly Brush Muted = Frozen(new SolidColorBrush(Dim));
        public static readonly Brush Accent = Frozen(new SolidColorBrush(GoldHot));
        public static readonly Brush Gain = B(Color.FromRgb(115, 228, 166));
        public static readonly Brush Loss = B(Color.FromRgb(255, 137, 130));
        public static readonly Brush HudSurface = B(Color.FromArgb(230, 17, 21, 28));

        public static Border Choice(string text, bool active, System.Action click)
        {
            var chip = new Border { Background = active ? Alpha(Gold, 0x34) : SurfaceRaised,
                CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 6, 11, 6),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = Label(text, 12, active ? Accent : Muted) };
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
            return chip;
        }

        public static readonly Brush Line = Frozen(new SolidColorBrush(Color.FromArgb(0x35, 0xC1, 0xC7, 0xD0)));
        public static readonly Brush LineSoft = Frozen(new SolidColorBrush(Color.FromArgb(0x1A, 0xC1, 0xC7, 0xD0)));
        public static readonly Brush Canvas = B(Color.FromRgb(0x10, 0x13, 0x19));
        public static readonly Brush Surface = B(Color.FromRgb(0x1A, 0x1E, 0x26));
        public static readonly Brush SurfaceRaised = B(Color.FromRgb(0x24, 0x29, 0x32));

        /// <summary>Shared neutral surface for windows and overlay panels.</summary>
        public static readonly Brush Paper = Surface;

        public static readonly Brush PaperFlat = Surface;

        /// <summary>The carved oak panel, shared and frozen. Fill (not tile): the texture is a
        /// full panel painting, and stretching it to whatever shape the panel is keeps its frame
        /// lines on the edges where they belong.</summary>
        private static Brush Wood()
        {
            try
            {
                var source = new BitmapImage();
                source.BeginInit();
                source.UriSource = new System.Uri("pack://application:,,,/Assets/wood.png");
                source.DecodePixelWidth = 1024;
                source.EndInit();
                source.Freeze();

                var brush = new ImageBrush(source) { Stretch = Stretch.Fill };
                brush.Freeze();
                return brush;
            }
            catch
            {
                return PaperFlat;   // a missing texture is a darker panel, not a crash
            }
        }

        /// <summary>Subtle selected and resting backgrounds for codex controls.</summary>
        public static Brush GoldPlate(bool hot = false)
        {
            return hot ? Alpha(Gold, 0x42) : SurfaceRaised;
        }

        /// <summary>Text ink for controls that once used the capsule art.</summary>
        public static readonly Brush Ink = Text;

        private static readonly System.Collections.Generic.Dictionary<(bool hot, bool cap, bool flip), ImageSource> CapsuleCache
            = new System.Collections.Generic.Dictionary<(bool hot, bool cap, bool flip), ImageSource>();

        /// <summary>A slice of the game's own bone capsule. The button is assembled as three
        /// slices — a stretchable middle strip and the two carved caps drawn over it — so the
        /// rounded ends keep their true shape at any chip width, instead of being clipped by a
        /// WPF corner radius or smeared by a naive full stretch.</summary>
        public static ImageSource CapsuleSource(bool hot, bool cap, bool flip = false)
        {
            var key = (hot, cap, flip);
            if (CapsuleCache.TryGetValue(key, out var cached)) return cached;

            string name = cap ? (flip ? "btn_cap_r" : "btn_cap") : "btn_mid";
            var source = new BitmapImage();
            source.BeginInit();
            source.UriSource = new System.Uri($"pack://application:,,,/Assets/{name}{(hot ? "_hot" : "")}.png");
            source.DecodePixelWidth = cap ? 48 : 256;
            source.EndInit();
            source.Freeze();
            CapsuleCache[key] = source;
            return source;
        }

        /// <summary>The dark bronze rim a gold button sits in.</summary>
        public static readonly Brush Bronze = Frozen(new SolidColorBrush(Color.FromRgb(0x3A, 0x2C, 0x14)));

        public static Brush B(Color color) => Frozen(new SolidColorBrush(color));

        public static Brush Alpha(Color color, byte a) => Frozen(new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)));

        /// <summary>The plugin's emblem, decoded at roughly the drawn size so a 28 px pill does
        /// not drag a 1024 px bitmap around. DecodePixelWidth carries two-fold headroom for DPI.</summary>
        public static Image Logo(double size)
        {
            var source = new BitmapImage();
            try
            {
                source.BeginInit();
                source.UriSource = new System.Uri("pack://application:,,,/Assets/logo.png");
                source.DecodePixelWidth = (int)Math.Ceiling(size * 2);
                source.EndInit();
                source.Freeze();
            }
            catch { /* a missing emblem is a pill with no face; nothing crashes */ }

            var image = new Image
            {
                Source = source,
                Width = size,
                Height = size,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        private static Brush Frozen(Brush brush)
        {
            brush.Freeze();
            return brush;
        }

        /// <summary>A panel: carved wood, a gold rim, rounded, padded. No effect, no shadow — see
        /// the class note.</summary>
        public static Border Panel(UIElement child, double padX = 13, double padY = 11)
        {
            return new Border
            {
                Background = Paper,
                BorderBrush = LineSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(padX, padY, padX, padY),
                Child = child
            };
        }

        /// <summary>A rule that fades at both ends, so it reads as a separator and not as a box edge.</summary>
        public static Border Hairline(double width = double.NaN, byte alpha = 0x3A)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xC6, 0x9C, 0x4E), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 0xC6, 0x9C, 0x4E), 0.18));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 0xC6, 0x9C, 0x4E), 0.82));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xC6, 0x9C, 0x4E), 1));
            brush.Freeze();

            return new Border
            {
                Height = 1,
                Background = brush,
                Width = width,
                Margin = new Thickness(0, 7, 0, 7),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
        }

        public static TextBlock Label(string text, double size = 9.5, Brush brush = null)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = brush ?? Muted,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock Title(string text, double size = 15)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = FontWeights.SemiBold,
                Foreground = Text,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Style _scrollBar;

        /// <summary>
        /// A 6dip scrollbar in the panel's own ink. The default one is the system's light theme —
        /// a white slab with arrows, which is the single most "unfinished" thing a dark tool can
        /// show. Built from XAML because a ScrollBar template is a Track and two Thumbs, and
        /// writing that with FrameworkElementFactory is unreadable.
        /// </summary>
        public static Style ScrollBar
        {
            get
            {
                if (_scrollBar != null) return _scrollBar;

                const string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
  <Setter Property='Width' Value='6'/>
  <Setter Property='MinWidth' Value='6'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='Transparent'>
          <Track x:Name='PART_Track' IsDirectionReversed='true'>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Border Background='#59C69C4E' CornerRadius='3' Margin='0,2'/>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

                _scrollBar = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
                return _scrollBar;
            }
        }
    }
}
