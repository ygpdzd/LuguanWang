using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Art;
using LuguanWang.Data;

namespace LuguanWang.Ui.Codex
{
    /// <summary>What the viewport pump needs from any picture-bearing row child: load when the
    /// row scrolls in, unload when it leaves, and say which card it draws. The wall's CardTile and
    /// the list view's ArtThumb both answer to it.</summary>
    internal interface ITile
    {
        Card Card { get; }
        void Load();
        void Unload();
    }

    /// <summary>
    /// One card, drawn as its picture alone.
    ///
    /// The face of a Hearthstone card already carries its name, its cost and its rules text, so a
    /// tile that repeated them in 10pt next to a thumbnail would be a copy of the picture, half of it
    /// too small to read. What the tile adds is the paper it is printed on: a hairline frame, and a
    /// legible panel of its own for the moments when the art file is missing.
    ///
    /// Art is requested on <see cref="FrameworkElement.Loaded"/> and released on
    /// <see cref="FrameworkElement.Unloaded"/> — which, inside a virtualising panel, is exactly the
    /// moment the tile scrolls into or out of existence. No viewport arithmetic, no pump timer.
    /// </summary>
    internal sealed class CardTile : Border, ITile
    {
        /// <summary>The art's own ratio (512×672), not the 5:7 a printed card measures: every file
        /// in the set is 1.3125, and drawing them at 1.4 cropped the name off the top edge.</summary>
        internal const double Aspect = 1.3125;

        /// <summary>How many tiles have been constructed — the number that tells virtualisation is
        /// working. Logged once when the window closes; never shown on screen.</summary>
        internal static int Created;

        private readonly Card _card;
        private readonly ArtLoader _art;
        private readonly bool _golden;
        private readonly Image _image;
        private readonly Border _illustration = new Border { Visibility = Visibility.Collapsed };
        private readonly UIElement _paper;
        private readonly Grid _grid;
        private CancellationTokenSource _cancel;

        public CardTile(Card card, ArtLoader art, double width, bool golden = false)
        {
            _card = card;
            _art = art;
            _golden = golden;
            Created++;

            Width = Math.Round(width);
            Height = Math.Round(width * Aspect);
            CornerRadius = new CornerRadius(6);
            // The picture carries its own frame. A flat fill appears while art is unavailable,
            // keeping the grid legible offline without drawing a second rim.
            Background = Skin.SurfaceRaised;
            BorderBrush = Brushes.Transparent;
            BorderThickness = new Thickness(0);
            SnapsToDevicePixels = true;
            Cursor = Cursors.Hand;

            // Border does not clip a child to its corner radius: the clip has to be set on the
            // element itself, and the element's size is known here (the tile is fixed-size).
            Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 6, 6);

            var grid = new Grid();
            _grid = grid;
            _paper = BuildPaper();
            grid.Children.Add(_paper);

            _image = new Image { Stretch = Stretch.UniformToFill, SnapsToDevicePixels = true };
            // The decoder already downscaled to the tile's width, so this only covers the last
            // fraction of a pixel: HighQuality here is a filter choice, not a second resample.
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
            grid.Children.Add(_image);
            Child = grid;

            MouseEnter += (s, e) => Hover?.Invoke(this);
            MouseLeave += (s, e) => Leave?.Invoke(this);
            // A card is a picture of a card; the rules are printed on it in 8pt. Clicking is how a
            // player asks to read them, so the tile is a button and the panel owns what it opens.
            MouseLeftButtonUp += (s, e) => { e.Handled = true; Activate?.Invoke(this); };
        }

        /// <summary>Raised when the pointer arrives — the panel answers with the golden render
        /// beside the tile, after a pause long enough that crossing the wall does not flash a
        /// preview of every card on the way.</summary>
        internal event Action<CardTile> Hover;
        internal event Action<CardTile> Leave;

        /// <summary>Raised on click: the panel opens the card's detail sheet.</summary>
        internal event Action<CardTile> Activate;

