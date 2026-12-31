using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Cloud;
using LuguanWang.Data;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// Control center with overview, codex and account pages. Changes apply immediately and
    /// persist; the singleton keeps tray clicks on the same window.
    /// </summary>
    internal sealed class SettingsWindow : Window
    {
        private static SettingsWindow _open;
        private readonly CodexPanel _panel;
        private string _page = "overview";
        private CodexPanel _codexView;
        private string _publicStatus;
        private HistorySelection _historySelection;

        private WindowState _restoreState = WindowState.Normal;

        public static void ShowFor(CodexPanel panel, string page = null, HistorySelection historySelection = null)
        {
            var view = _open ??= new SettingsWindow(panel);
            // A plain tray click resumes the page, including the selected round and scroll position.
            // Menu shortcuts and the scoreboard can still request a specific destination.
            if (view.Content == null || page != null || historySelection != null)
            {
                view._page = page ?? "overview";
                view._historySelection = historySelection;
                view.BuildContent();
            }
            // WPF can update WindowState on a hidden window while leaving the native
            // window iconic. Restore only after Show has made the handle visible.
            var previous = view._restoreState;
            if (!view.IsVisible) view.Show();
            if (view.WindowState == WindowState.Minimized) view.WindowState = previous;
            view.Activate();
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState != WindowState.Minimized)
            {
                _restoreState = WindowState;
                return;
            }
            // Taskbar-less windows otherwise remain on the desktop as a tiny caption bar.
            _codexView?.HideGhost();
            Hide();
        }

        internal static void SmokeTest(CodexPanel panel)
        {
            var view = new SettingsWindow(panel);
            foreach (string page in new[] { "overview", "codex", "history", "builds", "settings", "settings", "settings", "settings", "account" })
            {
                if (page == "settings" && view._page == page) view._preferencesTab++;
                view._page = page;
                view.BuildContent();
                if (view.Content is not FrameworkElement content)
                    throw new InvalidOperationException("控制中心未能创建页面：" + page);
                if (page == "settings")
                {
                    content.Measure(new Size(790, 500));
                    content.Arrange(new Rect(0, 0, 790, 500));
                    content.UpdateLayout();
                }
                content.Measure(new Size(1050, 740));
                content.Arrange(new Rect(0, 0, 1050, 740));
                content.UpdateLayout();
            }
            view._codexView?.Dispose();
            view.Content = null;
        }

        private SettingsWindow(CodexPanel panel)
        {
            _panel = panel;
            Title = "炉管王 · 控制中心";
            ShowInTaskbar = false;
            Width = 1050;
            Height = 740;
            MinWidth = 790;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResize;
            Background = Skin.Canvas;
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            Closed += (s, e) => { _codexView?.Dispose(); _open = null; };
        }

        private int _preferencesTab;

        private FrameworkElement Preferences()
        {
            var page = new StackPanel();
            var tabs = new System.Windows.Controls.Primitives.UniformGrid
                { Rows = 1, Columns = 4, Margin = new Thickness(0, 0, 0, 20) };
            page.Children.Add(tabs);
            var body = new StackPanel();
            page.Children.Add(body);
            var names = new[] { "对局悬浮窗", "图鉴显示", "本机数据", "倒转辅助" };

            Border Choice(string label, bool selected, Action choose)
            {
                var ink = selected ? Skin.Accent : Skin.Muted;
                var item = new Border
                {
                    Background = selected ? Skin.Alpha(Skin.Gold, 0x26) : Brushes.Transparent,
                    CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 7, 9, 7),
                    Cursor = Cursors.Hand, Focusable = true,
                    Child = new TextBlock { Text = label, FontSize = 13, Foreground = ink,
                        FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                        HorizontalAlignment = HorizontalAlignment.Center }
                };
                System.Windows.Automation.AutomationProperties.SetName(item, label + (selected ? "，已选" : ""));
                item.MouseEnter += (_, _) => { if (!selected) item.Background = Skin.Alpha(Skin.Gold, 0x12); };
                item.MouseLeave += (_, _) => { if (!selected) item.Background = Brushes.Transparent; };
                item.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!selected) choose(); };
                item.KeyDown += (_, e) =>
                {
                    if (e.Key is not (Key.Space or Key.Enter)) return;
                    e.Handled = true;
                    if (!selected) choose();
                };
                return item;
            }

            StackPanel Group(string title)
            {
                body.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                    Foreground = Skin.Text, Margin = new Thickness(2, 0, 0, 9) });
                var group = new StackPanel();
                body.Children.Add(new Border { Background = Skin.Surface, CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 0, 0, 20), Child = group });
                return group;
            }

            void Setting(StackPanel group, string title, string[] labels, int current, Action<int> change)
            {
                var row = new Grid { Margin = new Thickness(0, 10, 0, 10) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 13, Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap });
                var segment = new System.Windows.Controls.Primitives.UniformGrid { Columns = labels.Length, Rows = 1 };
                var tray = new Border { Background = Skin.Canvas, CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Right,
                    Width = labels.Length * (labels.Length == 2 ? 88 : 64) + 6, Child = segment };
                var fit = new Viewbox { Child = tray, StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetColumn(fit, 1);
                row.Children.Add(fit);
                if (group.Children.Count > 0) group.Children.Add(new Border { Height = 1, Background = Skin.LineSoft });
                group.Children.Add(row);
                void Draw(int index)
                {
                    segment.Children.Clear();
                    for (int i = 0; i < labels.Length; i++)
                    {
                        int j = i;
                        segment.Children.Add(Choice(labels[j], j == index, () =>
                        {
                            change(j);
                            Draw(j);
                            segment.Children[j].Focus();
                        }));
                    }
                }
                Draw(current);
            }

            void Toggle(StackPanel group, string label, bool enabled, Action<bool> change) =>
                Setting(group, label, ["开启", "关闭"], enabled ? 0 : 1, i => change(i == 0));

            void DrawPage()
            {
                tabs.Children.Clear();
                body.Children.Clear();
                for (int i = 0; i < names.Length; i++)
                {
                    int j = i;
                    var tab = Choice(names[j], j == _preferencesTab, () =>
                    {
                        _preferencesTab = j;
                        DrawPage();
                        tabs.Children[j].Focus();
                    });
                    tab.Padding = new Thickness(4, 11, 4, 11);
                    tabs.Children.Add(tab);
                }
                if (_preferencesTab == 0)
                {
                    var controls = Group("布局与操作");
                    Setting(controls, "悬浮按钮布局", ["固定成组", "自由拖动"],
                        CodexSettings.FixedHudLayout ? 0 : 1, i => CodexSettings.SetFixedHudLayout(i == 0));
                    int[] keys = [1, 2, 4, 0];
                    Setting(controls, "追踪随从 · 左键", ["Alt", "Ctrl", "Shift", "关闭"],
                        Array.IndexOf(keys, CodexSettings.TrackModifier), i => CodexSettings.SetTrackModifier(keys[i]));
                    Toggle(controls, "一键拔线入口", CodexSettings.ShowDisconnect, CodexSettings.SetShowDisconnect);
                    var advice = Group("对局辅助");
                    Toggle(advice, "准备阶段推荐站位", CodexSettings.PositionAdvice, CodexSettings.SetPositionAdvice);
                    Toggle(advice, "战斗预测", CodexSettings.CombatPrediction, CodexSettings.SetCombatPrediction);
                }
                else if (_preferencesTab == 1)
                {
                    var display = Group("浏览与尺寸");
                    Setting(display, "默认视图", ["列表", "卡片"], _panel.View == "list" ? 0 : 1,
                        i => _panel.ApplyView(i == 0 ? "list" : "card"));
                    Toggle(display, "悬停预览", CodexSettings.Preview, on => _panel.ApplyPreview(on));
                    void Sizes(string title, System.Collections.Generic.IEnumerable<(string, int)> choices,
                        int current, Action<int> change)
                    {
                        var list = choices.ToArray();
                        Setting(display, title, list.Select(x => x.Item1).ToArray(),
                            Array.FindIndex(list, x => x.Item2 == current), i => change(list[i].Item2));
                    }
                    Sizes("预览宽度", HoverSizes(), CodexSettings.HoverWidth, n => _panel.ApplyHoverWidth(n));
                    Sizes("独立图鉴卡牌宽度", CardSizes(), CodexSettings.CardWidth, n => _panel.ApplyCardWidth(n));
                    var filters = Group("筛选栏");
                    filters.Children.Add(OrderRow());
                }
                else if (_preferencesTab == 3)
                {
                    var options = Group("倒转辅助 · 仅限本人备战");
                    Toggle(options, "启用快捷键", CodexSettings.RecruitKeysEnabled, CodexSettings.SetRecruitKeys);
                    var bindings = Group("刷新、冻结、升本：按住定位，手动点击，松开回位");
                    var hint = new TextBlock { Foreground = Skin.Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap };
                    const string help = "买卖：指向商店卡牌或己方随从，轻按一次对应键，鼠标保持不动。\n点击键位可改键，支持鼠标侧键。Delete 清除，Esc 取消。";
                    hint.Text = help;
                    string Label(int vk) => vk switch { 0 => "未绑定", 5 => "侧键 1", 6 => "侧键 2",
                        >= 0x70 => $"F{vk-0x6F}", _ => $"Num {vk-0x60}" };
                    for (int i=0; i<CodexSettings.RecruitActions.Length; i++)
                    {
                        int index=i;
                        var row = new DockPanel { Margin = new Thickness(0,8,0,8) };
                        var title = new TextBlock { Text = CodexSettings.RecruitActions[i], Foreground = Skin.Text,
                            FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
                        var button = Choice(Label(CodexSettings.RecruitKeys[i]), false, () => {});
                        var caption = (TextBlock)button.Child;
                        button.Width=125;
                        button.Background=Skin.Canvas;
                        bool listening=false;
                        void Reset()
                        {
                            listening=false;
                            caption.Text=Label(CodexSettings.RecruitKeys[index]);
                            hint.Text=help;
                        }
                        void Bind(int vk)
                        {
                            if (!CodexSettings.AllowedRecruitKey(vk))
                                hint.Text="可选 F1–F12（保留 F3、F4、F6–F8）、小键盘 0–9 或鼠标侧键。";
                            else if (!CodexSettings.SetRecruitKey(index,vk))
                                hint.Text="该按键已被占用，请换一个键或先清除原绑定。";
                            else Reset();
                        }
                        button.MouseLeftButtonDown+=(_,e)=>{ button.Focus(); listening=true; caption.Text="请按键…"; e.Handled=true; };
                        button.LostKeyboardFocus+=(_,_)=>Reset();
                        button.PreviewKeyDown+=(_,e)=>{
                            if(e.Key==Key.Tab) return;
                            e.Handled=true;
                            if (!listening && e.Key is Key.Enter or Key.Space) { listening=true; caption.Text="请按键…"; return; }
                            if (!listening || e.IsRepeat) return;
                            if(e.Key==Key.Escape) Reset();
                            else if(Keyboard.Modifiers==ModifierKeys.None) Bind(e.Key==Key.Delete?0:KeyInterop.VirtualKeyFromKey(e.Key));
                        };
                        button.PreviewMouseDown+=(_,e)=>{
                            if(!listening || e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2)) return;
                            e.Handled=true;
                            Bind(e.ChangedButton==MouseButton.XButton1?5:6);
                        };
                        DockPanel.SetDock(button,Dock.Right);
                        row.Children.Add(button);
                        row.Children.Add(title);
                        bindings.Children.Add(row);
                    }
                    body.Children.Add(hint);
                }
                else
                {
                    var records = Group("对局记录");
                    var location = new TextBlock { Text = "重启后生效。旧记录需自行移动；单独设置的回放目录优先。",
                        TextWrapping = TextWrapping.Wrap, Foreground = Skin.Muted, FontSize = 12, Margin = new Thickness(4, 0, 0, 10) };
                    records.Children.Add(ActionCard("更改记录根目录", System.IO.Path.GetDirectoryName(RecordPaths.Games), "▤", () =>
                    {
                        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "选择包含 games、spectated 和 Battles 的目录" };
                        if (picker.ShowDialog(this) != true) return;
                        try
                        {
                            RecordPaths.SetRootForNextLaunch(picker.FolderName);
                            location.Text = "重启后使用：" + picker.FolderName + "。旧记录需自行移动。";
                        }
                        catch (Exception ex) { location.Text = "保存失败：" + ex.Message; }
                    }));
                    records.Children.Add(location);
                    var storage = Group("战斗回放");
                    storage.Children.Add(ActionCard("更改回放目录", Game.BattleArchive.Root, "▤", () =>
                    {
                        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "选择回放存放目录" };
                        if (picker.ShowDialog(this) == true) { CodexSettings.SetBattleDirectory(picker.FolderName); DrawPage(); }
                    }));
                    storage.Children.Add(new TextBlock { Text = "更改目录仅影响新录像。", Foreground = Skin.Muted,
                        FontSize = 12, Margin = new Thickness(4, 0, 0, 10) });
                    Group("炉石卡牌数据").Children.Add(ClientSyncRow());
                }
            }
            DrawPage();
            return page;
        }

        /// <summary>Rebuilt after every choice: the chips carry their own active state.</summary>
        private void BuildContent()
        {
            _codexView?.Dispose();
            _codexView = null;
            var root = new Grid { Background = Skin.Canvas };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(188) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sidebar = new StackPanel { Margin = new Thickness(16, 22, 16, 16) };
            sidebar.Children.Add(new TextBlock
            {
                Text = "炉管王", FontSize = 19, FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text, Margin = new Thickness(8, 0, 0, 24)
            });
            sidebar.Children.Add(Nav("⌂", "总览", "overview"));
            sidebar.Children.Add(Nav("▦", "图鉴", "codex"));
            sidebar.Children.Add(Nav("▤", "历史战绩", "history"));
            sidebar.Children.Add(Nav("✦", "阵容", "builds"));
            sidebar.Children.Add(Nav("⚙", "设置", "settings"));
            sidebar.Children.Add(Nav("◉", "账号", "account"));
            var side = new Border { Background = Skin.Surface, Child = sidebar };
            root.Children.Add(side);

            var rows = new StackPanel { Margin = new Thickness(32, 28, 32, 28) };
            string title = _page == "settings" ? "设置" : _page == "account" ? "账号与同步" :
                _page == "builds" ? "我的阵容" : "控制中心";
            string subtitle = _page == "settings" ? "调整对局工具、图鉴和本机数据，修改后自动保存" : _page == "account"
                ? "管理数据共建与账号" : "快速进入你常用的功能";
            if (_page == "builds") subtitle = "从战绩保存最终阵容，或用炉管王阵容码分享。★ 代表金色随从。";
            rows.Children.Add(new TextBlock { Text = title, FontSize = 23,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text });
            rows.Children.Add(new TextBlock
            {
                Text = subtitle, FontSize = 12, Foreground = Skin.Muted,
                Margin = new Thickness(0, 5, 0, 23)
            });

            if (_page == "overview")
            {
                rows.Children.Add(ActionCard("打开图鉴", "查找随从、法术和英雄", "▦",
                    () => { _page = "codex"; BuildContent(); }));
                rows.Children.Add(ActionCard("历史战绩", "查看名次、英雄表现和回合记录", "▤",
                    () => { _page = "history"; BuildContent(); }));
                rows.Children.Add(ActionCard("设置", "对局悬浮窗、图鉴显示和本机数据", "⚙",
                    () => { _page = "settings"; BuildContent(); }));
                rows.Children.Add(new TextBlock { Text = "数据共建 · " + CloudSync.StatusText,
                    FontSize = 11, Foreground = Skin.Muted, Margin = new Thickness(2, 15, 0, 0) });
            }
            else if (_page == "settings")
            {
                rows.Children.Add(Preferences());
            }
            else if (_page == "builds") rows.Children.Add(BuildLibraryPage());
            else if (_page == "account")
            {
                rows.Children.Add(CloudRow());
                if (!CloudSync.SignedIn)
                    rows.Children.Add(CloudLoginWindow.CreateEmbedded(BuildContent));
                else
                    rows.Children.Add(PublicHistoryRow());
            }

            var content = new ScrollViewer { Content = rows,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(content, 1);
            root.Children.Add(content);
            if (_page == "history")
            {
                root.Children.Remove(content);
                var history = StatsWindow.CreateEmbedded(_panel, _historySelection);
                _historySelection = null;
                Grid.SetColumn(history, 1);
                root.Children.Add(history);
            }
            else if (_page == "codex")
            {
                root.Children.Remove(content);
                _codexView = new CodexPanel(_panel.Store, _panel.Art, watchMatch: false);
                _codexView.FeedMatch(_panel.CurrentMatch);
                Grid.SetColumn(_codexView, 1);
                root.Children.Add(_codexView);
            }
            Content = root;
        }

        private FrameworkElement ClientSyncRow()
        {
            var sync = _panel.Store.ClientSync;
            var row = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            var status = new TextBlock { Foreground = Skin.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            row.Children.Add(status);
            var syncButton = new Button
            {
                Content = "立即读取", HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(12, 5, 12, 5),
                Background = Skin.SurfaceRaised, Foreground = Skin.Text, BorderBrush = Skin.LineSoft
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(syncButton);
            var choose = new Button
            {
                Content = "选择炉石目录", Margin = new Thickness(8, 8, 0, 0), Padding = new Thickness(12, 5, 12, 5),
                Background = Skin.SurfaceRaised, Foreground = Skin.Text, BorderBrush = Skin.LineSoft
            };
            buttons.Children.Add(choose);
            row.Children.Add(buttons);
            var folder = new TextBlock { Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(folder);
            choose.Click += async (s, e) =>
            {
                if (sync == null) return;
                var picker = new Microsoft.Win32.OpenFolderDialog { Title = "选择炉石传说的安装目录" };
                if (sync.GameFolder != null) picker.InitialDirectory = sync.GameFolder;
                if (picker.ShowDialog(this) != true) return;
                if (!ClientCardSync.HasBundle(picker.FolderName))
                {
                    status.Text = "这个目录没有找到炉石传说和卡牌文件。请选择包含 Hearthstone.exe 的安装目录。";
                    return;
                }
                CodexSettings.HearthstoneFolder = picker.FolderName;
                CodexSettings.Save();
                await sync.CheckAsync(manual: true);
            };
            void Update()
            {
                status.Text = sync?.Status ?? "当前使用指定的卡表";
                choose.IsEnabled = syncButton.IsEnabled = sync is { Busy: false };
                folder.Text = CodexSettings.HearthstoneFolder ?? sync?.GameFolder ?? "";
            }
            row.Loaded += (s, e) => { if (sync != null) sync.StatusChanged += Update; Update(); };
            row.Unloaded += (s, e) => { if (sync != null) sync.StatusChanged -= Update; };
            syncButton.Click += async (s, e) => { if (sync != null) await sync.CheckAsync(manual: true); };
            Update();
            return row;
        }

        private FrameworkElement BuildLibraryPage()
        {
            var page = new StackPanel();
            var feedback = Skin.Label("", 12, Skin.Accent);
            TextBox Field(string hint, int width) => new() { Width = width, ToolTip = hint,
                Background = Skin.SurfaceRaised, Foreground = Skin.Text, CaretBrush = Skin.Text,
                BorderBrush = Skin.Line, Padding = new Thickness(8,5,8,5), Margin = new Thickness(0,0,8,0) };
            var code = Field("粘贴 LGW1 阵容码", 305);
            code.MaxLength = 2048;
            var import = new WrapPanel { Margin = new Thickness(0,6,0,6) };
            page.Children.Add(SectionTitle("导入阵容码"));
            import.Children.Add(code);
            import.Children.Add(Skin.Choice("导入并追踪", true, () =>
            {
                var b = BuildLibrary.Decode(code.Text, _panel.Store);
                if (b == null) { feedback.Text = "阵容码无效，或当前图鉴缺少其中的随从"; return; }
                var existing = BuildLibrary.All().FirstOrDefault(x => BuildLibrary.Code(x) == BuildLibrary.Code(b));
                if (existing != null) BuildLibrary.SetActive(existing.Id, true);
                else if (!BuildLibrary.Add(b.Name, b.Cards, 3, "", b.GoldenMask, true))
                { feedback.Text = "无法保存到本地阵容库"; return; }
                BuildContent();
            }));
            page.Children.Add(import);
            page.Children.Add(feedback);
            var selected = CodexSettings.TrackedMinions.ToArray();
            if (selected.Length > 0)
            {
                page.Children.Add(SectionTitle($"已标记随从  {selected.Length}/7"));
                page.Children.Add(new TextBlock { Text = string.Join(" · ", selected.Select(id => _panel.Store.ByExternalId(id)?.Name ?? id)),
                    Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap });
                var form = new WrapPanel { Margin = new Thickness(0,8,0,16) };
                var name = Field("阵容名称", 160);
                name.Text = "我的阵容 " + (BuildLibrary.All().Count + 1);
                name.MaxLength = 64;
                var note = Field("玩法说明（可选）", 180);
                form.Children.Add(name);
                form.Children.Add(note);
                form.Children.Add(Skin.Choice("保存并追踪", true, () =>
                {
                    if (BuildLibrary.Add(name.Text, selected, 3, note.Text, active:true)) BuildContent();
                    else feedback.Text = selected.Length > 7 ? "阵容最多 7 个随从，请先取消部分标记" : "请填写阵容名称";
                }));
                page.Children.Add(form);
            }
            page.Children.Add(SectionTitle("本地阵容"));
            var builds = BuildLibrary.All();
            if (builds.Count == 0)
                page.Children.Add(Skin.Label("在历史战绩中保存最终阵容，或在图鉴中标记随从。",12,Skin.Muted));
            foreach (var build in builds.OrderByDescending(x => x.Active).ThenByDescending(x => x.UpdatedAt))
            {
                var card = new StackPanel { Margin = new Thickness(0, 7, 0, 2) };
                var top = new WrapPanel();
                top.Children.Add(new TextBlock { Text = build.Name, FontSize = 14, FontWeight = FontWeights.SemiBold,
                    Foreground = Skin.Text, Margin = new Thickness(0, 0, 10, 0) });
                top.Children.Add(Chip(build.Active ? "停止追踪" : "追踪阵容", build.Active,
                    () => BuildLibrary.SetActive(build.Id, !build.Active)));
                var copy = Skin.Choice("复制阵容码", false, () =>
                {
                    try { Clipboard.SetText(BuildLibrary.Code(build)); feedback.Text = "已复制 · " + build.Name; }
                    catch (System.Runtime.InteropServices.COMException) { feedback.Text = "剪贴板忙，请重试"; }
                });
                copy.Margin = new Thickness(6,0,6,0);
                if (build.Cards.Count <= 7) top.Children.Add(copy);
                for (int stars = 1; stars <= 5; stars++)
                {
                    int value = stars;
                    var rate = Skin.Label(value <= build.Rating ? "★" : "☆", 16, value <= build.Rating ? Skin.Accent : Skin.Muted);
                    rate.Cursor = Cursors.Hand;
                    rate.MouseLeftButtonUp += (_,e) => { e.Handled=true; BuildLibrary.SetRating(build.Id, value); BuildContent(); };
                    top.Children.Add(rate);
                }
                var remove = Chip("删除", false, () => BuildLibrary.Remove(build.Id));
                remove.Margin = new Thickness(12,0,0,0);
                top.Children.Add(remove);
                card.Children.Add(top);
                var slots = new WrapPanel { Margin = new Thickness(0,10,0,0) };
                for (int i=0; i<build.Cards.Count; i++)
                {
                    var member = _panel.Store.ByExternalId(build.Cards[i]);
                    var cell = new StackPanel { Width=78 };
                    if (member != null)
                    {
                        var art = new ArtThumb(member,_panel.Art,54,true) { BorderBrush = build.Gold(i) ? Skin.Accent : Skin.Line };
                        art.Loaded += (_,_) => art.Load();
                        art.Unloaded += (_,_) => art.Unload();
                        cell.Children.Add(art);
                    }
                    cell.Children.Add(new TextBlock { Text = (build.Gold(i) ? "★ " : "") + (member?.Name ?? "未收录"),
                        Foreground=build.Gold(i) ? Skin.Accent : Skin.Text, FontSize=11, Margin=new Thickness(2,4,2,0),
                        TextAlignment=TextAlignment.Center, TextWrapping=TextWrapping.Wrap });
                    slots.Children.Add(cell);
                }
                card.Children.Add(slots);
                if (!string.IsNullOrWhiteSpace(build.Note))
                    card.Children.Add(new TextBlock { Text = build.Note, Foreground = Skin.Text, FontSize = 12,
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                page.Children.Add(new Border { Child = card, Background = Skin.Surface,
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8) });
            }
            return page;
        }

        private FrameworkElement Nav(string icon, string label, string page)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = icon, Width = 27, FontSize = 16,
                Foreground = page == _page ? Skin.Accent : Skin.Muted });
            line.Children.Add(new TextBlock { Text = label, FontSize = 13,
                Foreground = page == _page ? Skin.Text : Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center });
            var item = new Border { Background = page == _page ? Skin.SurfaceRaised : Brushes.Transparent,
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 10, 10),
                Margin = new Thickness(0, 0, 0, 4), Cursor = Cursors.Hand, Child = line };
            item.MouseLeftButtonUp += (s, e) => { e.Handled = true; _page = page; BuildContent(); };
            return item;
        }

        private FrameworkElement ActionCard(string title, string description, string icon, Action click)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(43) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var mark = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
                Background = Skin.SurfaceRaised, Child = new TextBlock { Text = icon, FontSize = 16,
                    Foreground = Skin.Accent, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center } };
            line.Children.Add(mark);
            var copy = new StackPanel();
            copy.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text });
            copy.Children.Add(new TextBlock { Text = description, FontSize = 11,
                Foreground = Skin.Muted, Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(copy, 1); line.Children.Add(copy);
            var arrow = new TextBlock { Text = "›", FontSize = 24, Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(arrow, 2); line.Children.Add(arrow);
            var card = new Border { Background = Skin.Surface, CornerRadius = new CornerRadius(10),
                Padding = new Thickness(15), Margin = new Thickness(0, 0, 0, 10),
                Cursor = Cursors.Hand, Child = line };
            card.MouseEnter += (s, e) => card.Background = Skin.SurfaceRaised;
            card.MouseLeave += (s, e) => card.Background = Skin.Surface;
            card.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return card;
        }

        private static FrameworkElement SectionTitle(string text) => new Border
        {
            BorderBrush = Skin.LineSoft,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 9),
            Margin = new Thickness(0, 20, 0, 1),
            Child = new TextBlock { Text = text, FontSize = 12,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text }
        };

        /// <summary>数据共建：一个开关 + 一行账号状态。开而未登录就弹绑定窗口。</summary>
        private FrameworkElement CloudRow()
        {
            var row = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = "数据共建",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text,
                Margin = new Thickness(0, 0, 0, 7)
            });
            row.Children.Add(new TextBlock
            {
                Text = CloudSync.StatusText,
                FontSize = 11,
                Foreground = Skin.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Chip("开", CodexSettings.ShareData, () => PickShare(true)));
            var off = Chip("关", !CodexSettings.ShareData, () => PickShare(false));
            off.Margin = new Thickness(6, 0, 12, 0);
            line.Children.Add(off);
            if (!CloudSync.SignedIn)
            {
                var bind = Chip("绑定账号", false, () => { _page = "account"; BuildContent(); });
                bind.Margin = new Thickness(12, 0, 0, 0);
                line.Children.Add(bind);
            }
            else
            {
                var outChip = Chip("退出", false, () => { CloudSync.SignOut(); BuildContent(); });
                outChip.Margin = new Thickness(12, 0, 0, 0);
                line.Children.Add(outChip);
            }
            row.Children.Add(line);
            return row;
        }

        private void PickShare(bool on)
        {
            CodexSettings.ShareData = on;
            CloudSync.Enabled = on;
            if (!on && CodexSettings.ShareHistory)
            {
                CodexSettings.ShareHistory = false;
                CodexSettings.PublicSyncPending = true;
                _publicStatus = "正在撤销云端公开记录…";
                if (CloudSync.SignedIn)
                    CloudSync.SyncPublicHistory(error => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _publicStatus = error ?? "公开记录已撤销";
                        BuildContent();
                    })));
            }
            CodexSettings.Save();
            if (on && !CloudSync.SignedIn) _page = "account";
            BuildContent();
        }

        private FrameworkElement PublicHistoryRow()
        {
            var row = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
            row.Children.Add(SectionTitle("共享我的历史战绩"));
            row.Children.Add(new TextBlock
            {
                Text = "仅在你明确开启后，其他已登录用户才能按公开昵称查看你的已结束对局。公开内容不含本局其他玩家姓名和战队。昵称需与你在对局中显示的一致；同名玩家可能无法区分。",
                FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Skin.Muted,
                Margin = new Thickness(0, 8, 0, 10)
            });
            var alias = new TextBox { Text = CodexSettings.PublicAlias, MaxLength = 40,
                Padding = new Thickness(8, 6, 8, 6), Background = Skin.SurfaceRaised,
                Foreground = Skin.Text, BorderBrush = Skin.LineSoft };
            row.Children.Add(alias);
            var status = new TextBlock { Text = _publicStatus, Foreground = Skin.Muted, FontSize = 11,
                Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap };
            var actions = new StackPanel { Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0) };
            actions.Children.Add(Chip("公开", CodexSettings.ShareHistory, () => ChangePublic(true)));
            var off = Chip("撤销公开", !CodexSettings.ShareHistory, () => ChangePublic(false));
            off.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(off);
            row.Children.Add(actions);
            row.Children.Add(status);
            return row;

            void ChangePublic(bool on)
            {
                string name = alias.Text.Trim();
                if (on && (!CodexSettings.ShareData || name.Length < 2))
                { status.Text = "请先开启数据共建，并填写至少 2 个字符的公开昵称"; return; }
                CodexSettings.PublicAlias = name;
                CodexSettings.ShareHistory = on;
                CodexSettings.PublicSyncPending = true;
                CodexSettings.Save();
                _publicStatus = on ? "正在上传已结束的对局…" : "正在撤销云端公开记录…";
                status.Text = _publicStatus;
                CloudSync.SyncPublicHistory(error => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _publicStatus = error ?? (on ? "公开历史已同步" : "公开记录已撤销");
                    BuildContent();
                })));
            }
        }

        private static (string text, int value)[] CardSizes() =>
            new[] { ("120", 120), ("140", 140), ("160", 160), ("180", 180), ("200", 200) };
        private static (string text, int value)[] HoverSizes() =>
            new[] { ("200", 200), ("230", 230), ("260", 260), ("300", 300), ("340", 340) };

        /// <summary>The filter strip's order, as six chips — one per permutation of 关键词 /
        /// 种族 / 回合. Short words, separated by dots, so all six wrap into two tidy lines.</summary>
        private FrameworkElement OrderRow()
        {
            (string text, string value)[] options =
            {
                ("词·族·回合", "keyword,tribe,turn"),
                ("族·词·回合", "tribe,keyword,turn"),
                ("词·回合·族", "keyword,turn,tribe"),
                ("族·回合·词", "tribe,turn,keyword"),
                ("回合·词·族", "turn,keyword,tribe"),
                ("回合·族·词", "turn,tribe,keyword")
            };
            var row = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = "筛选顺序",
                FontSize = 11,
                Foreground = Skin.Muted,
                Margin = new Thickness(0, 0, 12, 6)
            });
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var (text, value) in options)
            {
                var chip = Chip(text, value == CodexSettings.FilterOrder, () => _panel.ApplyFilterOrder(value));
                chip.Margin = new Thickness(0, 0, 6, 6);
                wrap.Children.Add(chip);
            }
            row.Children.Add(wrap);
            return row;
        }

        private FrameworkElement Row(string label, string aText, string bText,
            bool aActive, bool bActive, Action<bool> pick)        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
            row.Children.Add(Chip(aText, aActive, () => pick(true)));
            var b = Chip(bText, bActive, () => pick(false));
            b.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(b);
            return row;
        }

        /// <summary>One labelled row of N chips. `pick` receives the
        /// chosen value; the rebuild re-lights the active one.</summary>
        private FrameworkElement ChoicesRow(string label, (string text, int value)[] options,
            int current, Action<int> pick)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
            for (int i = 0; i < options.Length; i++)
            {
                var (text, value) = options[i];
                var chip = Chip(text, value == current, () => pick(value));
                if (i > 0) chip.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(chip);
            }
            return row;
        }

        private Border Chip(string text, bool active, Action click) =>
            Skin.Choice(text, active, () => { click(); BuildContent(); });
    }
}
