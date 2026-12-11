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

        /// <summary>What a card looks like before (or instead of) its art: name, and the one line
        /// that tells two same-named cards apart.</summary>
        private UIElement BuildPaper()
        {
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0)
            };
            stack.Children.Add(new TextBlock
            {
                Text = _card.Name,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                MaxHeight = 72
            });

            // The one line that tells two same-named cards apart: the type, and the number that
            // decides where you meet it — tavern tier for minions, cost for everything else.
            string detail = _card.IsTrinket
                ? (string.Equals(_card.TrinketTier, "greater", StringComparison.OrdinalIgnoreCase) ? "大饰品" : "小饰品")
                : _card.TypeName;
            if (_card.Tier is int tier) detail += " · " + tier + " 级";
            else if (_card.Cost is int cost && cost > 0) detail += " · " + cost + " 费";

            stack.Children.Add(new TextBlock
            {
                Text = detail,
                FontSize = 10,
                Foreground = Skin.Muted,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0)
            });

            return stack;
        }

        /// <summary>
        /// A note pinned to the bottom of the picture, in two lines: for a Dark Gift, the turns it
        /// can be offered in and the minion it is meant for. Neither fact is on the card face, and
        /// both decide whether the offer is worth taking, so they are printed where the reader is
        /// already looking — over the art's bottom edge, which on these spells carries nothing.
        ///
        /// <para>A gradient rather than a bar: the picture fades into the note instead of being cut
        /// by a rectangle, and the top of the art — where the gift's name is printed — stays whole.</para>
        /// </summary>
        internal void SetNote(string head, string tail)
        {
            if (string.IsNullOrEmpty(head) && string.IsNullOrEmpty(tail)) return;

            var lines = new StackPanel { Margin = new Thickness(9, 0, 9, 0) };
            if (!string.IsNullOrEmpty(head))
                lines.Children.Add(new TextBlock
                {
                    Text = head,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Skin.Accent,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            if (!string.IsNullOrEmpty(tail))
                lines.Children.Add(new TextBlock
                {
                    Text = tail,
                    FontSize = 9.5,
                    Foreground = Skin.Text,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextWrapping = TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

            // 0x08,0x05,0x04 is the panel's own near-black: the note reads as the card's shadow,
            // not as a second UI layer sitting on top of it.
            var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x08, 0x05, 0x04), 0.0));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xB4, 0x08, 0x05, 0x04), 0.45));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, 0x08, 0x05, 0x04), 1.0));
            fade.Freeze();

            // A fixed height, not "as tall as the text": inside a bottom-aligned Grid cell the note
            // was being arranged a few pixels short, and the second line's descenders were the part
            // that fell outside the tile's rounded clip.
            var band = new Border
            {
                Height = 56,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = fade,
                BorderBrush = Skin.Alpha(Skin.Gold, 0x2E),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 8, 0, 16),
                IsHitTestVisible = false,
                Child = lines
            };
            _grid.Children.Add(band);
        }

        /// <summary>Idempotent, so the panel may call it every time the tile scrolls into the window.</summary>
        public void Load()
        {
            if (_image.Source != null || _cancel != null) return;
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
                var bitmap = _golden ? await _art.GetGoldenAsync(_card, pixels, token)
                    ?? await _art.GetAsync(_card, pixels, token)
                    : await _art.GetAsync(_card, pixels, token);
                if (token.IsCancellationRequested) return;

                if (bitmap != null)
                {
                    _image.Source = bitmap;
                    _paper.Visibility = Visibility.Collapsed;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { /* a tile that cannot load keeps its paper */ }
            finally { _cancel = null; }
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
            if (_cancel != null) return;   // a load is already in flight; it will land on its own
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
        }
    }
}