        // Use the illustration separately when the printed stats or language are out of date.
        private UIElement BuildPaper()
        {
            var layout = new Grid { ClipToBounds = true };
            RenderOptions.SetBitmapScalingMode(_illustration, BitmapScalingMode.HighQuality);
            layout.Children.Add(_illustration);
            if (Width < 58) return layout;

            bool large = Width >= 200;
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Width * .05, 0, Width * .05, 0) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            _illustration.Height = Math.Round(Height * (Width < 100 ? .54 : _card.IsHero ? .64 : .49));
            Grid.SetRow(copy, 1);
            layout.Children.Add(copy);
            var name = new TextBlock { Text = _card.Name, FontSize = Math.Clamp(Width * .088, 11, 20),
                FontWeight = FontWeights.SemiBold, Foreground = _golden ? Skin.Accent : Skin.Text };
            copy.Children.Add(new Viewbox { Child = name, StretchDirection = StretchDirection.DownOnly });
            string tier = _card.Tier is int t ? t + " 级" : _card.IsTrinket
                ? (_card.TrinketTier == "greater" ? "大饰品" : "小饰品") : _card.TypeName;
            string stats = _card.CurrentStats(_golden);
            if (_card.IsHero && _card.Health is int health) stats = health + " 生命";
            else if (!_card.IsMinion && _card.Attack == 0 && _card.Health == 0)
            {
                int? cost = _golden ? _card.GoldenCost : _card.Cost;
                stats = cost > 0 ? cost + " 费" : "";
            }
            string meta = (_golden ? "金色 · " : large ? "普通 · " : "") + tier
                + (string.IsNullOrEmpty(stats) ? "" : " · " + stats);
            copy.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(0, large ? 6 : 2, 0, 0), Child = new TextBlock { Text = meta,
                    FontSize = large ? 14 : 11, Foreground = Skin.Accent } });
            if (Width >= 100 && !string.IsNullOrEmpty(_card.CurrentRules(_golden)))
            {
                double line = large ? 20 : 14;
                double room = Height - _illustration.Height - name.FontSize * 1.5 - (large ? 48 : 30);
                copy.Children.Add(new TextBlock { Text = _card.CurrentRules(_golden), FontSize = large ? 14 : 10.5,
                    Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap, LineHeight = line,
                    MaxHeight = Math.Max(1, Math.Floor(room / line)) * line,
                    TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, large ? 9 : 4, 0, 0) });
            }
            return layout;
        }

        internal void SetGiftOverlay(string condition)
        {
            // Fade entirely within the illustration, above the card's printed name.
            var shade = new LinearGradientBrush { StartPoint = new Point(.5, 0), EndPoint = new Point(.5, 1) };
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(244, 0, 0, 0), 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(186, 0, 0, 0), .43));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            shade.Freeze();
            var overlay = new Grid { Background = shade, IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Top, Height = Height * .34 };
            var band = new DockPanel { VerticalAlignment = VerticalAlignment.Top,
                Height = Math.Min(33, Height * .19), Margin = new Thickness(2, 3, 2, 0) };
            var diameter = Math.Clamp(Math.Floor(Width * .18), 19, 25);
            void End(string text, Dock edge)
            {
                var badge = new Border { Width = diameter, Height = diameter, CornerRadius = new CornerRadius(diameter / 2),
                    Background = Skin.Alpha(Skin.Gold, 0x22), BorderBrush = Skin.Alpha(Skin.Gold, 0x99),
                    BorderThickness = new Thickness(1), Margin = new Thickness(2, 0, 2, 0),
                    Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(1),
                        Child = new TextBlock { Text = text, FontFamily = new FontFamily("Segoe UI"), FontSize = 14,
                            FontWeight = FontWeights.Bold, Foreground = Skin.Accent } } };
                DockPanel.SetDock(badge, edge);
                band.Children.Add(badge);
            }
            End(_card.GiftMinTurn?.ToString() ?? "?", Dock.Left);
            End(_card.GiftMaxTurn?.ToString() ?? "∞", Dock.Right);
            string label = (condition ?? "任意随从").Replace("，稀有", "").Replace("本局已弃牌，效果随弃牌数变化", "本局已弃牌")
                .Replace("一星、无发动效果的随从", "一星非发动随从").Replace("进击随从更常出现", "进击优先");
            var size = Width < 136 ? 11 : 12;
            double limit = Math.Max(42, Width - 2 * diameter - 10);
            if (label.Length * size > limit && label.EndsWith("随从", StringComparison.Ordinal))
                label = label[..^2] + "\n随从";
            var copy = new TextBlock { Text = label, TextAlignment = TextAlignment.Center, Foreground = Skin.Text,
                FontWeight = FontWeights.SemiBold, FontSize = size, TextWrapping = TextWrapping.Wrap,
                Width = Math.Max(limit, Math.Ceiling(label.Length / 2.0) * size + 3) };
            band.Children.Add(new Viewbox { Child = copy, StretchDirection = StretchDirection.DownOnly });
            overlay.Children.Add(band);
            _grid.Children.Add(overlay);
        }

        /// <summary>Idempotent, so the panel may call it every time the tile scrolls into the window.</summary>
        public void Load()
        {
            if (_image.Source != null || _illustration.Background != null || _cancel != null) return;
            LoadCore();
        }

        private async void LoadCore()
        {
            _cancel?.Cancel();
            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;

            try
            {
                int pixels = (int)Math.Round(Width * VisualTreeHelper.GetDpi(this).DpiScaleX);
                var (bitmap, illustrated) = await SpellFace.LoadAsync(_art, _card, pixels, _golden, token);
                if (token.IsCancellationRequested || bitmap == null) return;
                _image.Source = illustrated ? null : bitmap;
                _illustration.Background = illustrated ? new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center } : null;
                _illustration.Visibility = illustrated ? Visibility.Visible : Visibility.Collapsed;
                _paper.Visibility = illustrated ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (OperationCanceledException) { }
            catch (Exception) { /* a tile that cannot load keeps its paper */ }
            finally { if (_cancel?.Token == token) _cancel = null; }
        }

        /// <summary>The card this tile draws — the panel matches a finished download to its tile by
        /// this, not by position.</summary>
        public Card Card => _card;

        /// <summary>
        /// Asks for the picture again, keeping the current one until the new one is ready: the only
        /// reason to do this is that a better file (the Chinese render) arrived, and a tile that
        /// blinked to paper to show it would be a worse trade than a moment of English art.
        /// </summary>
        internal void Refresh()
        {
            LoadCore();
        }

        /// <summary>Called when the tile leaves the viewport's neighbourhood.</summary>
        public void Unload()
        {
            _cancel?.Cancel();
            _cancel = null;
            // Let go of the bitmap: the loader's LRU still has it, so scrolling back is instant, but
            // a long list does not keep four hundred frozen frames alive in the visual tree.
            _image.Source = null;
            _illustration.Background = null;
            _illustration.Visibility = Visibility.Collapsed;
            _paper.Visibility = Visibility.Visible;
        }
    }
}
