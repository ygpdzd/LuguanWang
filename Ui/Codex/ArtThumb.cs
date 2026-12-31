using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LuguanWang.Art;
using LuguanWang.Data;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// One list row's thumbnail (or one card-view tile): the card's orig art — the unframed
    /// illustration — drawn square, centred.
    ///
    /// <para>The cover crop is done by hand rather than by Stretch.UniformToFill: WPF anchors
    /// that mode's overflow at the top-left, so a landscape fallback render in a square thumb
    /// showed its top band and read as "the picture sits wrong". Here the loaded bitmap's size
    /// is known, the cover scale is computed, and the image is centred in a clipping box — the
    /// crop comes off both edges equally.</para>
    ///
    /// <para>`oval` clips the tile to an ellipse, the shape a minion wears on the board. Loads
    /// and unloads exactly like a CardTile, driven by the panel's viewport pump.</para>
    /// </summary>
    internal sealed class ArtThumb : Border, ITile
    {
        private readonly Card _card;
        private readonly ArtLoader _art;
        private readonly bool _oval;
        private readonly Grid _clipper;
        private readonly Image _image;
        private CancellationTokenSource _cancel;

        public ArtThumb(Card card, ArtLoader art, double size, bool oval = false)
        {
            _card = card;
            _art = art;
            _oval = oval;

            Width = size;
            Height = size;
            Background = Skin.Alpha(Skin.Gold, 0x12);
            BorderBrush = Skin.Alpha(Skin.Gold, 0x30);
            BorderThickness = new Thickness(1);
            SnapsToDevicePixels = true;

            _image = new Image
            {
                Stretch = Stretch.Uniform,          // exact cover size is set once the bitmap lands
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

            _clipper = new Grid { ClipToBounds = true, Background = Brushes.Transparent };
            _clipper.Children.Add(_image);
            Child = _clipper;

            ApplyShape();
            SizeChanged += (s, e) => ApplyShape();
        }

        public Card Card => _card;

        /// <summary>Idempotent, like the wall tile's load: the pump may call it on every pass.</summary>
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
                var bitmap = await _art.GetArtAsync(_card, pixels, token);
                if (token.IsCancellationRequested) return;

                if (bitmap != null)
                {
                    _image.Source = bitmap;
                    ApplyCover(bitmap);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { /* a thumb that cannot load keeps its paper */ }
            finally { if (_cancel?.Token == token) _cancel = null; }
        }

        /// <summary>Scales the bitmap to cover the box and centres it, so whatever the source's
        /// aspect the crop is symmetric — the board-portrait look, not the top-left band.</summary>
        private void ApplyCover(ImageSource bitmap)
        {
            double boxW = _clipper.ActualWidth > 0 ? _clipper.ActualWidth : Width;
            double boxH = _clipper.ActualHeight > 0 ? _clipper.ActualHeight : Height;
            if (boxW <= 0 || boxH <= 0 || bitmap.Width <= 0 || bitmap.Height <= 0) return;

            double scale = Math.Max(boxW / bitmap.Width, boxH / bitmap.Height);
            _image.Width = Math.Ceiling(bitmap.Width * scale);
            _image.Height = Math.Ceiling(bitmap.Height * scale);
        }

        private void ApplyShape()
        {
            if (Width <= 0 || Height <= 0) return;

            if (_oval)
            {
                // The board portrait: one ellipse, plus a gold ring so the oval reads as a unit
                // against the panel rather than as a punched hole.
                _clipper.Clip = new EllipseGeometry(new Rect(0, 0, Width, Height));
                BorderBrush = Skin.Alpha(Skin.GoldHot, 0x55);
            }
            else
            {
                _clipper.Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 5, 5);
            }
        }

        public void Unload()
        {
            _cancel?.Cancel();
            _cancel = null;
            _image.Source = null;
            _image.Width = double.NaN;
            _image.Height = double.NaN;
        }

        /// <summary>The frameless original arrived after this thumb drew its fallback: take the
        /// cached picture, which also re-runs the centred cover fit for the new aspect.</summary>
        public void Refresh()
        {
            if (_card != null) LoadCore();
        }
    }
}
