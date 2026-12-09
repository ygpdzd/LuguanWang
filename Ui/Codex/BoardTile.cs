using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using TantrumsOverlay.Art;
using TantrumsOverlay.Data;

namespace TantrumsOverlay.Ui.Codex
{
    /// <summary>
    /// A minion as it stands on the board, built from the game's own layer assets: the orig art
    /// clipped to the frame's oval window, the portrait frame over it, and the attack and health
    /// gems — all three are the game's original PNGs (307×404 canvases, art measured from the
    /// frame's own alpha), so the tile reads exactly like the board, not like an imitation.
    ///
    /// <para>Measured from the shipped assets (flood fill of the frame's transparent hole):
    /// oval window centre (166, 208), radii 74 × 100 of the 307 × 404 canvas; attack gem
    /// centroid (110, 275), health gem centroid (221, 277). The numbers the game prints on the
    /// gems are white and bold with a soft dark shadow here, scaled with the tile.</para>
    ///
    /// <para>The assets' canvases carry wide transparent margins around the drawing (the content
    /// of all three layers lives in x 75–250, y 94–326), so the tile crops itself to that box:
    /// <see cref="CodexPanel"/> lays the crop out by <see cref="CropW"/> × <see cref="CropH"/>,
    /// and everything inside still computes on the full 307 × 404 canvas, shifted and clipped
    /// so nothing outside the crop is drawn.</para>
    ///
    /// <para>Implements <see cref="ITile"/> so the viewport pump decodes only what is on screen,
    /// exactly as for the wall and the list.</para>
    /// </summary>
    internal sealed class BoardTile : Grid, ITile
    {
        // Fractions of the 307×404 canvas, measured from the shipped PNGs.
        private const double HoleCx = 166 / 307.0, HoleCy = 208 / 404.0;
        private const double HoleRx = 74 / 307.0, HoleRy = 100 / 404.0;
        private const double AttackCx = 110.3 / 307.0, AttackCy = 275.2 / 404.0;
        private const double HealthCx = 221.3 / 307.0, HealthCy = 276.6 / 404.0;
        private const double GemW = 58 / 307.0;                     // the wider (attack) gem
        private const double NumDy = 6 / 404.0;                     // the numbers sit just low of centre

        // The drawing's own box on the 307×404 canvas (1px inside the measured 75–250 / 94–326):
        // what the tile shows and what the wall lays its cells out by.
        public const double CropW = 177, CropH = 234;
        private const double CropL = 74 / 307.0, CropT = 93 / 404.0;
        private const double CropR = (74 + CropW) / 307.0, CropB = (93 + CropH) / 404.0;

        private static ImageSource _frame, _gemAttack, _gemHealth;

        private readonly Card _card;
        private readonly ArtLoader _art;
        private readonly Image _artImage;
        private readonly Canvas _artCanvas;
        private readonly double _cw, _ch;       // the full canvas, rendered under this tile
        private CancellationTokenSource _cancel;

