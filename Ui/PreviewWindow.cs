using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TantrumsOverlay.Ui;

namespace TantrumsOverlay.Ui
{
    /// <summary>
    /// The panels on their own, in a normal window, with no game attached.
    ///
    /// This exists because a click-through overlay is, by construction, impossible to look at when
    /// the game is not running — and "I can't see it" is the least useful bug report there is. The
    /// preview is the same <see cref="DemoHud"/> over the same backdrop, in an ordinary window that
    /// can be resized and closed like anything else.
    /// </summary>
    internal sealed class PreviewWindow : Window
    {
        public PreviewWindow()
        {
            Title = "炉管王 · 预览（无游戏）";
            Width = 1280;
            Height = 760;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.Black;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            var root = new Grid();
            root.Children.Add(Backdrop.Build(1280, 760));
            root.Children.Add(new DemoHud());
            Content = root;

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Close();
            };
        }
    }
}
