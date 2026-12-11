using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Cloud;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// 数据共建的账号绑定：邮箱注册 / 登录。成功后回呼宿主刷新状态行；窗口是单例。
    /// </summary>
    internal sealed class CloudLoginWindow : Window
    {
        private static CloudLoginWindow _open;

        public static void ShowFor(Action changed)
        {
            if (_open != null) { _open.Activate(); return; }
            _open = new CloudLoginWindow(changed);
            _open.Show();
        }

        public static UIElement CreateEmbedded(Action changed)
        {
            var view = new CloudLoginWindow(changed, embedded: true);
            var content = view.Content as UIElement;
            view.Content = null;
            return content;
        }

        private readonly Action _changed;
        private readonly bool _embedded;
        private readonly TextBox _email = Field();
        private readonly PasswordBox _password = new PasswordBox { PasswordChar = '●' };
        private readonly TextBlock _error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            Foreground = Skin.B(Color.FromRgb(0xE0, 0x6C, 0x55)),
            Margin = new Thickness(0, 10, 0, 0)
        };
        private readonly Button _register, _signIn;

        private CloudLoginWindow(Action changed, bool embedded = false)
        {
            _changed = changed;
            _embedded = embedded;
            Title = "炉管王 · 绑定账号";
            ShowInTaskbar = false;
            Width = 380;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.ToolWindow;
            Background = Skin.Canvas;
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            _password.Background = _email.Background;
            _password.Foreground = Skin.Text;
            _password.BorderBrush = _email.BorderBrush;
            _password.CaretBrush = Skin.Text;
            _password.Padding = new Thickness(8, 6, 8, 6);
            _password.Margin = new Thickness(0, 0, 0, 10);

            _register = ActionButton("注册", () => Go(CloudSync.SignUp));
            _signIn = ActionButton("登录", () => Go(CloudSync.SignIn));

            var rows = new StackPanel { Margin = new Thickness(22, 20, 22, 22) };
            rows.Children.Add(new TextBlock { Text = "绑定账号", FontSize = 21,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text,
                Margin = new Thickness(0, 0, 0, 5) });
            rows.Children.Add(new TextBlock
            {
                Text = "开启数据共建需要一个邮箱账号：注册后每局自动上传，历史只你自己能看。",
                FontSize = 11,
                Foreground = Skin.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 18)
            });
            rows.Children.Add(_email);
            rows.Children.Add(_password);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(_register);
            buttons.Children.Add(_signIn);
            rows.Children.Add(buttons);
            rows.Children.Add(_error);
            Content = rows;

            Closed += (s, e) => _open = null;
            _email.Focus();
            _email.KeyDown += (s, e) => { if (e.Key == Key.Enter) _password.Focus(); };
            _password.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(CloudSync.SignIn); };
        }

        private delegate void AuthCall(string email, string password, Action<string> done);

        private void Go(AuthCall call)
        {
            string email = _email.Text.Trim();
            string password = _password.Password;
            if (email.Length == 0 || !email.Contains("@")) { _error.Text = "请填邮箱地址"; return; }
            if (password.Length < 6) { _error.Text = "密码至少 6 位"; return; }
            _register.IsEnabled = _signIn.IsEnabled = false;
            _error.Text = "连接中…";
            call(email, password, err => Dispatcher.Invoke(() =>
            {
                _register.IsEnabled = _signIn.IsEnabled = true;
                _error.Text = err;
                if (err == null)
                {
                    _changed();
                    if (!_embedded) Close();
                }
            }));
        }

        private Button ActionButton(string text, Action click)
        {
            var b = new Button
            {
                Content = text,
                FontSize = 12,
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Background = text == "登录" ? Skin.Alpha(Skin.Gold, 0x44) : Skin.SurfaceRaised,
                Foreground = text == "登录" ? Skin.Accent : Skin.Text,
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1)
            };
            b.Click += (s, e) => click();
            return b;
        }

        private static TextBox Field()
        {
            var box = new TextBox
            {
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(8, 6, 8, 6)
            };
            box.Background = Skin.Surface;
            box.Foreground = Skin.Text;
            box.BorderBrush = Skin.Line;
            box.CaretBrush = Skin.Text;
            return box;
        }
    }
}