        public BoardTile(Card card, ArtLoader art, double width)
        {
            _card = card;
            _art = art;
            UseLayoutRounding = true;           // whole-pixel placement: small tiles go soft otherwise
            // `width` is the crop's width; the canvas behind it is correspondingly larger.
            _cw = width * 307.0 / CropW;
            _ch = Math.Round(_cw * 404 / 307.0);
            Width = width;
            Height = Math.Round(width * CropH / CropW);

            double cx = HoleCx * _cw, cy = HoleCy * _ch;
            double rx = HoleRx * _cw, ry = HoleRy * _ch;

            // The canvas, shifted so the crop box lands exactly on the tile's bounds and
            // clipped to it — the transparent margins of the assets are never drawn.
            var canvasGrid = new Grid
            {
                Width = _cw,
                Height = _ch,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(-CropL * _cw, -CropT * _ch, 0, 0),
                Clip = new RectangleGeometry(new Rect(CropL * _cw, CropT * _ch,
                    CropR * _cw - CropL * _cw, CropB * _ch - CropT * _ch))
            };

            // The art, cropped to the frame's oval window and centred in it.
            _artCanvas = new Canvas();
            _artImage = new Image
            {
                Stretch = Stretch.Uniform,          // cover dims set per bitmap, centred on the hole
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            RenderOptions.SetBitmapScalingMode(_artImage, BitmapScalingMode.HighQuality);
            _artCanvas.Children.Add(_artImage);

            var artClip = new Grid
            {
                Clip = new EllipseGeometry(new Point(cx, cy), rx, ry),
                Background = Brushes.Transparent
            };
            artClip.Children.Add(_artCanvas);
            canvasGrid.Children.Add(artClip);

            canvasGrid.Children.Add(Full(_frame ??= Load("frame.png")));
            canvasGrid.Children.Add(Full(_gemAttack ??= Load("gem-attack.png")));
            canvasGrid.Children.Add(Full(_gemHealth ??= Load("gem-health.png")));

            // The numbers ride on the gems' measured centres, sized to the gem.
            if (_card.Attack is int atk) canvasGrid.Children.Add(Number(atk, AttackCx * _cw, (AttackCy + NumDy) * _ch));
            if (_card.Health is int hp) canvasGrid.Children.Add(Number(hp, HealthCx * _cw, (HealthCy + NumDy) * _ch));

            Children.Add(canvasGrid);
        }

        public Card Card => _card;

        /// <summary>Idempotent, like every tile's load: the pump may call it on every pass.</summary>
        public void Load()
        {
            if (_artImage.Source != null || _cancel != null) return;
            LoadCore();
        }

        private async void LoadCore()
        {
            _cancel?.Cancel();
            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;

            try
            {
                int pixels = (int)Math.Round(HoleRx * 2 * _cw * VisualTreeHelper.GetDpi(this).DpiScaleX);
                var bitmap = await _art.GetArtAsync(_card, pixels, token);
                if (token.IsCancellationRequested || bitmap == null) return;

                // Cover the oval window, centred — the game's own behaviour: the painting fills
                // the window edge to edge and the oval crops what falls outside. Shrinking it
                // instead leaves black inside the frame, which reads as a broken picture.
                double boxW = HoleRx * 2 * _cw, boxH = HoleRy * 2 * _ch;
                double scale = Math.Max(boxW / bitmap.Width, boxH / bitmap.Height);
                double w = Math.Ceiling(bitmap.Width * scale), h = Math.Ceiling(bitmap.Height * scale);
                _artImage.Source = bitmap;
                _artImage.Width = w;
                _artImage.Height = h;
                Canvas.SetLeft(_artImage, HoleCx * _cw - w / 2);
                Canvas.SetTop(_artImage, HoleCy * _ch - h / 2);
            }
            catch (OperationCanceledException) { }
            catch (Exception) { /* a tile that cannot load keeps its paper */ }
            finally { _cancel = null; }
        }

        public void Unload()
        {
            _cancel?.Cancel();
            _cancel = null;
            _artImage.Source = null;
        }

        /// <summary>A better art file (the frameless original) landed after this tile drew its
        /// framed fallback: drop the old picture and take the one now in the loader's cache.</summary>
        public void Refresh()
        {
            Unload();
            Load();
        }

        private Image Full(ImageSource source)
        {
            var image = new Image
            {
                Source = source,
                Width = _cw,
                Height = _ch,
                Stretch = Stretch.Fill,             // the asset's own canvas, 1:1
                IsHitTestVisible = false
            };
            // The frame and gems are 307×404 assets drawn at a third of that here; WPF's default
            // bilinear sampling turns those edges to mush, so these get the high-quality path.
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        private OutlinedText Number(int value, double cx, double cy)
        {
            double gemPx = GemW * _cw;
            var text = new OutlinedText(value.ToString(), Math.Max(11, Math.Round(gemPx * 0.64)))
            {
                IsHitTestVisible = false
            };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = text.DesiredSize.Width, h = text.DesiredSize.Height;
            double left = cx - w / 2, top = cy - h / 2;
            // After measure the text may still be laid out by the parent; margins place it.
            text.HorizontalAlignment = HorizontalAlignment.Left;
            text.VerticalAlignment = VerticalAlignment.Top;
            text.Margin = new Thickness(Math.Max(0, left), Math.Max(0, top), 0, 0);
            return text;
        }

        /// <summary>
        /// The game paints its gem numbers white with a dark rim so they survive any background;
        /// there is no digit asset in the toolkit to copy, so the rim is drawn for real: the
        /// glyph geometry stroked in black under the white fill — an outline, not a blur halo.
        /// </summary>
        private sealed class OutlinedText : FrameworkElement
        {
            private readonly string _text;
            private readonly double _size;
            private FormattedText _ft;

            public OutlinedText(string text, double size)
            {
                _text = text;
                _size = size;
            }

            private FormattedText Format()
            {
                if (_ft != null) return _ft;
                _ft = new FormattedText(_text, System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(Skin.Face, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    _size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                return _ft;
            }

            private double Pad => _size * 0.08;     // the thin stroke bleeds past the glyph box

            protected override Size MeasureOverride(Size availableSize)
            {
                var ft = Format();
                return new Size(Math.Ceiling(ft.Width + Pad * 2), Math.Ceiling(ft.Height + Pad * 2));
            }

            protected override void OnRender(DrawingContext dc)
            {
                var ft = Format();
                var origin = new Point(Pad, Pad);
                var geo = ft.BuildGeometry(origin);
                if (geo != null)
                    dc.DrawGeometry(null, new Pen(Brushes.Black, _size * 0.08) { LineJoin = PenLineJoin.Round }, geo);
                dc.DrawText(ft, origin);
            }
        }

        private static ImageSource Load(string name)
        {
            try
            {
                var uri = new Uri(Path.Combine(AppContext.BaseDirectory, "data", "board", name), UriKind.Absolute);
                var bmp = new BitmapImage(uri);
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }
    }
}
