using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LuguanWang.Art;
using LuguanWang.Data;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// The codex in a window of its own — what the tray opens, what the HUD's 图鉴 pill opens, and
    /// what the screenshot mode draws.
    ///
    /// Deliberately a normal window rather than an overlay panel: a card wall is read, scrolled and
    /// searched, and none of that belongs squeezed between two HUD blocks. In match mode it lives
    /// behind the 图鉴 pill (HideOnClose — closing it folds it back instead of quitting), on the
    /// desktop it is just this.
    /// </summary>
    internal sealed class CodexWindow : Window
    {
        private readonly Border _root;
        private readonly CodexPanel _panel;

        private readonly ArtLoader _art;

        /// <summary>Match mode: closing folds the codex away for the pill to reopen, rather than
        /// shutting the tool down (the HUD blocks keep running).</summary>
        public bool HideOnClose;

        public CodexWindow(CardStore store, ArtLoader art, bool compact = false, bool watchMatch = true)
        {
            _art = art;
            Closed += (s, e) => LuguanWang.Diag.Log.Write(
                "codex closed: " + _art.Decodes + " decodes, " + _art.Fetches + " fetched, "
                + _art.CachedCount + " cached, " + CardTile.Created + " tiles built");

            Title = "炉管王 · 图鉴";
            Width = 1320;
            Height = 880;
            MinWidth = compact ? 320 : 720;     // the strip shape shot-checks down to its HUD width
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.Black;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            _panel = new CodexPanel(store, art, compact: compact, watchMatch: watchMatch);
            _root = new Border
            {
                Background = Skin.Paper,   // the game's carved oak, edge to edge
                Child = _panel
            };
            Content = _root;

            Closing += (s, e) =>
            {
                _panel.HideGhost();   // the preview is its own window; it would outlive a folded codex
                if (!HideOnClose) return;
                e.Cancel = true;
                Hide();
            };
            Closed += (s, e) => _panel.Dispose();

            // HideOnClose above calls Hide() rather than Close(), and the tray can fold the codex
            // without either event. Visibility is the one signal every path shares.
            IsVisibleChanged += (s, e) =>
            {
                if (e.NewValue is bool visible && !visible) _panel.HideGhost();
            };

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                // The sheet is dismissed first: one press of Escape should not both close the card
                // the player was reading and quit the tool.
                if (_panel.DismissOverlay()) { e.Handled = true; return; }
                if (HideOnClose) Hide();
                else Close();
            };
        }

        public CodexPanel Panel => _panel;

        /// <summary>
        /// Match mode: instead of a centred desktop window, the codex pins over the game's right
        /// blank column — full height, about a quarter of the board wide. The normal window
        /// minimums are lowered here: a pinned panel is a strip, not a desk window, and 720 was
        /// the answer to a question this shape does not ask. Topmost keeps it above the game;
        /// covering that column is the point (it is the board's dead space, not a click target).
        /// </summary>
        public void PinOverGame(double gx, double gy, double gw, double gh)
        {
            MinWidth = 340;
            MinHeight = 420;
            Width = Math.Clamp(gw * 0.26, 340, 640);
            Height = Math.Max(MinHeight, gh);
            Left = gx + gw - Width;
            Top = gy;
            Topmost = true;
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        }

        /// <summary>
        /// Draws the window's content into a PNG through the render tree, not the screen — so it
        /// works on a machine with no game, no foreground, and no display session to speak of, and
        /// captures exactly the pixels WPF composed rather than what a screenshot grabbed.
        /// </summary>
        public void SaveShot(string path)
        {
            _root.Measure(new Size(_root.ActualWidth, _root.ActualHeight));
            _root.Arrange(new Rect(0, 0, _root.ActualWidth, _root.ActualHeight));
            _root.UpdateLayout();

            int w = (int)Math.Round(_root.ActualWidth);
            int h = (int)Math.Round(_root.ActualHeight);
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(_root);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            string full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            using (var stream = File.Create(full)) encoder.Save(stream);
            Console.WriteLine("codex shot: " + full + " (" + w + "x" + h + ")");
            try
            {
                LuguanWang.Diag.Log.Write("codex ready: "
                    + Math.Round((DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds)
                    + " ms from process start");
            }
            catch { }
        }
    }
}
