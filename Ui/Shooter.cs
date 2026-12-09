using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TantrumsOverlay.Ui
{
    /// <summary>
    /// Renders the panels to a PNG without a game and without a screen.
    ///
    /// This is the project's answer to "does it look right": the same <see cref="DemoHud"/> used live
    /// is measured, arranged and drawn into a bitmap over a stand-in backdrop, so a panel that is
    /// misaligned or unreadable can be seen (and diffed) on a machine that has no Hearthstone
    /// installed — and so a regression in the skin shows up as a picture in a build log rather than
    /// in a player's screenshot.
    ///
    /// Usage: TantrumsOverlay.exe --shot out.png [width] [height]
    /// </summary>
    internal static class Shooter
    {
        public static int Run(string[] args)
        {
            string path = args.Length > 1 ? args[1] : "overlay.png";
            int width = args.Length > 2 && int.TryParse(args[2], out int w) ? w : 1600;
            int height = args.Length > 3 && int.TryParse(args[3], out int h) ? h : 900;

            try
            {
                // Creating the Application is what gives a visual tree its dispatcher and resource
                // system; without it RenderTargetBitmap renders a blank frame.
                if (Application.Current == null) new Application();

                var root = new Grid { Width = width, Height = height, Background = Brushes.Black };
                root.Children.Add(Backdrop.Build(width, height));
                root.Children.Add(new DemoHud());

                root.Measure(new Size(width, height));
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();

                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                string full = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                using (var stream = File.Create(full)) encoder.Save(stream);

                Console.WriteLine("shot: " + full + " (" + width + "x" + height + ")");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("shot failed: " + ex);
                return 1;
            }
        }
    }
}
