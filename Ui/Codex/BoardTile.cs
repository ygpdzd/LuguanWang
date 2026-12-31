using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LuguanWang.Art;
using LuguanWang.Data;

namespace LuguanWang.Ui.Codex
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
        private static readonly object WindFramesLock = new object();
        private static ImageSource[][] _windFrames;

        private readonly Card _card;
        private readonly ArtLoader _art;
        private readonly Image _artImage;
        private readonly Canvas _artCanvas;
        private readonly double _cw, _ch;       // the full canvas, rendered under this tile
        private CancellationTokenSource _cancel;
        private bool _retryMissingArt;

        public BoardTile(Card card, ArtLoader art, double width, int? attack = null, int? health = null,
            IEnumerable<string> keywords = null, bool golden = false, bool compact = false)
        {
            _card = card;
            _art = art;
            Background = Brushes.Transparent;  // the whole cropped card accepts hover, including transparent art edges
            UseLayoutRounding = true;           // whole-pixel placement: small tiles go soft otherwise
            // Keyword layers extend beyond the portrait and gems. Reserve their full bounds in
            // opponent boards; codex tiles keep the tighter crop used by the card wall.
            bool combat = keywords != null || golden;
            double cropX = compact ? 51 : combat ? 29 : 74, cropY = combat ? 62 : 93;
            double cropW = compact ? 228 : combat ? 272 : CropW, cropH = combat ? 328 : CropH;
            _cw = width * 307.0 / cropW;
            _ch = Math.Round(_cw * 404 / 307.0);
            Width = width;
            Height = Math.Round(width * cropH / cropW);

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
                Margin = new Thickness(-cropX / 307.0 * _cw, -cropY / 404.0 * _ch, 0, 0),
                Clip = new RectangleGeometry(new Rect(cropX / 307.0 * _cw, cropY / 404.0 * _ch,
                    cropW / 307.0 * _cw, cropH / 404.0 * _ch))
            };

            var active = keywords?.Distinct().ToArray() ?? Array.Empty<string>();
            if (active.Contains("嘲讽")) canvasGrid.Children.Add(Full(Load(golden ? "taunt-gold.png" : "taunt.png")));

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
            if (compact)
                artClip.Children.Add(new TextBlock { Text = "?", Foreground = Skin.Muted, FontSize = 11,
                    Width = 24, Height = 16, TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(cx - 12, cy - 8, 0, 0), IsHitTestVisible = false });
            artClip.Children.Add(_artCanvas);
            canvasGrid.Children.Add(artClip);

            if (active.Contains("潜行")) canvasGrid.Children.Add(Full(Load("stealth.png")));
            canvasGrid.Children.Add(Full(golden ? Load("frame-gold.png") : (_frame ??= Load("frame.png"))));
            if (active.Contains("复生")) canvasGrid.Children.Add(Full(Load("reborn.png")));
            if (active.Contains("圣盾"))
            {
                var shield = Full(Load("divine-shield.png"));
                if (compact) { shield.RenderTransformOrigin = new Point(0.54, 0.5); shield.RenderTransform = new ScaleTransform(0.83, 1); }
                canvasGrid.Children.Add(shield);
            }
            if (active.Contains("坚韧")) canvasGrid.Children.Add(Full(Load("resilient.png")));
            canvasGrid.Children.Add(Full(_gemAttack ??= Load("gem-attack.png")));
            canvasGrid.Children.Add(Full(_gemHealth ??= Load("gem-health.png")));
            if (active.Contains("剧毒")) canvasGrid.Children.Add(Full(Load("poisonous.png")));
            else if (active.Contains("烈毒")) canvasGrid.Children.Add(Full(Load("venomous.png")));
            else if (active.Contains("亡语")) canvasGrid.Children.Add(Full(Load("deathrattle.png")));
            if (active.Contains("风怒") || active.Contains("超级风怒"))
                AddWindfury(canvasGrid);
            // The numbers ride on the gems' measured centres, sized to the gem.
            if ((attack ?? _card?.Attack) is int atk) canvasGrid.Children.Add(Number(atk, AttackCx * _cw, (AttackCy + NumDy) * _ch));
            if ((health ?? _card?.Health) is int hp) canvasGrid.Children.Add(Number(hp, HealthCx * _cw, (HealthCy + NumDy) * _ch));

            Children.Add(canvasGrid);
        }

        public Card Card => _card;

        /// <summary>Idempotent, like every tile's load: the pump may call it on every pass.</summary>
        public void Load()
        {
            if (_card == null || _artImage.Source != null || _cancel != null) return;
            LoadCore();
        }

        public void RetryMissingArt()
        {
            if (_artImage.Source != null) return;
            if (_cancel != null) _retryMissingArt = true;
            else Load();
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
            finally
            {
                if (_cancel?.Token == token)
                {
                    _cancel = null;
                    bool retry = _retryMissingArt;
                    _retryMissingArt = false;
                    if (retry && IsLoaded && _artImage.Source == null) Load();
                }
            }
        }

        public void Unload()
        {
            _cancel?.Cancel();
            _cancel = null;
            _retryMissingArt = false;
            _artImage.Source = null;
        }

        /// <summary>A better art file (the frameless original) landed after this tile drew its
        /// framed fallback: drop the old picture and take the one now in the loader's cache.</summary>
        public void Refresh()
        {
            if (_card != null) LoadCore();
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

        /// <summary>The game's idle prefab scrolls the FX_Wind1 texture over two fixed meshes.
        /// Pre-rendered UV frames reproduce that motion; no card-layer translation is involved.</summary>
        private void AddWindfury(Grid canvasGrid)
        {
            var frames = WindFrames();
            if (frames == null) return;

            var curls = new Image[2];
            for (int i = 0; i < curls.Length; i++)
            {
                var curl = new Image
                {
                    Source = frames[i][0],
                    Width = 200.0 / 307 * _cw,
                    Height = 185.0 / 404 * _ch,
                    Stretch = Stretch.Fill,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(70.0 / 307 * _cw, 105.0 / 404 * _ch, 0, 0),
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(curl, BitmapScalingMode.HighQuality);
                curls[i] = curl;
                canvasGrid.Children.Add(curl);
            }

            var clock = new Stopwatch();
            var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
            timer.Tick += (s, e) =>
            {
                double seconds = clock.Elapsed.TotalSeconds;
                curls[0].Source = frames[0][(int)(seconds * 20) % frames[0].Length];
                curls[1].Source = frames[1][(int)(seconds * 20) % frames[1].Length];
            };
            canvasGrid.Loaded += (s, e) => { clock.Restart(); timer.Start(); };
            canvasGrid.Unloaded += (s, e) => { timer.Stop(); clock.Stop(); };
        }

        private static ImageSource[][] WindFrames()
        {
            lock (WindFramesLock)
            {
                if (_windFrames != null) return _windFrames;
                var result = new ImageSource[2][];
                for (int curl = 0; curl < 2; curl++)
                {
                    var atlas = Load($"windfury-curl-{curl + 1}.png") as BitmapSource;
                    if (atlas == null) return null;
                    int count = curl == 0 ? 140 : 160;
                    result[curl] = new ImageSource[count];
                    for (int i = 0; i < count; i++)
                    {
                        var frame = new CroppedBitmap(atlas,
                            new Int32Rect((i % 10) * 200, (i / 10) * 185, 200, 185));
                        frame.Freeze();
                        result[curl][i] = frame;
                    }
                }
                return _windFrames = result;
            }
        }

        private static string FormatNumber(int value)
        {
            if (Math.Abs((long)value) >= 1000000) return (value / 1000000d).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "M";
            if (Math.Abs((long)value) >= 1000) return (value / 1000d).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "K";
            return value.ToString();
        }

        private OutlinedText Number(int value, double cx, double cy)
        {
            double gemPx = GemW * _cw;
            string label = FormatNumber(value);
            double size = _cw < 65 ? Math.Min(10, 18.0 / Math.Max(2, label.Length * 0.57)) : Math.Max(11, Math.Round(gemPx * 0.64));
            var text = new OutlinedText(label, size)
            {
                IsHitTestVisible = false
            };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = text.DesiredSize.Width, h = text.DesiredSize.Height;
            // Keep the two stat labels separate even for adjacent four-digit K/M numbers.
            if (label.Length >= 4 && w > (HealthCx - AttackCx) * _cw - 2)
            {
                text = new OutlinedText(label, size * Math.Max(.55, ((HealthCx - AttackCx) * _cw - 3) / w))
                    { IsHitTestVisible = false };
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                w = text.DesiredSize.Width;
                h = text.DesiredSize.Height;
            }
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
