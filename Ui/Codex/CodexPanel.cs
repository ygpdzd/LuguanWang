using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using LuguanWang.Art;
using LuguanWang.Data;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// The codex: every card the snapshot has, in sets, with a word filter, four narrowings that
    /// stack — the kind of spell, the tavern tier (or trinket size), the printed keyword, the minion
    /// type — and a wall of card pictures.
    ///
    /// <para><b>Why there is no VirtualizingStackPanel here.</b> The obvious design — rows as items,
    /// virtualised — was built first and measured: 224 tiles constructed and 197 images decoded for a
    /// screen that shows 18. WPF virtualises the containers it makes for data items; it cannot
    /// decline to construct UI that an item already contains, and rows built up front are exactly
    /// that. So the list is a plain panel of fixed-height rows, and the work that actually costs
    /// something — decoding a 1400px WebP — is driven by the viewport instead:
    /// <see cref="Pump"/> decodes the rows in view plus one either side, and releases everything
    /// further away. Measured: about two dozen decodes for a screen, instead of every card in the
    /// set.</para>
    ///
    /// <para>Rows are a fixed height, which is what makes that arithmetic possible: the row index
    /// follows from the scroll offset, with no measuring of individual rows.</para>
    /// </summary>
    internal sealed class CodexPanel : Grid
    {
        private readonly double Gap;   // 10 on the wide window, 6 in the compact strip
        private const double MinTile = 150;
        /// <summary>HUD strip form: the wall keeps three columns at a width two 180px tiles
        /// cannot, because four cards a page is a gallery, not a codex.</summary>
        public bool Compact;
        private double _minTile;

        /// <summary>Padding inside a unit's slab on the hero wall.</summary>
        private const double Slab = 7;

        /// <summary>
        /// The walls whose cards read by their full-card face and its text — 法术, 酒馆法术,
        /// 畸变, 饰品, 黑暗之赐, 暗月奖品, 任务奖励. A spell squeezed to six columns is a smear;
        /// three or four across keeps the words legible. Minion walls keep the gallery.
        /// </summary>
        private bool SpellWall =>
            _tab is "spell" or "tavernspell" or "anomaly" or "trinket" or "darkgift"
                or "darkmoon" or "other";

        /// <summary>
        /// The sets, in the order a player looks for them — and, unlike the first cut, a partition
        /// rather than a pile of overlapping views: they add up to exactly the 1476 cards in the
        /// snapshot, no card in two sets. Every card in the file carries exactly one category tag,
        /// which is what makes that possible; 法术 no longer repeats 黑暗之赐 and 时空扭曲, because
        /// those are sets of their own a few chips to the right.
        /// </summary>
        private static readonly string[][] Tabs =
        {
            new[] { "minion", "随从" }, new[] { "tavernspell", "酒馆法术" },
            new[] { "timewarp", "时空扭曲" }, new[] { "darkgift", "黑暗之赐" },
            new[] { "trinket", "饰品" }, new[] { "darkmoon", "暗月奖品" },
            new[] { "hero", "英雄" }, new[] { "buddy", "伙伴" }, new[] { "summon", "衍生物" },
            new[] { "other", "任务奖励" }, new[] { "anomaly", "畸变" }, new[] { "spell", "法术" }
        };

        /// <summary>Tooltips for the sets whose name alone does not say what is in them.</summary>
        private static readonly Dictionary<string, string> TabTips = new Dictionary<string, string>
        {
            ["minion"] = "酒馆商店里买得到的随从 282 张（不含时空扭曲、伙伴、衍生物）",
            ["tavernspell"] = "酒馆里按等级买得到的法术 123 张（含战列巡航舰升级）",
            ["spell"] = "不是商店卖的：鲜血宝石、香蕉、奥秘、法术工艺等别人塞给你的 68 张",
            ["buddy"] = "英雄专属的伙伴随从；在英雄页里也贴在各自英雄旁边",
            ["summon"] = "英雄技能与效果召唤出来的随从",
            ["darkmoon"] = "暗月奖品回合三选一的牌",
            ["timewarp"] = "本季时空扭曲的独立版本（随从 164 + 法术 42）",
            ["hero"] = "一个英雄连同它的伙伴和英雄技能，按这一组排在一起"
        };

        private readonly CardStore _store;
        private readonly ArtLoader _art;

        private readonly StackPanel _list;
        private readonly ScrollViewer _scroll;
        private readonly WrapPanel _tabRow;
        private readonly WrapPanel _kindRow;
        private readonly WrapPanel _timewarpRow;
        private readonly WrapPanel _turnRow;
        private readonly WrapPanel _modeRow;
        private readonly WrapPanel _keywordRow;
        private readonly WrapPanel _tribeRow;
        private readonly TextBox _search;
        private readonly TextBlock _placeholder;
        private readonly TextBlock _count;

        /// <summary>The hover preview is a transparent window of its own, not a child of this
        /// panel: a child would be clipped at the codex window's edge and the big renders would
        /// have to shrink to fit. Created on the first hover, when a parent window exists.</summary>
        private HoverPreviewWindow _preview;
        private Grid _detail;
        private Border _detailCard;
        private Image _detailImage;
        private Grid _settings;
        private Border _settingsCard;

        /// <summary>How the compact strip draws the wall: "list" (a row per card, text beside the
        /// art) or "card" (a grid of orig-art tiles, name under each). Chosen in the settings
        /// sheet, remembered across launches by <see cref="CodexSettings"/>.</summary>
        private string _view = "list";

        private readonly DispatcherTimer _hoverDelay;
        private FrameworkElement _hoverHost;
        private Card _hoverCard;
        private readonly List<CardTile> _previewTiles = new();
        private Card _detailSource;
        private int _detailId;

        private readonly Grid _kindBox, _timewarpBox, _turnBox, _modeBox, _keywordBox, _tribeBox;
        private StackPanel _filterTabRow;      // the 关键词/种族/回合 tab strip
        private string _activeFilter;          // which of the three is open
        private int _turnCount, _keywordCount, _tribeCount;
        private readonly TextBlock _kindCaption, _turnCaption;
        private readonly Grid _matchBox;
        private readonly WrapPanel _matchRow;
        private readonly Grid _rivalsBox;
        private readonly WrapPanel _rivalsRow;

        private readonly List<StackPanel> _rows = new List<StackPanel>();
        /// <summary>Each row's tiles, in parallel with <see cref="_rows"/>: a row holds units, and a
        /// unit holds tiles, so the pump is given the tiles rather than made to walk into slabs.</summary>
        private readonly List<List<ITile>> _rowTiles = new List<List<ITile>>();
        private List<Card> _summons;   // the token pool, built once for TokensOf's name matching
        private readonly DispatcherTimer _resize;
        private readonly DispatcherTimer _typing;
        private readonly DispatcherTimer _pump;

        private double _rowHeight;
        private double _wallGap;         // the wall's gutter: zero on the spell-face walls
        private int _visibleFirst, _visibleLast = -1;
        private int _pumpKey = int.MinValue;
        private string _tab = "minion";
        private string _kind;
        private string _timewarpKind;
        private int? _turn;
        private string _mode;
        private string _keyword;
        private string _tribe;
        private string _query = string.Empty;

        // ── 对局模式 ────────────────────────────────────────────────────────────────────────────
        // The client is read once a second off the UI thread; the panel only hears about it when
        // the lobby's minion types or the round moved. While a match runs, the wall hides the
        // banned types' cards, the type row dims the banned circles, and the Dark Gift wall's turn
        // follows the round being played — until a turn is picked by hand.
        private MatchState _match;
        private bool _matchOnly = true;     // 只看本局: hide cards of banned types
        private bool _turnFollow = true;    // the Dark Gift turn follows the match
        private bool _matchInjected;        // a --fake-match run answers to the command line
        private bool _tierPickedByHand;    // a tier chosen by the player beats the match's follow
        private int _followTier;           // last tavern tier the match report applied
        private MatchWatcher _watcher;
        private string _wallKey = "", _headerKey = "";

        public CodexPanel(CardStore store, ArtLoader art, bool compact = false, bool watchMatch = true)
        {
            _store = store;
            _art = art;
            _tab = "minion";
            Compact = compact;
            _minTile = compact ? 100 : MinTile;   // the narrow strip fits four columns, not two
            Gap = compact ? 6 : 10;
            CodexSettings.Load();
            CodexSettings.CardWidthChanged += OnCardWidthChanged;
            CodexSettings.HoverWidthChanged += OnHoverWidthChanged;
            Cloud.CloudSync.Enabled = CodexSettings.ShareData;   // 数据共建：先读开关再读会话/补传
            Cloud.CloudSync.Load();
            _view = CodexSettings.View;

            // Chinese golden renders, warmed for the whole file once at startup: the 金色 pane
            // must not wait on a download, and the pack's own goldens are English prints.
            _art.WarmGoldensAsync(_store.All);

            Background = Brushes.Transparent;
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _tabRow = new WrapPanel { Orientation = Orientation.Horizontal };
            _kindRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _turnRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _modeRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _keywordRow = new WrapPanel { Orientation = Orientation.Horizontal };
            _tribeRow = new WrapPanel { Orientation = Orientation.Horizontal };
            // 关键词 / 种族 / 回合 share one tab-like row: the labels sit in a line, a click
            // opens the chosen one's chips underneath, and a choice rewrites its own label —
            // "回合:3", "鱼人" — so the narrowing is visible without opening the row.
            _filterTabRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            // Bright, not muted: it floats over card pictures now, where grey on gold art is the
            // one place in the panel that would be unreadable.
            _count = new TextBlock
            {
                FontSize = 11,
                Foreground = Skin.Text,
                VerticalAlignment = VerticalAlignment.Center
            };

            // Rows are built here rather than in BuildHeader: each needs a caption beside its
            // chips, and a caption is the one thing that stops four rows beginning with 全部 from
            // reading as four versions of the same question.
            _kindBox = FilterRow("等级", _kindRow, out _kindCaption, showCaption: false);
            _timewarpRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _timewarpBox = FilterRow("时空", _timewarpRow, out _, showCaption: false);
            _turnBox = FilterRow("回合", _turnRow, out _turnCaption, showCaption: false);
            _modeBox = FilterRow("模式", _modeRow, out _);
            _keywordBox = FilterRow("关键词", _keywordRow, out _, showCaption: false);
            _tribeBox = FilterRow("种族", _tribeRow, out _, showCaption: false);
            _matchBox = FilterRow("对局", _matchRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }, out _, collapsible: true, folded: Compact);
            _matchBox.Visibility = Visibility.Collapsed;
            _rivalsBox = FilterRow("对手", _rivalsRow = new WrapPanel { Orientation = Orientation.Horizontal }, out _);
            _rivalsBox.Visibility = Visibility.Collapsed;

            // The tier row is the one row taller than a line of text, because a shield badge is
            // drawn at the size the game prints it. A caption pinned to the top would then float a
            // dozen pixels above the badges it labels, so this one is centred on them instead.
            _kindCaption.VerticalAlignment = VerticalAlignment.Center;
            _kindCaption.Margin = new Thickness(0);

            _search = new TextBox
            {
                // Compact: fill its own row so the placeholder remains readable at HUD width.
                Width = Compact ? double.NaN : 236,
                Height = 28,
                Background = Skin.SurfaceRaised,
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1),
                Foreground = Skin.Text,
                CaretBrush = Skin.Accent,
                FontSize = 12.5,
                Padding = new Thickness(8, 4, 8, 4),
                VerticalContentAlignment = VerticalAlignment.Center
            };

            _placeholder = new TextBlock
            {
                Text = "搜索名称或效果…",
                FontSize = 12,
                Foreground = Skin.Muted,
                Margin = new Thickness(9, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            var header = BuildHeader();
            SetRow(header, 0);
            Children.Add(header);

            _list = new StackPanel();
            _scroll = new ScrollViewer
            {
                Content = _list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = Compact ? new Thickness(6, 2, 4, 8) : new Thickness(18, 2, 8, 14),
                Background = Brushes.Transparent
            };
            _scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Skin.ScrollBar;
            _scroll.ScrollChanged += (s, e) => SchedulePump();

            // The count floats at the bottom right of the wall rather than taking a line in the
            // header. It is a fact about what is on screen, not a control, and on a 880px window a
            // header row is half a row of cards; the pill is out of the layout entirely.
            var pill = new Border
            {
                Background = Skin.SurfaceRaised,
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 4, 11, 5),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 22, 12),
                IsHitTestVisible = false,
                Child = _count
            };

            var stage = new Grid();
            stage.Children.Add(_scroll);
            stage.Children.Add(pill);
            SetRow(stage, 1);
            Children.Add(stage);

            BuildDetail();
            BuildSettings();
            SetRow(_detail, 0);
            SetRowSpan(_detail, 2);
            Children.Add(_detail);
            SetRow(_settings, 0);
            SetRowSpan(_settings, 2);
            Children.Add(_settings);

            _search.TextChanged += OnSearchChanged;
            _search.KeyDown += (s, e) => { if (e.Key == Key.Escape) _search.Text = string.Empty; };

            _typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _typing.Tick += (s, e) => { _typing.Stop(); _query = _search.Text ?? string.Empty; Rebuild(); };

            _resize = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _resize.Tick += (s, e) => { _resize.Stop(); Rebuild(); };
            SizeChanged += (s, e) => { _resize.Stop(); _resize.Start(); };

            // Long enough that crossing the wall on the way somewhere else does not flash a preview
            // of every card under the pointer, short enough that stopping on one feels like an answer.
            _hoverDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _hoverDelay.Tick += (s, e) => { _hoverDelay.Stop(); ShowGhost(); };

            // One pump per frame at most, however many scroll events arrive.
            _pump = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
            _pump.Tick += (s, e) => { _pump.Stop(); Pump(); };

            // A picture that arrives after the fact is swapped into its tile rather than left for
            // the next rebuild: scrolling a set for the first time should not stay half English.
            _art.Fetched += OnArtFetched;
            _store.CardsChanged += OnCardsChanged;

            // The live client, when there is one, is read once a second on its own thread and the
            // panel is told on the dispatcher, only when something moved. A --fake-match run takes
            // the flag before the first poll can publish, so a screenshot needs no game.
            if (watchMatch)
            {
                _watcher = new MatchWatcher(
                    state => Dispatcher.BeginInvoke(new Action(() => OnMatchState(state)), DispatcherPriority.Background),
                    message => Diag.Log.Write("codex match: " + message),
                    (solo, duos) => Dispatcher.BeginInvoke(new Action(() => SetRatings(solo, duos))), _store);
                _watcher.Start();
            }

            RefreshChips();
            Rebuild();
        }

        private void OnCardsChanged()
        {
            int openDetail = _detailId;
            _summons = null;
            RefreshChips();
            Rebuild();
            if (openDetail != 0)
            {
                var card = _store.All.FirstOrDefault(c => c.Id == openDetail);
                if (card != null) ShowDetail(card);
                else CloseDetail();
            }
        }

        private void OnArtFetched(int id)
        {
            try
            {
                Dispatcher.BeginInvoke(new Action(() => RefreshTile(id)),
                    DispatcherPriority.Background);
            }
            catch { }
        }

        private void RefreshTile(int id)
        {
            // A finished download (Chinese render or the frameless original) reaches every kind of
            // visible tile, not just the wide window's CardTile: the board tiles and list thumbs
            // use the same art pool and would otherwise keep the fallback picture forever.
            int last = Math.Min(_visibleLast, _rowTiles.Count - 1);
            for (int i = Math.Max(0, _visibleFirst); i <= last; i++)
            {
                foreach (var tile in _rowTiles[i])
                {
                    if (tile.Card.Id != id) continue;
                    if (tile is CardTile card) card.Refresh();
                    else if (tile is BoardTile board) board.Refresh();
                    else if (tile is ArtThumb thumb) thumb.Refresh();
                }
            }
            foreach (var tile in _previewTiles)
                if (tile.Card.Id == id) tile.Refresh();
            if (_detailSource?.Id == id) LoadDetailArt(_detailSource);
        }

        // ------------------------------------------------------------------ ranks, hover, detail

        /// <summary>A five-pointed star for the tier chips — the game prints a card's tavern tier as
        /// that many stars, and a row of stars is counted at a glance where "4 级" has to be read.</summary>
        private static readonly Geometry Star = Frozen(Geometry.Parse(
            "M 12,1.8 L 15.1,7.6 L 21.7,8.6 L 16.9,13.3 L 18,20 L 12,16.8 L 6,20 L 7.1,13.3 L 2.3,8.6 L 8.9,7.6 Z"));

        private static Geometry Frozen(Geometry geometry)
        {
            geometry.Freeze();   // shared by every chip on every rebuild
            return geometry;
        }

        private static StackPanel Stars(int count, Brush fill, double size = 9)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            for (int i = 0; i < count; i++)
            {
                row.Children.Add(new Path
                {
                    Data = Star,
                    Fill = fill,
                    Stretch = Stretch.Uniform,
                    Width = size,
                    Height = size,
                    Margin = new Thickness(i == 0 ? 0 : 2, 1, 0, 0)
                });
            }
            return row;
        }

        /// <summary>
        /// A tavern tier as the game draws it: the shield badge, one gold star per level. It is the
        /// picture a player already reads in the shop, so a row of them is scanned by shape and
        /// count at once, where seven clusters of loose stars had to be counted one point at a time.
        ///
        /// <para>The active tier keeps the badge at full strength and sits it on a gold plate; when
        /// another tier is chosen the rest step back, the same way the type circles do. Without the
        /// icon files the chip falls back to the drawn stars it used to be.</para>
        /// </summary>
        private FrameworkElement TierChip(int tier, bool active, bool narrowed, Action clicked)
        {
            var icon = TierBadges.Icon(tier);
            if (icon == null)
            {
                var stars = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = Stars(tier, active ? Skin.B(Skin.GoldHot) : Skin.Muted),
                    ToolTip = tier + " 级"
                };
                ToolTipService.SetInitialShowDelay(stars, 250);
                ToolTipService.SetShowDuration(stars, 8000);
                stars.MouseLeftButtonUp += (s, e) => { e.Handled = true; clicked(); };
                return stars;
            }

            // 36dip tall: the badge is 102px of art whose stars are the number, and the size the game
            // prints it at is about this — the bevel and the star count are what would go first if it
            // were squeezed to the 24 of a text chip.
            const double height = 36;
            var face = new Grid { Width = 44, Height = 44 };
            face.Children.Add(new Image
            {
                Source = icon,
                Height = height,
                Width = Math.Round(height * TierBadges.Aspect),
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                // The source is 96px and this draws it at 32: HighQuality is the filter that keeps
                // the shield's bevel from turning into a smear.
                SnapsToDevicePixels = true
            });
            RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);

            var chip = new Border
            {
                Child = face,
                Margin = new Thickness(0, 0, 3, 4),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = tier + " 级",
                // Once a tier is chosen the others step back, so "which one is on" is the bright one.
                Opacity = !active && narrowed ? 0.5 : 1.0
            };
            ToolTipService.SetInitialShowDelay(chip, 250);
            ToolTipService.SetShowDuration(chip, 8000);
            chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; clicked(); };
            return chip;
        }

        // ------------------------------------------------------------------ hover and detail

        /// <summary>
        /// The layers above the wall. The hover preview is not one of them: it is a transparent
        /// window of its own (see <see cref="HoverPreviewWindow"/>), because a child of this panel
        /// is clipped at the codex window's edge and the pictures would have to shrink to fit.
        /// The detail sheet stays a dimmed pane over everything: reading a card is a modal act.
        /// </summary>
        private HoverPreviewWindow EnsurePreview()
        {
            if (_preview == null)
            {
                _preview = new HoverPreviewWindow(Window.GetWindow(this));
            }
            return _preview;
        }

        private void OnTileHover(CardTile tile) => OnElementHover(tile, tile.Card);

        private void OnTileLeave(CardTile tile) => OnElementLeave(tile);

        /// <summary>Hover entry for the list rows, whose host is the row itself rather than a
        /// CardTile. The delay timer is shared with the wall: same pause, same sheet guard.</summary>
        private void OnElementHover(FrameworkElement host, Card card)
        {
            if (_detail.Visibility == Visibility.Visible) return;
            _hoverHost = host;
            _hoverCard = card;
            _hoverDelay.Stop();
            _hoverDelay.Start();
        }

        private void OnElementLeave(FrameworkElement host)
        {
            if (host != _hoverHost) return;
            HideGhost();
        }

        private void OnTileActivate(CardTile tile) => ShowDetail(tile.Card);

        /// <summary>The tokens this card can put on the board, matched by name: a summons whose
        /// own name is printed in the card's text is a token this card makes. Data carries no
        /// entourage list, so the text is the link — loose, but it is the one the file offers.</summary>
        private List<Card> TokensOf(Card card)
        {
            _summons ??= new List<Card>(_store.Summons());
            var hits = new List<Card>();
            string text = card.PlainText;
            if (string.IsNullOrEmpty(text)) return hits;

            foreach (var token in _summons)
            {
                if (token.Id == card.Id || string.IsNullOrEmpty(token.Name) || token.Name.Length < 2) continue;
                if (text.Contains(token.Name, StringComparison.Ordinal))
                {
                    hits.Add(token);
                    if (hits.Count >= 3) break;
                }
            }
            return hits;
        }

        /// <summary>The cards that belong to a hero at the table: the buddy it brings and the
        /// power it clicks. The hero wall shows the hero alone; these answer on hover and in
        /// the sheet.</summary>
        private List<Card> HeroKin(Card hero)
        {
            var kin = new List<Card>();
            Card buddy = _store.CompanionOf(hero);
            if (buddy != null) kin.Add(buddy);
            kin.AddRange(_store.PowersOf(hero));
            return kin;
        }

        /// <summary>
        /// The hover preview: the normal and golden renders side by side at a size you can actually
        /// read, then the tokens the card summons. Bare images on a transparent window — no frame,
        /// no plate, no label, no background. The preview scales to the hovered monitor.
        /// </summary>
        private void ShowGhost()
        {
            if (!CodexSettings.Preview) return;
            var host = _hoverHost;
            var card = _hoverCard;
            if (host == null || card == null || _detail.Visibility == Visibility.Visible) return;

            double paneWidth = CodexSettings.HoverWidth;
            double tokenW = Math.Max(64, Math.Floor((paneWidth - 4) / 2));
            ClearPreviewTiles();
            var stack = EnsurePreview().Stack;
            stack.Children.Clear();
            bool hasGolden = _art.HasGolden(card);
            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            pair.Children.Add(PreviewTile(card, paneWidth));
            if (hasGolden)
            {
                var gold = PreviewTile(card, paneWidth, golden: true);
                gold.Margin = new Thickness(6, 0, 0, 0);
                pair.Children.Add(gold);
            }
            stack.Children.Add(pair);

            // The hero the wall hid: its buddy and powers ride the hover preview, so "移入后
            // 显示" holds without the wall turning into a hero+buddy+power inventory.
            if (_tab == "hero" && card.IsHero)
            {
                var kin = HeroKin(card);
                if (kin.Count > 0)
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = "伙伴 / 技能",
                        FontSize = 10,
                        Foreground = Skin.Muted,
                        Margin = new Thickness(0, 8, 0, 2)
                    });
                    var kinStrip = new WrapPanel { Orientation = Orientation.Horizontal };
                    foreach (var member in kin)
                    {
                        var kinTile = PreviewTile(member, tokenW);
                        kinTile.Margin = new Thickness(0, 0, 4, 4);
                        kinStrip.Children.Add(kinTile);
                    }
                    stack.Children.Add(kinStrip);
                }
            }

            var tokens = TokensOf(card);
            if (tokens.Count > 0)
            {
                int cap = hasGolden ? 2 : 3;
                stack.Children.Add(new TextBlock
                {
                    Text = "衍生物",
                    FontSize = 10,
                    Foreground = Skin.Muted,
                    Margin = new Thickness(0, 8, 0, 2)
                });
                var strip = new WrapPanel { Orientation = Orientation.Horizontal };
                int shown = 0;
                foreach (var token in tokens)
                {
                    if (shown >= cap) break;
                    var tile = PreviewTile(token, tokenW);
                    tile.Margin = new Thickness(0, 0, 4, 4);
                    strip.Children.Add(tile);
                    shown++;
                }
                if (strip.Children.Count > 0) stack.Children.Add(strip);
            }

            // Use the hovered card's monitor, not the combined virtual desktop: a preview
            // crossing the gap between monitors can otherwise disappear from both screens.
            Point screen, screenEnd;
            try
            {
                screen = host.PointToScreen(new Point(0, 0));
                screenEnd = host.PointToScreen(new Point(host.ActualWidth, host.ActualHeight));
            }
            catch (Exception) { return; }
            var monitor = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)screen.X, (int)screen.Y));
            var source = PresentationSource.FromVisual(this);
            if (source == null) return;
            var fromDevice = source.CompositionTarget.TransformFromDevice;
            screen = fromDevice.Transform(screen);
            screenEnd = fromDevice.Transform(screenEnd);
            var area = monitor.WorkingArea;
            Point areaStart = fromDevice.Transform(new Point(area.Left, area.Top));
            Point areaEnd = fromDevice.Transform(new Point(area.Right, area.Bottom));
            EnsurePreview().ShowBeside(new Rect(screen, screenEnd), new Rect(areaStart, areaEnd));
        }

        private CardTile PreviewTile(Card card, double width, bool golden = false)
        {
            var tile = new CardTile(card, _art, width, golden) { IsHitTestVisible = false };
            _previewTiles.Add(tile);
            tile.Load();
            return tile;
        }

        private void ClearPreviewTiles()
        {
            foreach (var tile in _previewTiles) tile.Unload();
            _previewTiles.Clear();
        }

        /// <summary>Folds the preview away. Public to the window so folding the codex behind the
        /// HUD pill cannot leave a borderless card floating on the desktop.</summary>
        internal void HideGhost()
        {
            _hoverDelay?.Stop();
            _hoverHost = null;
            _hoverCard = null;
            ClearPreviewTiles();
            _preview?.HidePreview();
        }

        private void BuildDetail()
        {
            _detailCard = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Skin.Paper,
                BorderBrush = Skin.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(Compact ? 10 : 16),
                MaxWidth = Compact ? 420 : 820
            };
            // A click on the sheet must not reach the dimmed backdrop, which closes it.
            _detailCard.MouseLeftButtonUp += (s, e) => e.Handled = true;

            _detail = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = Skin.B(Color.FromArgb(0xB4, 0x00, 0x00, 0x00))
            };
            _detail.Children.Add(_detailCard);
            _detail.MouseLeftButtonUp += (s, e) => { e.Handled = true; CloseDetail(); };
        }

        /// <summary>The card, at reading size, with every field the picture cannot show at 200px.</summary>
        public void ShowDetail(Card card)
        {
            if (card == null) return;
            HideGhost();
            _detailSource = card;
            _detailId = card.Id;
            _detailCard.Child = Sheet(card);
            _detail.Visibility = Visibility.Visible;
            LoadDetailArt(card);
        }

        private void CloseDetail()
        {
            _detail.Visibility = Visibility.Collapsed;
            _detailCard.Child = null;
            _detailSource = null;
            _detailId = 0;
        }

        /// <summary>Escape, from the window: close the sheet if one is open, so the key does not
        /// dismiss a detail and quit the tool in the same press. False when nothing was open.</summary>
        public bool DismissOverlay()
        {
            if (_settings.Visibility == Visibility.Visible)
            {
                CloseSettings();
                return true;
            }
            if (_detail.Visibility != Visibility.Visible) return false;
            CloseDetail();
            return true;
        }

        // ------------------------------------------------------------------ settings

        /// <summary>
        /// The settings sheet: the two preferences the compact strip actually has — how the wall is
        /// drawn (list rows or a grid of orig-art cards) and whether hovering pops the preview —
        /// as chips, over a dimmed backdrop. Choosing writes through to the settings file at once,
        /// so the next launch opens the way this one left it.
        /// </summary>
        private void BuildSettings()
        {
            _settingsCard = new Border
            {
                Background = Skin.Paper,
                BorderBrush = Skin.Alpha(Skin.Gold, 0x50),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(18, 14, 18, 16),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 0),
                MinWidth = 200
            };
            _settingsCard.MouseLeftButtonUp += (s, e) => e.Handled = true;

            _settings = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = Skin.B(Color.FromArgb(0xB4, 0x00, 0x00, 0x00))
            };
            _settings.Children.Add(_settingsCard);
            _settings.MouseLeftButtonUp += (s, e) => { e.Handled = true; CloseSettings(); };
        }

        /// <summary>Raises the settings window. Rebuilt every time it opens: the chips carry their
        /// own active state, and a stale sheet would show a view the panel no longer uses.</summary>
        public void ShowSettings()
        {
            HideGhost();
            SettingsWindow.ShowFor(this);
        }

        private void CloseSettings() { }   // the sheet became a window; the overlay stays collapsed

        /// <summary>The current wall view, for the settings window's chips.</summary>
        public string View => _view;

        /// <summary>The card snapshot — the stats window names heroes and cards from it.</summary>
        public CardStore Store => _store;
        public ArtLoader Art => _art;

        /// <summary>Applies a view choice from the settings window: persisted, then rebuilt live.</summary>
        public void ApplyView(string view)
        {
            CodexSettings.View = view;
            CodexSettings.Save();
            _view = view;
            Rebuild();
        }

        /// <summary>Applies the hover-preview choice from the settings window.</summary>
        public void ApplyPreview(bool on)
        {
            CodexSettings.Preview = on;
            CodexSettings.Save();
        }

        /// <summary>Applies the tiles-per-row choice (0 = auto): persisted, then rebuilt live.</summary>
        public void ApplyColumns(int minionColumns, int spellColumns)
        {
            CodexSettings.ColumnsMinion = Math.Clamp(minionColumns, 0, 8);
            CodexSettings.ColumnsSpell = Math.Clamp(spellColumns, 0, 8);
            CodexSettings.Save();
            Rebuild();
        }

        public void ApplyCardWidth(int width) => CodexSettings.SetCardWidth(width);
        public void ApplyHoverWidth(int width) => CodexSettings.SetHoverWidth(width);

        private void OnHoverWidthChanged()
        {
            if (_preview?.IsVisible == true && _hoverHost != null) ShowGhost();
        }

        private void OnCardWidthChanged()
        {
            if (!Compact) Rebuild();
        }

        /// <summary>Applies a filter-tab order from the settings window and redraws the strip.</summary>
        public void ApplyFilterOrder(string order)
        {
            CodexSettings.FilterOrder = order;
            CodexSettings.Save();
            RefreshChips();
        }

        /// <summary>One labelled row of two chips: the label, then 列表/卡片 or 开/关, the active
        /// one lit. `pick` receives the value and applies it.</summary>
        private FrameworkElement SettingRow(string label, (string text, string value) a,
            (string text, string value) b, Action<string> pick)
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

            bool aActive = (a.value == "list" && _view == "list")
                        || (a.value == "on" && CodexSettings.Preview);
            row.Children.Add(Chip(a.text, aActive, () => pick(a.value), compact: true));

            bool bActive = (b.value == "card" && _view == "card")
                        || (b.value == "off" && !CodexSettings.Preview);
            var chipB = Chip(b.text, bActive, () => pick(b.value), compact: true);
            chipB.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(chipB);
            return row;
        }

        private UIElement Sheet(Card card)
        {
            // The compact strip cannot carry the wide sheet's two columns: a 300px picture plus
            // text beside it would leave the text forty DIPs wide. There the sheet goes single
            // column — picture on top, name, meta and rules under it — and scrolls as one.
            bool narrow = Compact;
            double imgW = narrow ? 170 : 300;
            double imgH = Math.Round(imgW * CardTile.Aspect);

            _detailImage = new Image
            {
                Width = imgW,
                Height = imgH,
                Stretch = Stretch.UniformToFill,
                SnapsToDevicePixels = true,
                Clip = new RectangleGeometry(new Rect(0, 0, imgW, imgH), 6, 6)
            };
            RenderOptions.SetBitmapScalingMode(_detailImage, BitmapScalingMode.HighQuality);

            var frame = new Border
            {
                Child = _detailImage,
                CornerRadius = new CornerRadius(7),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            double nameSize = narrow ? 17 : 19;
            var info = new StackPanel { Margin = new Thickness(narrow ? 2 : 18, narrow ? 10 : 0, narrow ? 2 : 0, 0) };
            info.Children.Add(new TextBlock
            {
                Text = card.Name,
                FontSize = nameSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text,
                TextWrapping = TextWrapping.Wrap
            });

            var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var part in MetaParts(card))
            {
                if (meta.Children.Count > 0)
                    meta.Children.Add(new TextBlock
                    {
                        Text = "·",
                        FontSize = 11,
                        Foreground = Skin.Muted,
                        Margin = new Thickness(7, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                meta.Children.Add(new TextBlock
                {
                    Text = part,
                    FontSize = 11.5,
                    Foreground = Skin.Muted,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            if (card.Tier is int tier)
            {
                // The game's own badge, and nothing else: the shield's stars are the number, and the
                // same badge sits in the 等级 filter row, so the sheet and the row speak one language.
                // "4 级" written out as well was the old way, and it said the same thing twice.
                var shield = TierBadges.Icon(tier);
                if (shield != null)
                    meta.Children.Add(new Image
                    {
                        Source = shield,
                        Height = 30,
                        Width = Math.Round(30 * TierBadges.Aspect),
                        Stretch = Stretch.Uniform,
                        Margin = new Thickness(9, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "等级 " + tier
                    });
                else
                {
                    var stars = Stars(tier, Skin.B(Skin.GoldHot), 10);
                    stars.Margin = new Thickness(7, 0, 0, 0);
                    meta.Children.Add(stars);
                }
            }
            info.Children.Add(meta);
            if (CanTrack(card))
            {
                string Label() => CodexSettings.TrackedMinions.Contains(card.ExternalId) ? "取消追踪" : "追踪随从";
                var track = new Button { Content = Label(), HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8, 3, 8, 3),
                    ToolTip = "固定到对局悬浮条，商店出现时提醒" };
                track.Click += (_, _) => { CodexSettings.ToggleTracking(card.ExternalId); track.Content = Label(); };
                info.Children.Add(track);
            }

            // The gift's two deciding facts, stated plainly on the sheet: when it is offered and
            // which minion it rides on — the wall prints them over the art, and a reader who
            // opened the card should not have to squint at the meta line or go back to the wall.
            if (card.IsDarkGift)
            {
                string cond = _store.GiftCondition(card);
                string window = card.GiftWindow;
                if (cond != null || window != null)
                {
                    var giftFacts = new Border
                    {
                        Margin = new Thickness(0, 8, 0, 0),
                        Background = Skin.Alpha(Skin.Gold, 0x14),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(9, 6, 9, 7),
                        Child = new StackPanel()
                    };
                    var facts = (StackPanel)giftFacts.Child;
                    if (window != null)
                    {
                        var turnLine = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 0, 0, 3) };
                        turnLine.Inlines.Add(new Run("出现回合：") { Foreground = Skin.Muted });
                        turnLine.Inlines.Add(new Run(window) { Foreground = Skin.Accent });
                        facts.Children.Add(turnLine);
                    }
                    if (cond != null)
                    {
                        var condLine = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
                        condLine.Inlines.Add(new Run("适用随从：") { Foreground = Skin.Muted });
                        condLine.Inlines.Add(new Run(cond) { Foreground = Skin.Accent });
                        facts.Children.Add(condLine);
                    }
                    info.Children.Add(giftFacts);
                }
            }

            if (card.Tribes != null && card.Tribes.Count > 0)
            {
                var tribes = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                foreach (var tribe in card.Tribes)
                    tribes.Children.Add(TribeTag(tribe));
                info.Children.Add(tribes);
            }

            if (card.Keywords != null && card.Keywords.Count > 0)
            {
                var keywords = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var keyword in card.Keywords)
                {
                    keywords.Children.Add(new Border
                    {
                        Background = Skin.Alpha(Skin.Gold, 0x1E),
                        BorderBrush = Skin.Alpha(Skin.Gold, 0x55),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(8, 1, 8, 2),
                        Margin = new Thickness(0, 0, 5, 5),
                        Child = new TextBlock
                        {
                            Text = KeywordLabel(keyword),
                            FontSize = 10.5,
                            Foreground = Skin.B(Skin.GoldHot)
                        }
                    });
                }
                info.Children.Add(keywords);
            }

            info.Children.Add(Skin.Hairline(double.NaN, 0x30));

            string text = card.PlainText;
            info.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(text) ? "（没有规则文本）" : text,
                FontSize = 13,
                LineHeight = 21,
                Foreground = string.IsNullOrWhiteSpace(text) ? Skin.Muted : Skin.Text,
                TextWrapping = TextWrapping.Wrap
            });

            if (card.IsDarkGift) AddGiftCandidates(info, card);

            // The hero's sheet carries what the wall left out: its buddy and its power, each a
            // clickable tile that opens its own sheet.
            if (card.IsHero)
            {
                var kin = HeroKin(card);
                if (kin.Count > 0)
                {
                    info.Children.Add(Skin.Hairline(double.NaN, 0x30));
                    info.Children.Add(new TextBlock
                    {
                        Text = "伙伴 / 技能",
                        FontSize = 11,
                        Foreground = Skin.Muted,
                        Margin = new Thickness(0, 2, 0, 6)
                    });
                    var kinStrip = new WrapPanel { Orientation = Orientation.Horizontal };
                    foreach (var member in kin)
                    {
                        var kinTile = new CardTile(member, _art, 120);
                        kinTile.Activate += t => ShowDetail(t.Card);
                        kinStrip.Children.Add(kinTile);
                        kinTile.Load();
                    }
                    info.Children.Add(kinStrip);
                }
            }


            var hint = new TextBlock
            {
                Text = "点击空白处或按 Esc 关闭",
                FontSize = 9.5,
                Foreground = Skin.Muted,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 2, 0)
            };

            if (narrow)
            {
                // Single column, everything scrolls together: the picture, then name, meta and
                // rules — each full-width instead of squeezed into a forty-DIP gutter.
                var column = new StackPanel();
                column.Children.Add(frame);
                column.Children.Add(info);
                var narrowScroll = new ScrollViewer
                {
                    Content = column,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    MaxHeight = 520,
                    Padding = new Thickness(0, 0, 6, 0)
                };
                narrowScroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Skin.ScrollBar;
                var narrowStack = new StackPanel();
                narrowStack.Children.Add(narrowScroll);
                narrowStack.Children.Add(hint);
                return narrowStack;
            }

            var body = new ScrollViewer
            {
                Content = info,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = Math.Round(300 * CardTile.Aspect),
                Padding = new Thickness(0, 0, 6, 0)
            };
            body.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Skin.ScrollBar;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(frame);
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);

            var stack = new StackPanel();
            stack.Children.Add(grid);
            stack.Children.Add(hint);
            return stack;
        }

        private void AddGiftCandidates(StackPanel info, Card gift)
        {
            if (gift.ExternalId?.StartsWith(DarkGiftRules.Prefix, StringComparison.Ordinal) != true) return;
            string id = gift.ExternalId[DarkGiftRules.Prefix.Length..];
            var active = _match is { Live: true } ? _match : null;
            CombatTribe tribes = CombatTribes.FromNames(active?.Available);
            if (id == "75" && CombatTribes.Has(tribes, CombatTribe.Quilboar | CombatTribe.Naga))
            {
                info.Children.Add(Skin.Label("本局不提供此赐福", 12, Skin.Muted));
                return;
            }
            // These depend on accumulated actions rather than a printed keyword. The list
            // describes possible hosts, never the probability of an offer.
            bool conditional = id is "28" or "28t" or "29" or "29t" or "30" or "30t" or "88";
            var candidates = _store.ShopMinions().Where(c => !c.Timewarped && c.Tier is >= 1 and <= 7
                && (active == null || (active.Duos ? !c.SolosOnly : !c.DuosOnly))
                && (tribes == CombatTribe.None || c.HasNoTribe || c.IsEveryTribe || active.Available.Any(c.IsTribe))
                && (conditional || (id == "75" && tribes == CombatTribe.None) ||
                    DarkGiftRules.Eligible(c, CombatLog.PrintedMinion(c), id, tribes)))
                .DistinctBy(c => c.ExternalId).OrderBy(c => c.Tier).ThenBy(c => c.Name).ToList();
            var groups = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            groups.Children.Add(Skin.Label((conditional ? "满足触发条件后 · " : "") +
                (active == null ? "候选随从" : "本局候选随从") + "  " + candidates.Count, 12, Skin.Accent));
            foreach (var tier in candidates.GroupBy(c => c.Tier))
            {
                var names = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 21,
                    Margin = new Thickness(0, 5, 0, 0), Foreground = Skin.Text };
                names.Inlines.Add(new Run(tier.Key + "★  ") { Foreground = Skin.Accent });
                names.Inlines.Add(new Run(string.Join("、", tier.Select(c => c.Name))));
                groups.Children.Add(names);
            }
            info.Children.Add(groups);
        }

        private UIElement TribeTag(string tribe)
        {
            var icon = Tribes.Icon(tribe);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 4) };
            if (icon != null)
                row.Children.Add(new Ellipse { Width = 16, Height = 16, Fill = icon, Margin = new Thickness(0, 0, 5, 0) });
            row.Children.Add(new TextBlock
            {
                Text = Tribes.Name(tribe),
                FontSize = 11,
                Foreground = Skin.Text,
                VerticalAlignment = VerticalAlignment.Center
            });
            return row;
        }

        /// <summary>The one-line facts, in the order a card is read: what it is, when you meet it,
        /// what it costs, and what it hits for. The tavern tier is not in here because it is drawn
        /// as the game's own shield right after these parts, not written out as "4 级".</summary>
        private static List<string> MetaParts(Card card)
        {
            var parts = new List<string>(4) { card.TypeName };
            if (card.IsDarkGift) return new List<string> { "黑暗之赐" };
            if (card.IsTrinket)
                parts.Add(string.Equals(card.TrinketTier, "greater", StringComparison.OrdinalIgnoreCase) ? "大饰品" : "小饰品");
            if (card.Cost is int cost) parts.Add(cost + " 费");
            if (!card.IsSpell && (card.Attack != null || card.Health != null))
                parts.Add((card.Attack?.ToString() ?? "–") + " / " + (card.Health?.ToString() ?? "–"));
            if (card.DuosOnly) parts.Add("仅双打");
            if (card.SolosOnly) parts.Add("仅单打");

            return parts;
        }

        private async void LoadDetailArt(Card card)
        {
            var target = _detailImage;
            try
            {
                // 640: the source files are 512 wide, so this decodes them whole and the sheet is
                // sharp on a scaled display without a second resample in layout.
                var (bitmap, illustrated) = await SpellFace.LoadAsync(_art, card, 640, false, CancellationToken.None);
                if (_detailSource != card || _detailImage != target || target == null) return;
                if (bitmap == null) { if (target.Source == null) target.Visibility = Visibility.Collapsed; return; }
                target.Visibility = Visibility.Visible;
                target.Stretch = illustrated ? Stretch.Uniform : Stretch.UniformToFill;
                target.Source = bitmap;
            }
            catch (Exception) { if (target != null && _detailImage == target) target.Visibility = Visibility.Collapsed; }
        }

        // ------------------------------------------------------------------ header

        private StackPanel _compactStack;
        private StackPanel _dockTools;
        internal FrameworkElement DockTools(bool outside)
        {
            if (_dockTools == null) return null;
            if (!outside && _dockTools.Parent == null) _compactStack.Children.Insert(0, _dockTools);
            if (outside && _dockTools.Parent == _compactStack) _compactStack.Children.Remove(_dockTools);
            return _dockTools;
        }

        private FrameworkElement BuildHeader()
        {
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // The tab strip is a filter row like the others: one line, sliding left and right under
            // the wheel, never stacking a second line however many tabs a set grows.
            var tabLane = new ScrollViewer
            {
                Content = _tabRow,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Padding = new Thickness(0)
            };
            tabLane.PreviewMouseWheel += (s, e) =>
            {
                if (tabLane.ScrollableWidth <= 0) return;
                tabLane.ScrollToHorizontalOffset(tabLane.HorizontalOffset + (e.Delta > 0 ? -52 : 52));
                e.Handled = true;
            };
            if (Compact)
            {
                top.Children.Add(tabLane);
            }
            else
            {
                var heading = new StackPanel();
                heading.Children.Add(new TextBlock { Text = "卡牌图鉴", FontSize = 21,
                    FontWeight = FontWeights.SemiBold, Foreground = Skin.Text });
                heading.Children.Add(new TextBlock { Text = "按类别浏览，搜索名称与效果",
                    FontSize = 11, Foreground = Skin.Muted,
                    Margin = new Thickness(0, 3, 0, 0) });
                top.Children.Add(heading);
                tabLane.Margin = new Thickness(0, 17, 0, 0);
            }

            var searchBox = new Grid { VerticalAlignment = VerticalAlignment.Center };
            searchBox.Children.Add(_search);
            searchBox.Children.Add(_placeholder);

            // Compact strips the middle column out: 等级 badges are the widest chips in the header,
            // and beside a search box at strip width they wrap into a vertical sliver that eats
            // half the panel. Full-width rows, one badge line, the wall gets the rest.
            Grid second;
            if (Compact)
            {
                second = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                second.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                second.Children.Add(searchBox);
            }
            else
            {
                second = new Grid { Margin = new Thickness(0, 10, 0, 0) };
                second.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                second.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                second.Children.Add(searchBox);
                Grid.SetColumn(_kindBox, 1);
                _kindBox.Margin = new Thickness(12, 0, 0, 0);
                _kindBox.VerticalAlignment = VerticalAlignment.Center;
                second.Children.Add(_kindBox);
            }

            double rowGap = Compact ? 4 : 7;
            _keywordBox.Margin = new Thickness(0, rowGap, 0, 0);
            _tribeBox.Margin = new Thickness(0, rowGap, 0, 0);
            _turnBox.Margin = new Thickness(0, rowGap, 0, 0);

            var stack = new StackPanel();
            if (Compact)
            {
                _compactStack = stack;
                _dockTools = new StackPanel();
                _dockTools.Children.Add(top);
                _dockTools.Children.Add(second);
                stack.Children.Add(_dockTools);
            }
            else stack.Children.Add(top);
            if (!Compact) stack.Children.Add(tabLane);
            stack.Children.Add(_matchBox);
            stack.Children.Add(_rivalsBox);
            if (!Compact) stack.Children.Add(second);
            if (Compact)
            {
                _kindBox.Margin = new Thickness(0, 4, 0, 0);
                stack.Children.Add(_kindBox);
            }
            _timewarpBox.Margin = new Thickness(0, rowGap, 0, 0);
            stack.Children.Add(_timewarpBox);
            _filterTabRow.Margin = new Thickness(0, rowGap, 0, 0);
            var filterDetails = new StackPanel();
            filterDetails.Children.Add(_filterTabRow);
            filterDetails.Children.Add(_turnBox);
            filterDetails.Children.Add(_keywordBox);
            filterDetails.Children.Add(_tribeBox);
            if (!Compact)
            {
                filterDetails.Visibility = Visibility.Collapsed;
                var disclosure = new TextBlock { Text = "筛选条件  ▾", FontSize = 11,
                    Foreground = Skin.Muted, Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 12, 0, 3) };
                disclosure.MouseLeftButtonUp += (s, e) =>
                {
                    bool open = filterDetails.Visibility != Visibility.Visible;
                    filterDetails.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                    disclosure.Text = open ? "收起筛选  ▴" : "筛选条件  ▾";
                    e.Handled = true;
                };
                stack.Children.Add(disclosure);
            }
            stack.Children.Add(filterDetails);

            return new Border
            {
                Background = Skin.Alpha(Skin.Gold, 0x0A),
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = Compact ? new Thickness(10, 8, 10, 6) : new Thickness(18, 14, 18, 12),
                Child = stack
            };
        }

        /// <summary>
        /// A caption and its chips, on one line. The caption column is a fixed width so the five
        /// rows start at the same place however long the word is — 等级, 大小, 类别, 关键词 and 种族
        /// all land under each other, which is what makes the header scan as a table instead of as
        /// five unrelated strips.
        ///
        /// <para>Collapsible rows fold their chips under the caption: a click on ▸/▾ hides the
        /// whole line but leaves its caption as the anchor. The HUD strip starts the four long
        /// rows folded — over the board, the wall is the answer and the filters are a drawer; on
        /// the desktop window everything stays open.</para>
        /// </summary>
        private Grid FilterRow(string caption, WrapPanel chips, out TextBlock captionBlock,
            bool collapsible = false, bool folded = false, bool showCaption = true)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition
                { Width = showCaption ? new GridLength(Compact ? 48 : 38) : new GridLength(0) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            captionBlock = new TextBlock
            {
                Text = caption,
                FontSize = 10.5,
                Foreground = Skin.Muted,
                Margin = new Thickness(0, 5, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Visibility = showCaption ? Visibility.Visible : Visibility.Collapsed
            };

            if (collapsible)
            {
                var chevron = new TextBlock
                {
                    Text = folded ? "▸" : "▾",
                    FontSize = 9,
                    Foreground = Skin.Muted,
                    Margin = new Thickness(0, 6, 4, 0),
                    VerticalAlignment = VerticalAlignment.Top
                };
                var cap = new StackPanel { Orientation = Orientation.Horizontal };
                cap.Children.Add(chevron);
                cap.Children.Add(captionBlock);
                bool isFolded = folded;
                var host = new Border
                {
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Child = cap,
                    ToolTip = "点击折叠/展开这一行"
                };
                host.MouseLeftButtonUp += (s, e) =>
                {
                    isFolded = !isFolded;
                    chevron.Text = isFolded ? "▸" : "▾";
                    chips.Visibility = isFolded ? Visibility.Collapsed : Visibility.Visible;
                    e.Handled = true;
                };
                grid.Children.Add(host);
                if (folded) chips.Visibility = Visibility.Collapsed;
            }
            else if (showCaption)
            {
                grid.Children.Add(captionBlock);
            }
            // One line, never wrapping: a row that outgrows the panel slides left and right under
            // the pointer's wheel instead of stacking a second line. Pinned above the wall either
            // way — only the wall scrolls away, never its filters.
            var lane = new ScrollViewer
            {
                Content = chips,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Padding = new Thickness(0)
            };
            lane.PreviewMouseWheel += (s, e) =>
            {
                if (lane.ScrollableWidth <= 0) return;   // nothing to slide: let the wall scroll
                lane.ScrollToHorizontalOffset(lane.HorizontalOffset + (e.Delta > 0 ? -52 : 52));
                e.Handled = true;
            };
            Grid.SetColumn(lane, 1);
            grid.Children.Add(lane);
            return grid;
        }

        /// <summary>
        /// The chip rows, rebuilt from the current set. Chips are cheap and there are about eighty
        /// of them, so a rebuild on every narrowing is simpler than tracking which one changed —
        /// and it keeps "is this chip active" a single expression instead of state.
        ///
        /// <para>Order matters inside this method: the mode and the tier both narrow what the
        /// keyword row can offer. Each row also drops a selection that no longer exists in its own
        /// list, so a narrowing can never leave the wall empty for a reason the header no longer
        /// shows.</para>
        /// </summary>
        private void RefreshChips()
        {
            RefreshMatchBar();

            _tabRow.Children.Clear();
            foreach (var tab in Tabs)
            {
                string key = tab[0];
                TabTips.TryGetValue(key, out string tip);
                _tabRow.Children.Add(TabChip(tab[1], _tab == key, () => ShowTab(key), tip));
            }

            // Queue mode follows the live match in ApplyMatch. There is no manual mode row.

            // 回合 only means something on the Dark Gift wall, where the offers are made on a
            // schedule: a gift is offered for a window of turns and never outside it, so "what can
            // I be offered on turn 6" is a question the row answers and no other chip can.
            _turnRow.Children.Clear();
            var turns = _tab == "darkgift" ? TurnChips() : new List<KeyValuePair<string, string>>();
            if (_turn is int chosen && !turns.Any(k => k.Key == chosen.ToString()))
                _turn = null;
            if (turns.Count > 0)
            {
                _turnRow.Children.Add(Chip("全部回合", _turn == null, () => ShowTurn(null), compact: true));
                foreach (var turn in turns)
                {
                    string key = turn.Key;
                    _turnRow.Children.Add(Chip(turn.Value, _turn?.ToString() == key, () => ShowTurn(key),
                        compact: true, tip: "第 " + key + " 回合能出现的黑暗之赐"));
                }
            }

            _timewarpRow.Children.Clear();
            _timewarpBox.Visibility = _tab == "timewarp" ? Visibility.Visible : Visibility.Collapsed;
            if (_tab == "timewarp")
            {
                if (_timewarpKind != null && _timewarpKind != "small" && _timewarpKind != "large")
                    _timewarpKind = null;
                _timewarpRow.Children.Add(Chip("全部", _timewarpKind == null,
                    () => ShowTimewarpKind(null), compact: true));
                _timewarpRow.Children.Add(Chip("小时空 · 3级", _timewarpKind == "small",
                    () => ShowTimewarpKind("small"), compact: true,
                    tip: "小型时空扭曲卡牌（3级）"));
                _timewarpRow.Children.Add(Chip("大时空 · 5级", _timewarpKind == "large",
                    () => ShowTimewarpKind("large"), compact: true,
                    tip: "大型时空扭曲卡牌（5级）"));
            }

            _kindCaption.Text = KindCaption();
            _kindRow.Children.Clear();
            var kinds = KindChips();
            if (_kind != null && !kinds.Any(k => k.Key == _kind)) _kind = null;
            // No "全部" on a tier row: the wall always opens on a tier — the match's current
            // one, else the last one the player picked, else tier 1. Word-chip rows keep 全部,
            // because 小饰品 / 衍生物 are not a sequence with a natural default.
            bool tierRow = IsTierRow(kinds);
            if (_kind == null) _kind = DefaultKind(kinds);
            _kindBox.Visibility = kinds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            // Whether the row's own dimension is narrowed at all — a chosen tier dims the six it is
            // not, but choosing 小饰品 (a word chip) should leave every shield at its normal weight.
            bool tiered = _kind != null && int.TryParse(_kind, out _);
            if (kinds.Count > 0)
            {
                if (!tierRow) _kindRow.Children.Add(Chip("全部", _kind == null, () => ShowKind(null), compact: true));
                foreach (var kind in kinds)
                {
                    string key = kind.Key;
                    // A tavern tier is drawn as the game's own shield; the size of a trinket, the
                    // kind of a spell and 有伙伴/没伙伴 stay words, because there is no icon for them.
                    _kindRow.Children.Add(int.TryParse(key, out int tier)
                        ? TierChip(tier, _kind == key, tiered, () => ShowKind(key))
                        : Chip(kind.Value, _kind == key, () => ShowKind(key), compact: true));
                }
            }

            _keywordRow.Children.Clear();
            var keywords = KeywordsForTab();
            if (_keyword != null && !keywords.Contains(_keyword, StringComparer.OrdinalIgnoreCase)) _keyword = null;
            if (keywords.Count > 0)
            {
                _keywordRow.Children.Add(Chip("全部", _keyword == null, () => ShowKeyword(null), compact: true));
                foreach (var keyword in keywords)
                {
                    string key = keyword;
                    _keywordRow.Children.Add(Chip(KeywordLabel(key), _keyword == key,
                        () => ShowKeyword(key), compact: true, tip: key));
                }
            }

            var tribes = TribesForTab();
            // A narrowing can remove the very dimension the type row stands for — spells have no
            // types — and a type left over from before would then filter the wall down to nothing.
            if (_tribe != null && !tribes.Contains(_tribe, StringComparer.OrdinalIgnoreCase)) _tribe = null;
            _tribeRow.Children.Clear();
            if (tribes.Count > 0)
            {
                _tribeRow.Children.Add(Chip("全部种族", _tribe == null, () => ShowTribe(null), compact: true));
                bool narrowed = _tribe != null;
                // A type the lobby did not get is banned: its circle dims and stops answering, so the
                // row shows the lobby as the hero-pick screen does instead of pretending all eleven
                // are choices.
                MatchState lobby = _match;
                bool liveLobby = lobby is { Live: true };
                // The lobby's own tribes lead the row: the ones the player can actually hit tonight
                // come first, the rest of the set follows in its usual order.
                IEnumerable<string> ordered = tribes;
                if (liveLobby)
                    ordered = tribes.OrderByDescending(t =>
                        lobby.Available.Contains(t, StringComparer.OrdinalIgnoreCase) ? 1 : 0);
                foreach (var tribe in ordered)
                {
                    string key = tribe;
                    bool banned = liveLobby && !lobby.Available.Contains(key, StringComparer.OrdinalIgnoreCase);
                    _tribeRow.Children.Add(TribeChip(key, _tribe == key && !banned, narrowed,
                        banned ? null : (Action)(() => ShowTribe(key)), banned));
                }
            }

            // The 关键词/种族/回合 tab strip decides which of the three rows is open; the rest
            // stay folded until their label is clicked.
            UpdateFilterTabs(turns.Count, keywords.Count, tribes.Count);
        }

        /// <summary>
        /// The 关键词/种族/回合 tab strip: one line of labels, the chosen one's chips on the row
        /// below. A choice rewrites its label — "回合:3", "鱼人" — so the narrowing shows without
        /// opening the row. The active one survives only while its dimension still offers chips;
        /// otherwise the first available dimension opens.
        /// </summary>
        private void UpdateFilterTabs(int turns, int keywords, int tribes)
        {
            _turnCount = turns;
            _keywordCount = keywords;
            _tribeCount = tribes;

            bool any = turns > 0 || keywords > 0 || tribes > 0;
            _filterTabRow.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            _turnBox.Visibility = Visibility.Collapsed;
            _keywordBox.Visibility = Visibility.Collapsed;
            _tribeBox.Visibility = Visibility.Collapsed;
            if (!any) return;

            // A choice reads on the label itself: the value replaces the word, 全部 gives the
            // word back.
            string turnLabel = _turn is int t ? "回合:" + t : "回合";
            string tribeLabel = _tribe != null ? Tribes.Name(_tribe) : "种族";
            string keywordLabel = _keyword != null ? KeywordLabel(_keyword) : "关键词";

            // The active one must still exist before the labels are drawn with it lit.
            string active = _activeFilter;
            if (active == "keyword" && keywords <= 0) active = null;
            if (active == "tribe" && tribes <= 0) active = null;
            if (active == "turn" && turns <= 0) active = null;
            if (active == null)
                active = keywords > 0 ? "keyword" : tribes > 0 ? "tribe" : "turn";
            _activeFilter = active;

            _filterTabRow.Children.Clear();
            // The strip follows the player's chosen order (settings → 筛选顺序); any dimension
            // the stored order omits still shows, in its default spot after the listed ones.
            string[] order = (CodexSettings.FilterOrder ?? "keyword,tribe,turn").Split(',');
            string[] keys = { "keyword", "tribe", "turn" };
            foreach (string key in order)
            {
                string k = key.Trim();
                AddTab(k, k switch { "tribe" => tribeLabel, "turn" => turnLabel, _ => keywordLabel },
                    k == "keyword" ? keywords > 0 : k == "tribe" ? tribes > 0 : turns > 0);
            }
            foreach (string k in keys)
                if (!order.Contains(k))
                    AddTab(k, k switch { "tribe" => tribeLabel, "turn" => turnLabel, _ => keywordLabel },
                        k == "keyword" ? keywords > 0 : k == "tribe" ? tribes > 0 : turns > 0);

            if (active == "keyword") _keywordBox.Visibility = Visibility.Visible;
            else if (active == "tribe") _tribeBox.Visibility = Visibility.Visible;
            else _turnBox.Visibility = Visibility.Visible;

            void AddTab(string key, string label, bool avail)
            {
                if (avail) _filterTabRow.Children.Add(FilterTabChip(key, label, active == key));
            }
        }

        /// <summary>
        /// One label in the filter tab strip.
        /// </summary>
        private FrameworkElement FilterTabChip(string key, string label, bool active)
        {
            return CapsuleButton(label, active, () =>
            {
                _activeFilter = key;
                UpdateFilterTabs(_turnCount, _keywordCount, _tribeCount);
            }, fontSize: 11.5, height: 22, margin: new Thickness(0, 0, 2, 0));
        }

        /// <summary>
        /// A set tab.
        /// </summary>
        private FrameworkElement TabChip(string text, bool active, Action clicked, string tip)
        {
            return CapsuleButton(text, active, clicked, fontSize: 12, height: 22,
                margin: new Thickness(0, 0, 2, 0), tip: tip);
        }

        private FrameworkElement Chip(string text, bool active, Action clicked, bool compact = false, string tip = null)
        {
            return CapsuleButton(text, active, clicked,
                fontSize: compact ? 11 : 11.5, compact: compact, tip: tip,
                height: compact ? 20 : 24);
        }

        /// <summary>
        /// A button in the original painted style: a rounded plate wearing Skin.GoldPlate —
        /// polished gold when active, dark bronze when resting, the same pill shape either way
        /// so a row reads as one family. The mouse still speaks the game's language: hovering
        /// lights the plate, pressing dips the whole button.
        /// </summary>
        private FrameworkElement CapsuleButton(string text, bool active, Action clicked,
            double fontSize = 11.5, bool compact = false, string tip = null,
            double height = 24, Thickness? margin = null)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = active ? Skin.Text : Skin.Muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, compact ? 1 : 0)
            };

            var face = new Border
            {
                CornerRadius = new CornerRadius(height / 2),
                Background = Skin.GoldPlate(active)
            };

            var button = new Grid
            {
                Height = height,
                MinWidth = compact ? 54 : 62,
                Margin = margin ?? new Thickness(0, 0, 6, 4),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                // a transparent face so the whole pill hit-tests, not just the children
                Background = Brushes.Transparent
            };
            button.Children.Add(face);
            button.Children.Add(label);

            if (!string.IsNullOrEmpty(tip))
            {
                button.ToolTip = tip;
                ToolTipService.SetInitialShowDelay(button, 300);
                ToolTipService.SetShowDuration(button, 8000);
            }

            button.MouseEnter += (s, e) => face.Background = active ? Skin.GoldPlate(true) : Skin.B(Color.FromRgb(0x30, 0x36, 0x40));
            button.MouseLeave += (s, e) => { face.Background = Skin.GoldPlate(active); button.RenderTransform = null; };
            button.MouseLeftButtonDown += (s, e) => button.RenderTransform = new ScaleTransform(0.94, 0.94);
            button.MouseLeftButtonUp += (s, e) =>
            {
                button.RenderTransform = null;
                e.Handled = true;
                clicked?.Invoke();
            };
            return button;
        }

        /// <summary>
        /// A minion type as the game draws it: the type's own portrait in a ring, gold when it is
        /// the active narrowing, with its name underneath. The name used to be tooltip-only to keep
        /// the row short; the portraits are not that recognisable in a 24px circle, and a row of
        /// unnamed circles makes the reader hover to find 野猪人. Without the icon files the chip
        /// falls back to a written name on its own. A banned chip (对局模式) dims and stops
        /// answering: the lobby does not have that type, so it is not a choice to make.
        /// </summary>
        private FrameworkElement TribeChip(string tribe, bool active, bool narrowed, Action clicked, bool banned = false)
        {
            string name = Tribes.Name(tribe);
            var icon = Tribes.Icon(tribe);
            if (icon == null) return Chip(name, active, clicked, compact: true);

            var circle = new Ellipse { Width = 24, Height = 24, Fill = icon };
            var ring = new Ellipse
            {
                Width = 25, Height = 25,
                StrokeThickness = active ? 2 : 1,
                Stroke = active ? Skin.B(Skin.GoldHot) : Skin.Alpha(Skin.Gold, 0x55)
            };

            var face = new Grid { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Center };
            if (active)
            {
                // A halo, not a glow effect: on a layered window some bitmap effects fall back to
                // software rendering, and this costs one more ellipse.
                face.Children.Add(new Ellipse { Width = 28, Height = 28, Fill = Skin.Alpha(Skin.GoldHot, 0x30) });
            }
            face.Children.Add(circle);
            face.Children.Add(ring);

            var caption = new TextBlock
            {
                Text = name,
                FontSize = 9.5,
                Foreground = active ? Skin.B(Skin.GoldHot) : Skin.Muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };

            var stack = new StackPanel { Width = 40 };
            stack.Children.Add(face);
            stack.Children.Add(caption);

            var chip = new Border
            {
                Child = stack,
                Padding = new Thickness(0, 1, 0, 2),
                Margin = new Thickness(0, 0, 4, 4),
                Background = Brushes.Transparent,
                Cursor = banned ? Cursors.Arrow : Cursors.Hand,
                ToolTip = banned
                    ? "本局禁用：" + name
                    : tribe == Tribes.Neutral
                        ? "中立：没有种族"
                        : tribe == Tribes.AllTypes
                            ? "全能：算作所有种族（融合怪）"
                            : name,
                // Once a type is chosen the others step back, so "which one is on" reads at a glance
                // rather than as a hunt for a slightly brighter ring. A banned type is dimmer than
                // any narrowing: it is not on the menu at all.
                Opacity = banned ? 0.32 : !active && narrowed ? 0.45 : 1.0
            };
            // A quick tooltip: moving along the row should name the types, not wait two seconds.
            ToolTipService.SetInitialShowDelay(chip, 250);
            ToolTipService.SetShowDuration(chip, 8000);
            if (!banned) chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; clicked?.Invoke(); };
            return chip;
        }

        // ------------------------------------------------------------------ sets and narrowings

        private IEnumerable<Card> Source()
        {
            switch (_tab)
            {
                // The tavern's stock, not every minion in the file: 282 buyable instead of 601 that
                // include the timewarped echoes, the buddies and the summons. Those three are their
                // own sets below, so nothing is lost — it is only out of the wall a deck is built from.
                case "minion": return _store.ShopMinions();
                case "tavernspell": return _store.TavernSpells();
                // The Battlecruiser upgrades are tavern spells, not shop stock, but the player
                // who meets one looks for it among the spells — 法术 carries them, and the kind
                // row's 战列巡航舰 chip narrows to them alone.
                case "spell": return _store.PlainSpells().Concat(_store.BattlecruiserSpells());
                case "trinket": return _store.OfType("trinket");
                case "buddy": return _store.Buddies();
                case "summon": return _store.Summons();
                case "darkgift": return _store.DarkGifts();
                case "darkmoon": return _store.DarkmoonPrizes();
                case "timewarp": return _store.Timewarped();
                case "anomaly": return _store.Anomalies();
                // The hero wall counts its heroes, not its heroes plus their powers: the powers ride
                // along inside each hero's unit, and counting them here would double the number.
                case "hero": return _store.All.Where(c => c.IsHero);
                case "other": return _store.All.Where(c => c.IsQuest || c.IsReward);
                default: return _store.All;
            }
        }

        /// <summary>
        /// 单打 / 双打. The snapshot only marks the exclusives (59 duos-only, 11 solos-only), so the
        /// filter is the complement: a card with neither mark is in both queues and must survive
        /// either choice — hiding it in "单打" would empty half the shop.
        ///
        /// <para>The row hides on a set with no exclusives at all: on 衍生物 every card is in both
        /// queues, so all three chips would draw the same wall.</para>
        /// </summary>
        private List<KeyValuePair<string, string>> ModeChips()
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var card in Source())
            {
                if (card.DuosOnly || card.SolosOnly)
                {
                    list.Add(Kind("solo", "单打"));
                    list.Add(Kind("duo", "双打"));
                    break;
                }
            }
            return list;
        }

        private bool MatchMode(Card card)
        {
            if (_mode == null) return true;
            return _mode == "duo" ? !card.SolosOnly : !card.DuosOnly;
        }

        private List<KeyValuePair<string, string>> KindChips()
        {
            var list = new List<KeyValuePair<string, string>>();
            switch (_tab)
            {
                case "trinket":
                    list.Add(Kind("lesser", "小饰品"));
                    list.Add(Kind("greater", "大饰品"));
                    break;

                case "minion":
                case "tavernspell":
                case "spell":
                case "buddy":
                case "darkmoon":
                    Tiers(list);
                    break;

                case "summon":
                    list.Add(Kind("token", "衍生物"));
                    list.Add(Kind("power", "英雄技能"));
                    break;

                case "timewarp":
                    list.Add(Kind("minion", "随从"));
                    list.Add(Kind("spell", "法术"));
                    break;

                case "hero":
                    // The hero's own power is part of its unit now, so the only thing left to
                    // narrow is whether the unit brings a buddy with it.
                    list.Add(Kind("buddy", "有伙伴"));
                    list.Add(Kind("alone", "没伙伴"));
                    break;

                case "other":
                    list.Add(Kind("quest", "任务"));
                    list.Add(Kind("reward", "奖励"));
                    break;
            }
            return list;
        }

        /// <summary>A tier row is one whose chips are the game's tavern-tier shields; the other
        /// rows carry words (小饰品, 衍生物, 有伙伴…) and keep their own 全部 chip.</summary>
        private static bool IsTierRow(List<KeyValuePair<string, string>> kinds) =>
            kinds.Any(k => int.TryParse(k.Key, out _));

        /// <summary>The tier the wall opens on: the live match's own tavern tier first, then the
        /// one the player picked last session, then tier 1. If that tier has no cards in the
        /// current set (a spell wall starting at tier 2, say), the lowest tier offered stands in.</summary>
        private string DefaultKind(List<KeyValuePair<string, string>> kinds)
        {
            if (!IsTierRow(kinds)) return null;
            int wanted = _match is { Live: true, Tier: > 0 } live ? live.Tier
                       : CodexSettings.LastTier > 0 ? CodexSettings.LastTier
                       : 1;
            string key = wanted.ToString();
            if (kinds.Any(k => k.Key == key)) return key;
            foreach (var k in kinds)
                if (int.TryParse(k.Key, out _)) return k.Key;
            return null;
        }

        /// <summary>Tavern tiers present in the set, as narrowed so far. "无等级" is only offered
        /// when there is something tiered to contrast it with: on a wall of untiered spells the
        /// choice would be a row whose only option means "all".</summary>
        private void Tiers(List<KeyValuePair<string, string>> list)
        {
            var tiers = new SortedSet<int>();
            bool untiered = false;
            foreach (var card in Source().Where(MatchMode))
            {
                if (card.Tier is int tier) tiers.Add(tier);
                else untiered = true;
            }
            foreach (int tier in tiers) list.Add(Kind(tier.ToString(), tier + " 级"));
            if (untiered && tiers.Count > 0) list.Add(Kind("none", "无等级"));
        }

        /// <summary>What the second row is asking, which is not the same question in every set.</summary>
        private string KindCaption()
        {
            switch (_tab)
            {
                case "trinket": return "大小";
                case "hero": return "伙伴";
                case "timewarp":
                case "other":
                case "summon":
                    return "类别";
                case "minion":
                case "tavernspell":
                case "spell":
                case "buddy":
                case "darkmoon":
                    return "等级";
                default:
                    return "筛选";
            }
        }

        private static KeyValuePair<string, string> Kind(string key, string label) =>
            new KeyValuePair<string, string>(key, label);

        // ------------------------------------------------------------------ keywords

        /// <summary>
        /// The keywords a card is printed with, in the order a player thinks of them rather than
        /// alphabetically or by how many cards carry them: 战吼 and 亡语 first because they are what
        /// a shop decision turns on, the timing ones next (回合结束时 is the third question a card
        /// answers), then the combat keywords, then the rest. A fixed order means a chip stays where
        /// the hand expects it when the set changes.
        /// </summary>
        private static readonly string[] KeywordOrder =
        {
            "Battlecry", "Deathrattle", "End of Turn", "Start of Turn", "Start of Combat",
            "Taunt", "Divine Shield", "Reborn", "Windfury", "Resilient", "Venomous", "Magnetic", "Rally",
            "Discover", "Aura", "Avenge", "Activate", "Refresh", "Choose One", "Stealth",
            "Immune", "Secret", "Pass", "Spellcraft"
        };

        private static readonly Dictionary<string, string> KeywordNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Battlecry"] = "战吼",
                ["Deathrattle"] = "亡语",
                ["End of Turn"] = "回合结束时",
                ["Start of Turn"] = "回合开始时",
                ["Start of Combat"] = "战斗开始时",
                ["Taunt"] = "嘲讽",
                ["Divine Shield"] = "圣盾",
                ["Reborn"] = "复生",
                ["Windfury"] = "风怒",
                ["Resilient"] = "坚韧",
                ["Venomous"] = "剧毒",
                ["Poisonous"] = "剧毒",
                ["Magnetic"] = "磁力",
                ["Rally"] = "进击",
                ["Discover"] = "发现",
                ["Aura"] = "光环",
                ["Avenge"] = "复仇",
                ["Activate"] = "激活",
                ["Refresh"] = "刷新",
                ["Choose One"] = "抉择",
                ["Stealth"] = "潜行",
                ["Immune"] = "免疫",
                ["Secret"] = "奥秘",
                ["Pass"] = "传递",
                ["Spellcraft"] = "法术工艺",
                ["Charge"] = "冲锋",
                ["Rush"] = "突袭",
                ["Lifesteal"] = "吸血",
                ["battlecruiser"] = "战列巡航舰"
            };

        private static string KeywordLabel(string keyword) =>
            KeywordNames.TryGetValue(keyword, out string name) ? name : keyword;

        /// <summary>
        /// The keywords that occur in the set as narrowed so far. A keyword nothing in the set has
        /// is not offered — a chip that can only empty the wall is a trap, not a filter.
        /// </summary>
        private List<string> KeywordsForTab()
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (_tab == "hero")
            {
                // The hero wall filters by its heroes' 技能: a keyword a power carries puts every
                // hero who owns that power under the chip. The heroes themselves carry no
                // keywords of their own, so the powers are where the row reads from.
                foreach (var hero in Source().Where(MatchMode).Where(MatchKind))
                {
                    foreach (var power in _store.PowersOf(hero))
                    {
                        if (power.Keywords == null) continue;
                        foreach (var keyword in power.Keywords)
                        {
                            if (string.IsNullOrEmpty(keyword)) continue;
                            counts.TryGetValue(keyword, out int seen);
                            counts[keyword] = seen + 1;
                        }
                    }
                }
            }
            else
            {
                foreach (var card in Source().Where(MatchMode).Where(MatchKind).Where(MatchTurn))
                {
                    if (card.Keywords == null) continue;
                    foreach (var keyword in card.Keywords)
                    {
                        if (string.IsNullOrEmpty(keyword)) continue;
                        counts.TryGetValue(keyword, out int seen);
                        counts[keyword] = seen + 1;
                    }
                }
            }

            // The Battlecruiser upgrades are tavern spells the player looks for under their own
            // word — but as a keyword of the 法术 wall, not a tier row chip: they are what a
            // hero upgrades a spell into, not a tavern tier. Only the 法术 tab carries it;
            // 酒馆法术 keeps the shop stock the word belongs to.
            if (_tab == "spell")
            {
                int n = Source().Count(c => c.HasCategory("battlecruiser")
                                            && MatchMode(c) && MatchKind(c) && MatchTurn(c));
                if (n > 0) counts["battlecruiser"] = n;
            }

            var list = new List<string>();
            if (counts.Remove("battlecruiser", out _)) list.Add("battlecruiser");   // the word leads the row
            foreach (var keyword in KeywordOrder)
            {
                if (counts.Remove(keyword, out _)) list.Add(keyword);
            }
            // A keyword the table above has not been taught yet is still offered, after the known
            // ones, most common first.
            foreach (var pair in counts.OrderByDescending(p => p.Value)) list.Add(pair.Key);
            return list;
        }

        private bool MatchKeyword(Card card)
        {
            if (_keyword == null) return true;
            // 战列巡航舰 is a word chip, not a keyword the file prints on cards: it reads the
            // category. On the hero wall a keyword lives on the hero's powers, not the hero.
            if (_keyword == "battlecruiser") return card.HasCategory("battlecruiser");
            if (_tab == "hero") return _store.PowersOf(card).Any(p => p.HasKeyword(_keyword));
            return card.HasKeyword(_keyword);
        }

        /// <summary>
        /// The types that actually occur in this set — a trinket wall gets the tribe row, a hero wall
        /// does not (heroes have no types and an empty row would be a lie).
        ///
        /// <para>Two of the entries are not tribes: 中立 for the cards with no type at all (118 in
        /// the file, 33 of them buyable) and 全能 for the amalgams, which the snapshot tags "All".
        /// Without them, 118 minions were unreachable by any tribe chip, and the amalgams only
        /// turned up as a side effect of every other tribe.</para>
        /// </summary>
        private List<string> TribesForTab()
        {
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool neutral = false;
            foreach (var card in Source().Where(MatchMode).Where(MatchKind).Where(MatchTurn))
            {
                // Client-only spells and heroes in older caches can omit minionTypes.
                // Only an untyped minion belongs under the neutral filter.
                if (card.Tribes is { Count: > 0 } tribes) present.UnionWith(tribes);
                else if (card.IsMinion) neutral = true;
            }

            var list = new List<string>();
            if (neutral) list.Add(Tribes.Neutral);
            foreach (var tribe in Tribes.Keys)
                if (present.Contains(tribe)) list.Add(tribe);
            if (present.Contains(Tribes.AllTypes)) list.Add(Tribes.AllTypes);
            return list;
        }

        /// <summary>Does a card pass the tribe chip? 中立 and 全能 are answered literally; a real
        /// tribe also answers yes for an amalgam, because it is genuinely every type.</summary>
        private bool MatchesTribe(Card card)
        {
            if (_tribe == null) return true;
            if (string.Equals(_tribe, Tribes.Neutral, StringComparison.OrdinalIgnoreCase)) return card.HasNoTribe;
            if (string.Equals(_tribe, Tribes.AllTypes, StringComparison.OrdinalIgnoreCase)) return card.IsEveryTribe;
            return card.IsTribe(_tribe);
        }

        /// <summary>
        /// The turns a Dark Gift is actually on offer on, as one chip each. The snapshot gives every
        /// gift a window rather than a single turn, so the chips are the union of those windows —
        /// 3 to 12 this season — instead of a list of windows: a player asking "what can I get on
        /// turn 6" wants one chip, not four ranges to compare against 6.
        /// </summary>
        private List<KeyValuePair<string, string>> TurnChips()
        {
            var turns = new SortedSet<int>();
            foreach (var card in Source())
            {
                if (card.GiftMinTurn is not int low) continue;
                int high = card.GiftMaxTurn ?? low;
                for (int turn = low; turn <= high; turn++) turns.Add(turn);
            }

            var list = new List<KeyValuePair<string, string>>(turns.Count);
            foreach (int turn in turns) list.Add(Kind(turn.ToString(), turn.ToString()));
            return list;
        }

        /// <summary>Is this gift on offer on the chosen turn? Both ends of the window are inclusive,
        /// and no window at all (a record older than the field) never matches a turn.</summary>
        private bool MatchTurn(Card card) => _turn is not int turn || card.OfferedOn(turn);

        private bool MatchTimewarpKind(Card card)
        {
            if (_tab != "timewarp" || _timewarpKind == null) return true;
            // The card snapshot encodes the small/large pools by tavern tier: minor timewarps
            // are tier 3 and major timewarps are tier 5. Apply this to both minions and spells.
            return _timewarpKind == "small" ? card.Tier == 3 : card.Tier == 5;
        }

        private bool MatchKind(Card card)
        {
            if (_kind == null) return true;

            switch (_tab)
            {
                case "trinket":
                    return string.Equals(card.TrinketTier ?? string.Empty, _kind, StringComparison.OrdinalIgnoreCase);

                case "minion":
                case "tavernspell":
                case "spell":
                case "buddy":
                case "darkmoon":
                    if (_kind == "none") return card.Tier == null;
                    return int.TryParse(_kind, out int wanted) && card.Tier == wanted;

                case "summon":
                    return _kind == "power" ? card.HasCategory("heroPower") : card.HasCategory("token");

                case "timewarp":
                    return _kind == "spell" ? card.IsSpell : card.IsMinion;

                case "hero":
                    return _kind == "buddy" ? _store.CompanionOf(card) != null : _store.CompanionOf(card) == null;

                case "other":
                    return _kind == "quest" ? card.IsQuest : card.IsReward;
            }
            return true;
        }

        // ------------------------------------------------------------------ state

        /// <summary>Switch sets from code (the screenshot mode, and later the tray).</summary>
        public void ShowTab(string tab)
        {
            string key = NormaliseTab(tab);
            if (key == null || _tab == key) return;
            _tab = key;
            _kind = null;      // a tier, a size and a type all mean different things per set
            _timewarpKind = null;
            _turn = null;      // and only the Dark Gift wall has turns at all
            _keyword = null;
            _tribe = null;
            // Entering the Dark Gift wall with the follow on puts the round being played back on:
            // the question the wall answers is "this turn", and the game is the one who knows it.
            if (_turnFollow && _match is { Live: true, Turn: > 0 } m && _tab == "darkgift") _turn = m.Turn;
            CloseDetail();     // its card may not be in the drawer that is opening
            // The mode survives a set change: which queue you are in is a fact about the player,
            // not about the drawer you just opened.
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        private void ShowTimewarpKind(string kind)
        {
            if (_timewarpKind == kind) return;
            _timewarpKind = kind;
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        public void ShowKind(string kind)
        {
            string key = NormaliseKind(kind);
            if (_kind == key) return;
            _kind = key;
            if (key != null && int.TryParse(key, out int tier))
            {
                // A tier picked by hand is the player's answer: it survives a match upgrade in
                // this session and becomes the default on the next launch.
                _tierPickedByHand = true;
                CodexSettings.LastTier = tier;
                CodexSettings.Save();
            }
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        /// <summary>Narrow the Dark Gift wall to what can be offered on a turn. Null (or 全部/0) is
        /// every turn; anything unparsable is treated as "no narrowing" rather than an empty wall.</summary>
        public void ShowTurn(string turn)
        {
            string text = turn?.Trim();
            int? value = int.TryParse(text, out int number) && number > 0 ? number : (int?)null;
            if (value == _turn) return;
            _turn = value;
            // A turn picked by hand is the player's question, not the game's: the follow stops
            // until the 对局 row's turn chip turns it back on.
            _turnFollow = false;
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        // ------------------------------------------------------------------ 对局模式

        /// <summary>The watcher thread's report. Runs on the dispatcher; ignored entirely once a
        /// fake match is injected, so a screenshot run cannot be fought over by the real client.</summary>
        private void OnMatchState(MatchState state)
        {
            if (_matchInjected) return;
            ApplyMatch(state);
        }

        /// <summary>The HUD blocks already show the lobby's heroes on the board's left column;
        /// when the codex lives beside the board too, the strip inside is a duplicate. Default on —
        /// the docked window (--nofloat, screenshots) keeps it.</summary>
        public bool ShowRivals = false;   // the codex is a card reference; the rivals strip is the HUD's job

        /// <summary>The HUD blocks and the codex share one watcher; the HUD forwards every report
        /// it sees, so the codex's 对局 row and 对手 strip stay in step with the floating blocks.</summary>
        public void FeedMatch(MatchState state) => OnMatchState(state);

        /// <summary>The last state fed in — the demo path reads the fake match back out of here so
        /// the floating blocks show exactly what the codex wall shows.</summary>
        public MatchState CurrentMatch => _match;
        internal (int? Solo, int? Duos) Ratings { get; private set; }
        internal event Action RatingsChanged;
        internal void SetRatings(int? solo, int? duos)
        {
            Ratings = (solo, duos);
            RatingsChanged?.Invoke();
        }

        public void OpenStandalone()
        {
            try
            {
                var window = new CodexWindow(_store, _art, watchMatch: true);
                window.Show();
            }
            catch { }
        }

        public void Dispose()
        {
            _store.CardsChanged -= OnCardsChanged;
            _art.Fetched -= OnArtFetched;
            CodexSettings.CardWidthChanged -= OnCardWidthChanged;
            CodexSettings.HoverWidthChanged -= OnHoverWidthChanged;
            _watcher?.Dispose();
            _watcher = null;
        }

        private void ApplyMatch(MatchState state)
        {
            _match = state;
            // The live reader is the source of truth for the queue. Outside a match the normal
            // manual filter is restored; inside one the wall follows the detected queue.
            _mode = state is { Live: true } ? (state.Duos ? "duo" : "solo") : null;
            // The wall only answers to the lobby's types (and the Dark Gift wall to the round);
            // everything else lives in the header, so the wall is not rebuilt on every counter.
            string wall = state?.WallKey() ?? "";
            string header = state?.HeaderKey() ?? "";
            bool wallChanged = wall != _wallKey, headerChanged = header != _headerKey;
            _wallKey = wall;
            _headerKey = header;
            bool turnApplied = false;
            // The Dark Gift wall's question ("what can I be offered THIS turn") answers itself
            // while the follow is on; picking a turn by hand in ShowTurn stops it.
            if (_turnFollow && _tab == "darkgift" && state is { Live: true, Turn: > 0 } live && _turn != live.Turn)
            {
                _turn = live.Turn;
                turnApplied = true;
            }
            // The tier row follows the player's own tavern tier while the match runs — unless the
            // player picked one by hand, in which case their answer wins until they relaunch.
            bool tierApplied = false;
            if (state is { Live: true, Tier: > 0 } liveTier && !_tierPickedByHand
                && liveTier.Tier != _followTier)
            {
                _followTier = liveTier.Tier;
                var kinds = KindChips();
                string want = liveTier.Tier.ToString();
                if (IsTierRow(kinds) && kinds.Any(k => k.Key == want) && _kind != want)
                {
                    _kind = want;
                    tierApplied = true;
                }
            }
            if (wallChanged || turnApplied || tierApplied)
            {
                RefreshChips();
                Rebuild();
            }
            else if (headerChanged)
            {
                // Gold, combat phase and standings affect the match bar only.
                // Keep the active filters (and the user's current hover) intact.
                RefreshMatchBar();
            }
        }

        /// <summary>A synthetic match for screenshots and design checks — no client needed.
        /// <paramref name="banned"/> is a comma list of tribe keys or their words (鱼人,龙). The
        /// lobby is invented out of the snapshot's own heroes, and the current opponent is given a
        /// last board out of its shop minions, so the strips render with real art.</summary>
        public void SetFakeMatch(int turn, string banned, bool spectator = false)
        {
            _matchInjected = true;
            var state = new MatchState { Live = true, Turn = turn, Combat = false, LocalPlayerId = spectator ? 0 : 1 };
            if (spectator)
            {
                state.Spectating = true;
                state.WatchedSeat = 1;
                state.WatchedName = "演示玩家";
            }
            if (!string.IsNullOrEmpty(banned))
                foreach (string word in banned.Split(','))
                {
                    string key = Tribes.KeyOf(word.Trim());
                    if (key != null) state.Banned.Add(key);
                }
            foreach (string key in Tribes.Keys)
                if (!state.Banned.Contains(key)) state.Available.Add(key);

            var heroes = new List<Card>(_store.All.Where(c => c.IsHero));
            var shop = new List<Card>(_store.ShopMinions());
            if (heroes.Count > 0)
            {
                int step = 7;
                for (int i = 0; i < 8; i++)
                {
                    var hero = heroes[(i * step) % heroes.Count];
                    state.Players.Add(new PlayerInfo
                    {
                        PlayerId = i + 1,
                        Name = i == 0 ? "你" : "对手 " + (char)('A' + i - 1),
                        HeroCardId = hero.ExternalId,
                        Tier = Math.Max(1, Math.Min(6, (turn + 1) / 2 - (i % 2))),
                        Place = i + 1,
                        PortraitSlot = i,
                        PortraitTier = Math.Max(1, Math.Min(6, (turn + 1) / 2 - (i % 2))),
                        Local = i == 0,
                        CurrentOpponent = i == 1
                    });
                }
                state.OpponentPlayerId = 2;
                state.Tier = state.Players[0].Tier;
                state.SpellAttack = 2; state.SpellHealth = 1;
                state.GemAttack = 3; state.GemHealth = 3;
                state.Gold = 7; state.MaxGold = 10; state.GoldNextTurn = 3;
                state.Effects.Add(new MatchEffectInfo { Id = "spell", Label = "法强", Text = "+2/+1" });
                state.Effects.Add(new MatchEffectInfo { Id = "gem", Label = "宝石", Text = "+4/+4" });
                state.Effects.Add(new MatchEffectInfo { Id = "gold", Label = "下回合金币", Text = "+3" });
                state.Effects.Add(new MatchEffectInfo { Id = "refresh", Label = "免费刷新", Text = "+2" });
                state.Effects.Add(new MatchEffectInfo { Id = "shop", Label = "商店随从", Text = "+4/+4" });
                state.Effects.Add(new MatchEffectInfo { Id = "undead", Label = "亡灵攻击", Text = "+12" });
                state.Effects.Add(new MatchEffectInfo { Id = "beetle", Label = "甲虫", Text = "8/6" });
                var board = new List<MinionInfo>();
                for (int i = 0; i < 6 && shop.Count > 0; i++)
                {
                    var mn = shop[(i * 13 + 5) % shop.Count];
                    board.Add(new MinionInfo { CardId = mn.ExternalId, Attack = 4 + i, Health = 6 - i / 2, Golden = i == 2, Position = i + 1 });
                }
                if (board.Count > 0)
                {
                    // Demo-only hover sample: this never enters the live reader or saved match data.
                    board[0].Attack = 17;
                    board[0].Health = 22;
                    board[0].Keywords.Add("嘲讽");
                    board[0].Keywords.Add("圣盾");
                    board[0].Keywords.Add("风怒");
                    board[0].Keywords.Add("复生");
                    board[0].Keywords.Add("坚韧");
                    board[0].Buffs.Add(new BuffInfo
                        { EntityId = 1, SourceCardId = "BG20_GEM", Attack = 3, Health = 3 });
                    board[0].Buffs.Add(new BuffInfo
                        { EntityId = 2, SourceCardId = "BG_EX1_014t", Attack = 1, Health = 1 });

                    // Keep the sample varied but repeatable for a given turn. Put the three
                    // poison/stealth effects on separate minions so each visual can be inspected.
                    string[] pool = { "嘲讽", "圣盾", "风怒", "复生", "坚韧", "亡语" };
                    string[] featured = { "剧毒", "烈毒", "潜行" };
                    var random = new Random(turn);
                    for (int i = 1; i < board.Count; i++)
                    {
                        var minion = board[i];
                        minion.Keywords.Add(featured[(i - 1) % featured.Length]);
                        int extra = 1 + random.Next(2);
                        for (int k = 0; k < extra; k++)
                        {
                            string keyword = pool[random.Next(pool.Length)];
                            if (!minion.Keywords.Contains(keyword)) minion.Keywords.Add(keyword);
                        }
                        minion.Buffs.Add(new BuffInfo
                        {
                            EntityId = 10 + i,
                            SourceCardId = i % 2 == 0 ? "BG20_GEM" : "BG_EX1_014t",
                            Attack = i % 2 == 0 ? 3 : 1,
                            Health = i % 2 == 0 ? 3 : 1
                        });
                    }
                }
                state.LastBoards[2] = board;
                state.RecruitBoard = board.Take(5).Select((c,i)=>new MinionInfo
                    {CardId=c.CardId,EntityId=200+i,Position=i+1}).ToList();
                for(int i=0;i<Math.Min(5,board.Count);i++)
                {
                    state.ShopOffers.Add((i+1,board[i].CardId,true));
                    state.ShopEntities[i+1]=300+i;
                }
            }
            ApplyMatch(state);
        }

        private void ToggleTurnFollow()
        {
            _turnFollow = !_turnFollow;
            if (_turnFollow && _tab == "darkgift" && _match is { Live: true, Turn: > 0 } m && _turn != m.Turn)
            {
                _turn = m.Turn;
                Rebuild();
                _scroll.ScrollToTop();
            }
            RefreshChips();
        }

        /// <summary>The 对局 row: the round and its phase, the follow switch, the local player's
        /// running counters, and the lobby's types as the game draws them — available circles
        /// bright, banned ones dimmed out of the way.</summary>
        private void RefreshMatchBar()
        {
            RefreshRivals(_match);
            if (_match is not { Live: true } m)
            {
                _matchBox.Visibility = Visibility.Collapsed;
                return;
            }
            _matchBox.Visibility = Visibility.Visible;
            _matchRow.Children.Clear();
            _matchRow.Children.Add(Chip(
                m.Turn > 0 ? $"第 {m.Turn} 回合 · {(m.Combat ? "战斗" : "招募")}{(m.Duos ? " · 双打" : "")}" : "对局中",
                _turnFollow,
                ToggleTurnFollow,
                tip: _turnFollow ? "回合自动跟随对局（黑暗之赐页）；点一下改为手动挑选" : "点一下恢复自动跟随当前回合"));
            _matchRow.Children.Add(Chip("只看本局", _matchOnly,
                () => { _matchOnly = !_matchOnly; RefreshChips(); Rebuild(); },
                tip: "隐藏本局禁用种族的卡（中立与全能不受影响）"));

            // The local player's counters, the way the shop shows them: only the ones with a
            // number on them, and each pointing at the drawer that would answer "so what do I buy".
            if (m.Tier > 0)
                _matchRow.Children.Add(Chip("酒馆 " + m.Tier + " 级", false, () => { }, tip: "你的酒馆等级"));
            if (m.SpellAttack != 0 || m.SpellHealth != 0)
                _matchRow.Children.Add(Chip($"法强 +{m.SpellAttack}/+{m.SpellHealth}", false, () => ShowTab("tavernspell"),
                    tip: "酒馆法术的额外加成（点开酒馆法术页）"));
            if (m.GemAttack != 0 || m.GemHealth != 0)
                _matchRow.Children.Add(Chip($"宝石 +{m.GemAttack}/+{m.GemHealth}", false, () => ShowTribe("Quilboar"),
                    tip: "每颗鲜血宝石的额外加成（点开野猪人）"));
            if (m.ElementalAttack != 0 || m.ElementalHealth != 0)
                _matchRow.Children.Add(Chip($"元素 +{m.ElementalAttack}/+{m.ElementalHealth}", false, () => ShowTribe("Elemental"),
                    tip: "酒馆中元素的额外加成（点开元素）"));
            if (m.GoldNextTurn != 0)
                _matchRow.Children.Add(Chip("下回合 +" + m.GoldNextTurn + " 金", false, () => { }, tip: "下一回合的额外金币"));
            if (m.Gold > 0)
                _matchRow.Children.Add(Chip(m.Gold + "/" + (m.MaxGold > 0 ? m.MaxGold : 10) + " 金", false, () => { }, tip: "本回合剩余金币"));

            foreach (string key in Tribes.Keys)
                _matchRow.Children.Add(MatchTribeDot(key, m.Available.Contains(key, StringComparer.OrdinalIgnoreCase)));
        }

        /// <summary>The 对手 strip: every lobby player's hero portrait (click = the hero's codex
        /// sheet), tavern tier and name; under a player who has fought us, the board they brought,
        /// minion by minion, each clickable the same way.</summary>
        private void RefreshRivals(MatchState m)
        {
            if (!ShowRivals || m == null || !m.Live || m.Players.Count == 0)
            {
                _rivalsBox.Visibility = Visibility.Collapsed;
                return;
            }
            _rivalsBox.Visibility = Visibility.Visible;
            _rivalsRow.Children.Clear();
            var players = m.Players
                .OrderBy(p => p.Local ? 0 : 1)
                .ThenBy(p => p.Place == 0 ? 99 : p.Place)
                .ToList();
            int localId = players.FirstOrDefault(p => p.Local)?.PlayerId ?? 0;
            foreach (var p in players)
            {
                var col = new StackPanel { Width = 92, Margin = new Thickness(0, 0, 8, 4) };
                // A spent hero stays on the board to watch; the strip keeps the seat but steps it back.
                if (p.Dead) col.Opacity = 0.4;

                Card hero = ResolveMemoryCard(p.HeroCardId);
                if (hero != null)
                {
                    var tile = new CardTile(hero, _art, 88);
                    tile.Activate += t => ShowDetail(t.Card);
                    tile.ToolTip = hero.Name + "　—　点击看英雄图鉴";
                    col.Children.Add(tile);
                    // The strip is built before layout, and the decoder measures its own width:
                    // the load is queued for when the tile is attached.
                    Dispatcher.BeginInvoke(new Action(() => tile.Load()), DispatcherPriority.Background);
                }
                else
                {
                    col.Children.Add(new Border
                    {
                        Width = 88,
                        Height = Math.Round(88 * CardTile.Aspect),
                        Background = Skin.Alpha(Skin.Gold, 0x12),
                        CornerRadius = new CornerRadius(6),
                        BorderBrush = Skin.LineSoft,
                        BorderThickness = new Thickness(1),
                        Child = new TextBlock
                        {
                            Text = "?",
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = Skin.Muted
                        },
                        ToolTip = "未知英雄 " + (p.HeroCardId ?? "")
                    });
                }

                var meta = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 3, 0, 0)
                };
                if (TierBadges.Icon(p.Tier) is ImageSource shield)
                    meta.Children.Add(new Image
                    {
                        Source = shield,
                        Height = 16,
                        Width = Math.Round(16 * TierBadges.Aspect),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                meta.Children.Add(new TextBlock
                {
                    Text = (p.Place > 0 && !p.Local ? p.Place + ". " : "")
                         + (p.TeammateId > 0 && p.TeammateId == localId ? "队友·" : "")
                         + (p.Name ?? "玩家 " + p.PlayerId),
                    FontSize = 9.5,
                    Foreground = p.Local ? Skin.B(Skin.GoldHot) : p.CurrentOpponent ? Skin.Text : Skin.Muted,
                    MaxWidth = 84,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(3, 0, 0, 0)
                });
                col.Children.Add(meta);

                if (m.LastBoards.TryGetValue(p.PlayerId, out var board) && board.Count > 0)
                {
                    var minis = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
                    foreach (var mn in board.Take(7))
                    {
                        Card card = ResolveMemoryCard(mn.CardId);
                        if (card == null) continue;
                        var mini = new CardTile(card, _art, 30);
                        mini.Activate += t => ShowDetail(t.Card);
                        mini.ToolTip = MinionHover.Build(mn, _store);
                        ToolTipService.SetShowDuration(mini, 20000);
                        minis.Children.Add(mini);
                        Dispatcher.BeginInvoke(new Action(() => mini.Load()), DispatcherPriority.Background);
                    }
                    if (minis.Children.Count > 0) col.Children.Add(minis);
                }

                _rivalsRow.Children.Add(col);
            }
        }

        /// <summary>The snapshot card behind an id read out of the client. Golden copies and summons
        /// carry variant suffixes ("BG28_603t8", "…e2") over the base card's id; the base is the same
        /// picture, so a miss strips the suffix and asks again. Null when nothing matches.</summary>
        private Card ResolveMemoryCard(string cardId)
        {
            var card = _store.ByExternalId(cardId);
            if (card == null && !string.IsNullOrEmpty(cardId))
            {
                string stripped = Regex.Replace(cardId, @"(t\d+)?e?\d*$", "");
                if (stripped != cardId && stripped.Length > 4) card = _store.ByExternalId(stripped);
            }
            return card;
        }

        /// <summary>One type as the match bar shows it: the game's own circle, bright while the
        /// lobby has it, a dimmed shell while it is banned. An available circle is a shortcut into
        /// the same narrowing the 种族 row offers.</summary>
        private FrameworkElement MatchTribeDot(string tribe, bool available)
        {
            string name = Tribes.Name(tribe);
            var icon = Tribes.Icon(tribe);
            var dot = icon == null
                ? (UIElement)new TextBlock
                {
                    Text = name,
                    FontSize = 10.5,
                    Foreground = Skin.Muted,
                    VerticalAlignment = VerticalAlignment.Center
                }
                : new Ellipse { Width = 20, Height = 20, Fill = icon };
            var face = new Grid { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            face.Children.Add(dot);
            face.Children.Add(new Ellipse
            {
                Width = 21, Height = 21,
                StrokeThickness = 1,
                Stroke = available ? Skin.Alpha(Skin.Gold, 0x55) : Skin.LineSoft
            });
            var chip = new Border
            {
                Margin = new Thickness(0, 0, 3, 4),
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = available ? 1.0 : 0.32,
                Cursor = available ? Cursors.Hand : Cursors.Arrow,
                ToolTip = available ? name : "本局禁用：" + name,
                Child = face
            };
            ToolTipService.SetInitialShowDelay(chip, 200);
            ToolTipService.SetShowDuration(chip, 8000);
            if (available) chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowTribe(tribe); };
            return chip;
        }

        /// <summary>Is this card even in this lobby? A card with no type (中立) or printed 全能 is
        /// always in; anything else must carry at least one type the lobby got. The complement of
        /// m_availableRacesInBattlegroundsExcludingAmalgam is the ban, and 全能 (the amalgam) is
        /// deliberately not on that list.</summary>
        private bool MatchLobby(Card card)
        {
            if (_match is not { Live: true } m || !_matchOnly) return true;
            if (card.Tribes == null || card.Tribes.Count == 0) return true;
            if (card.IsEveryTribe) return true;
            foreach (string tribe in card.Tribes)
                if (m.Available.Contains(tribe, StringComparer.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Either a key or the word on the chip, so a command line can say 有伙伴 as well as
        /// buddy. A bare number ("5") is a tier and is passed through untouched.</summary>
        private string NormaliseKind(string kind)
        {
            if (string.IsNullOrWhiteSpace(kind)) return null;
            string key = kind.Trim();
            foreach (var pair in KindChips())
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Key;
                if (string.Equals(pair.Value, key, StringComparison.OrdinalIgnoreCase)) return pair.Key;
            }
            return key;
        }

        /// <summary>单打 / 双打, or null for both queues.</summary>
        public void ShowMode(string mode)
        {
            string key = NormaliseMode(mode);
            if (_mode == key) return;
            _mode = key;
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        public void ShowKeyword(string keyword)
        {
            string key = NormaliseKeyword(keyword);
            if (_keyword == key) return;
            _keyword = key;
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        private static string NormaliseMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return null;
            switch (mode.Trim().ToLowerInvariant())
            {
                case "solo":
                case "solos":
                case "单人":
                case "单打":
                    return "solo";
                case "duo":
                case "duos":
                case "双人":
                case "双打":
                    return "duo";
            }
            return null;
        }

        /// <summary>Either the snapshot's own spelling ("Deathrattle") or the word on the chip.</summary>
        private static string NormaliseKeyword(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword)) return null;
            string key = keyword.Trim();
            foreach (var pair in KeywordNames)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Key;
                if (string.Equals(pair.Value, key, StringComparison.OrdinalIgnoreCase)) return pair.Key;
            }
            return key;   // a keyword with no Chinese name yet: matched as written
        }

        public void ShowTribe(string tribe)
        {
            string key = Tribes.KeyOf(tribe);
            if (_tribe == key) return;
            _tribe = key;
            RefreshChips();
            Rebuild();
            _scroll.ScrollToTop();
        }

        /// <summary>Accepts the keys as well as the labels, so a command line can say either.</summary>
        private static string NormaliseTab(string tab)
        {
            if (string.IsNullOrWhiteSpace(tab)) return null;
            foreach (var known in Tabs)
            {
                if (string.Equals(known[0], tab, StringComparison.OrdinalIgnoreCase)) return known[0];
                if (string.Equals(known[1], tab, StringComparison.OrdinalIgnoreCase)) return known[0];
            }
            return null;
        }

        /// <summary>Puts a query in the box (and applies it) without a keystroke.</summary>
        public void Search(string text)
        {
            _search.Text = text ?? string.Empty;
            _query = _search.Text;
            Rebuild();
        }

        private void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            _placeholder.Visibility = string.IsNullOrEmpty(_search.Text) ? Visibility.Visible : Visibility.Collapsed;
            _typing.Stop();
            _typing.Start();
        }

        /// <summary>
        /// The set, narrowed, in reading order: type group, then tavern tier, then cost, then name.
        /// Tier before cost is what makes a minion page read as a curve instead of as a price list.
        /// The four narrowings are independent and all optional — 酒馆法术 × 5 级 × 战吼 × 鱼人 is a
        /// legitimate question, and the wall is the answer to it.
        /// </summary>
        private List<Card> Filtered()
        {
            return Source()
                .Where(MatchLobby)
                .Where(MatchMode)
                .Where(MatchKind)
                .Where(MatchTimewarpKind)
                .Where(MatchTurn)
                .Where(MatchKeyword)
                .Where(MatchesTribe)
                .Where(c => CardStore.Matches(c, _query))
                .OrderBy(c => TypeRank(c.Type))
                .ThenBy(c => c.Tier ?? 99)
                .ThenBy(c => c.Cost ?? 0)
                // The gift wall reads as a schedule: what appears on turn 3 first, then turn 4.
                // Everywhere else GiftMinTurn is null and this changes nothing.
                .ThenBy(c => c.GiftMinTurn ?? 99)
                .ThenBy(c => c.Name, StringComparer.CurrentCulture)
                // The snapshot keeps one record per release of a card: the tentacle a hero power
                // summons appears seven times, identical in every field the wall can show. Reprints
                // are one card on a wall, so they are collapsed to the first in reading order.
                .DistinctBy(Reprint)
                .ToList();
        }

        /// <summary>Everything a tile can show about a card. Two records that agree on all of it are
        /// the same picture, whatever their ids say.</summary>
        private static string Reprint(Card card) =>
            string.Join("|", card.Name, card.Type, card.Tier, card.Cost, card.Attack, card.Health,
                card.TrinketTier, card.PlainText);

        private static int TypeRank(string type)
        {
            switch ((type ?? string.Empty).ToLowerInvariant())
            {
                case "minion": return 0;
                case "spell": return 1;
                case "trinket": return 2;
                case "hero": return 3;
                case "hero_power": return 4;
                case "quest": return 5;
                case "reward": return 6;
                case "anomaly": return 7;
                default: return 8;
            }
        }

        // ------------------------------------------------------------------ the wall

        private void Rebuild()
        {
            // The tiles the pointer is over are about to be thrown away, and a removed element gets
            // no MouseLeave — the preview would be left floating over the new wall.
            HideGhost();

            var groups = Units();

            // Warm the whole wall's pictures in the background before the pump asks for its first
            // tile — including while the codex is folded away behind the HUD pill. By the time the
            // codex is opened, the missing originals are already on disk and decoded in the LRU,
            // so a tile's Load() is a cache hit instead of a network wait.
            _art.WarmAsync(groups.SelectMany(g => g), Compact ? 64 : 192);

            int tiles = 0;
            foreach (var group in groups) tiles += group.Count;
            _count.Text = CountText(groups, tiles);
            if (_count.Parent is Border countBadge)
                countBadge.Visibility = _tab == "darkgift" ? Visibility.Collapsed : Visibility.Visible;

            double avail = _scroll.ActualWidth > 0 ? _scroll.ActualWidth : ActualWidth;
            avail -= Compact ? (_tab == "darkgift" ? 20 : 8) : 30;                           // scrollbar gutter and the viewer's padding
            if (avail < _minTile) { return; }                     // not laid out yet; SizeChanged comes back

            _list.Children.Clear();
            _rows.Clear();
            _rowTiles.Clear();

            if (groups.Count == 0)
            {
                _list.Children.Add(new TextBlock
                {
                    Text = "没有匹配的卡牌",
                    Foreground = Skin.Muted,
                    FontSize = 12,
                    Margin = new Thickness(2, 16, 0, 0)
                });
            }
            else if (Compact && _view == "card")
            {
                // The compact strip in card view: a grid of orig-art tiles, the name under each.
                BuildCardWall(groups, avail);
            }
            else if (Compact)
            {
                // The narrow strip cannot show a card face legibly, so it shows a list instead:
                // one row per card — art-crop thumbnail left, the name and numbers as real text.
                BuildListRows(groups);
            }
            else
            {
                BuildWall(groups, avail);
            }

            Diag.Log.Write("codex: tab " + _tab + " kind " + (_kind ?? "-") + " mode " + (_mode ?? "-")
                + " turn " + (_turn?.ToString() ?? "-")
                + " keyword " + (_keyword ?? "-") + " tribe " + (_tribe ?? "-") + " query "
                + (string.IsNullOrEmpty(_query) ? "-" : _query)
                + " avail " + Math.Round(avail) + (Compact ? (_view == "card" ? " cards" : " list") : " wall")
                + " rows " + _rows.Count + " units " + groups.Count
                + " tiles " + tiles);

            // After the layout this rebuild caused, not during it: the viewport size the pump reads
            // should be the one the list is about to have.
            SchedulePump();
        }

        /// <summary>
        /// The compact strip's list: one row per card — a square art-crop thumbnail, the name, the
        /// tier and cost as text. On the hero wall a unit's members follow their hero, indented, so
        /// the grouping the slabs give the wide window still reads here.
        /// </summary>
        private void BuildListRows(List<List<Card>> groups)
        {
            const double rowHeight = 44;
            _rowHeight = rowHeight;

            foreach (var group in groups)
            {
                // The hero wall collapses to its head cards; buddy and power answer on hover
                // and in the sheet, the same contract the card wall keeps.
                for (int i = 0; i < group.Count; i++)
                {
                    if (_tab == "hero" && i > 0) continue;
                    Card card = group[i];

                    var thumb = new ArtThumb(card, _art, 34) { VerticalAlignment = VerticalAlignment.Center };

                    var name = new TextBlock
                    {
                        Text = card.Name,
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Skin.Text,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };

                    string meta = card.IsTrinket
                        ? (string.Equals(card.TrinketTier, "greater", StringComparison.OrdinalIgnoreCase) ? "大饰品" : "小饰品")
                        : card.TypeName;
                    if (card.Tier is int tier) meta += " · " + tier;
                    else if (card.Cost is int cost && cost > 0) meta += " · " + cost + " 费";
                    if (card.IsDarkGift) meta = (card.GiftWindow ?? "黑暗之赐") + "\n" + (_store.GiftCondition(card) ?? "任意随从");
                    var metaText = new TextBlock
                    {
                        Text = meta,
                        FontSize = 10,
                        Foreground = Skin.Muted,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0)
                    };

                    var cells = new Grid();
                    cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                    cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    cells.Children.Add(thumb);
                    Grid.SetColumn(name, 1);
                    name.Margin = new Thickness(9, 0, 0, 0);
                    cells.Children.Add(name);
                    Grid.SetColumn(metaText, 2);
                    cells.Children.Add(metaText);

                    var row = new Border
                    {
                        Height = rowHeight,
                        Padding = new Thickness(4, 0, 8, 0),
                        Margin = new Thickness(0, 0, 0, 1),
                        CornerRadius = new CornerRadius(6),
                        Background = Brushes.Transparent,
                        Cursor = Cursors.Hand
                    };
                    row.Child = cells;
                    row.MouseEnter += (s, e) => OnElementHover(row, card);
                    row.MouseLeave += (s, e) => OnElementLeave(row);
                    AddTrackingMenu(row, card);
                    row.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowDetail(card); };

                    var holder = new StackPanel { Height = rowHeight + 1 };
                    holder.Children.Add(row);
                    _rows.Add(holder);
                    _rowTiles.Add(new List<ITile>(1) { thumb });
                    _list.Children.Add(holder);
                }
            }
        }

        /// <summary>
        /// The compact strip in card view: a grid of board portraits, replicated from the game's
        /// own assets — orig art in the frame's oval window, the portrait frame over it, the
        /// attack and health gems on its bottom corners with their numbers. No name, no other
        /// text: the tile reads as the minion standing on the board. Up to six columns by strip
        /// width, pump-driven like every wall.
        /// </summary>
        private void BuildCardWall(List<List<Card>> groups, double avail)
        {
            // The spell-face walls (法术/黑暗之赐/饰品/奖品…) run gap-free: the pictures butt
            // against each other into one strip, which is also what makes each picture bigger —
            // every pixel of avail goes to art. Minions keep their gutters so the oval pieces
            // read as separate figures.
            double gap = SpellWall ? 0 : Gap;
            // A hand-picked count in the settings window overrides both caps.
            int cap = SpellWall
                ? (CodexSettings.ColumnsSpell > 0 ? CodexSettings.ColumnsSpell : 4)
                : (CodexSettings.ColumnsMinion > 0 ? CodexSettings.ColumnsMinion : 6);
            int columns = Math.Clamp((int)Math.Floor((avail + gap) / ((_tab == "darkgift" ? 106 : 50) + gap)), 1, cap);
            double tile = (avail - gap * (columns - 1)) / columns;
            double cellHeight = Math.Round(tile * BoardTile.CropH / BoardTile.CropW);   // the cropped content's aspect
            if (_tab == "darkgift") cellHeight = Math.Round(tile * CardTile.Aspect);
            _rowHeight = cellHeight + gap;

            int placed = 0;
            StackPanel row = null;
            List<ITile> rowTiles = null;

            foreach (var group in groups)
            {
                // The hero wall carries each hero's buddy and powers inside its unit, but the
                // wall itself shows the hero alone — the rest appears on hover and in the sheet.
                foreach (Card card in _tab == "hero" ? group.Take(1) : group)
                {
                    if (placed % columns == 0)
                    {
                        row = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Height = _rowHeight
                        };
                        rowTiles = new List<ITile>(columns);
                        _rows.Add(row);
                        _rowTiles.Add(rowTiles);
                        _list.Children.Add(row);
                    }

                    // Minions read as the portrait standing on the board (oval + gems); everything
                    // else — spells, trinkets, anomalies — keeps the framed full-card tile: an
                    // oval spell would say nothing. The cell is sized by the board aspect, the
                    // 1.3125 card sits a pixel short and centres inside it.
                    UIElement view = card.IsMinion
                        ? (UIElement)new BoardTile(card, _art, tile)
                        : new CardTile(card, _art, tile);
                    // CardTile consumes MouseLeftButtonUp before it reaches the cell.
                    if (view is CardTile face)
                    {
                        face.Activate += OnTileActivate;
                        if (card.IsDarkGift) face.SetGiftOverlay(_store.GiftCondition(card));
                    }
                    ITile tile2 = (ITile)view;
                    var cell = new Border
                    {
                        Width = tile,
                        Height = cellHeight,
                        Child = view,
                        Cursor = Cursors.Hand,
                        Background = Brushes.Transparent
                    };
                    cell.MouseEnter += (s, e) => OnElementHover(cell, card);
                    cell.MouseLeave += (s, e) => OnElementLeave(cell);
                    AddTrackingMenu(cell, card);
                    cell.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowDetail(card); };

                    row.Children.Add(cell);
                    rowTiles.Add(tile2);
                    placed++;
                }
            }
        }

        /// <summary>
        /// The wide window's wall: units packed into fixed-height rows by width, a unit never cut
        /// in half to fill a row.
        /// </summary>
        private void BuildWall(List<List<Card>> groups, double avail)
        {
            // The hero wall collapses to its head cards: the wall shows the hero alone, the
            // buddy and powers answer on hover and in the sheet. No slabs, no three-packing.
            if (_tab == "hero")
                groups = groups.Select(g => g.Count > 1 ? new List<Card>(1) { g[0] } : g).ToList();

            // The chosen card width stays fixed while the window grows; extra space fits more cards.
            // Spell-face walls run gap-free, while minions retain their gutters.
            _wallGap = SpellWall ? 0 : Gap;
            double pad = 0;
            double tileWidth = Math.Min(CodexSettings.CardWidth, avail);
            double tileHeight = Math.Round(tileWidth * CardTile.Aspect);
            _rowHeight = tileHeight + _wallGap;

            // Units are packed into fixed-height rows by width: a unit is never cut in half to
            // fill a row (a hero separated from its buddy reads as two different cards), so a
            // row ends early rather than shrinking what is already on it. Everything after the
            // packing is the same arithmetic as before — a row is still one tile tall plus the
            // gap — because every row is padded to the same height whatever it holds.
            int index = 0;
            while (index < groups.Count)
            {
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Height = _rowHeight,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                var rowTiles = new List<ITile>();
                double used = 0;

                while (index < groups.Count)
                {
                    var group = groups[index];
                    double width = UnitWidth(group.Count, tileWidth, pad);

                    // `used` already carries the gap that follows the unit before it, so this is
                    // a plain "does it still fit". When it does not, the row ends early: a unit
                    // is never cut in half to fill the gap, because a hero without its buddy
                    // reads as a different card.
                    if (used > 0 && used + width > avail + 0.5) break;

                    if (width > avail + 0.5)
                    {
                        // A unit wider than the wall itself (布鲁坎: hero, buddy, four 祈咒).
                        // Its own tiles are cut down until it fits, rather than drawn past the
                        // edge of the panel where nobody could scroll to them.
                        double scaled = Math.Floor((avail - pad * 2 - _wallGap * (group.Count - 1)) / group.Count);
                        scaled = Math.Max(24, scaled);
                        width = UnitWidth(group.Count, scaled, pad);
                        AddUnit(row, rowTiles, group, scaled, pad, slab: false);
                    }
                    else
                    {
                        AddUnit(row, rowTiles, group, tileWidth, pad, slab: false);
                    }

                    used += width + _wallGap;
                    index++;
                    if (used >= avail - 0.5) break;
                }

                _rows.Add(row);
                _rowTiles.Add(rowTiles);
                _list.Children.Add(row);
            }
        }

        /// <summary>How much wall one unit takes: its tiles, the gaps between them, and its slab.</summary>
        private double UnitWidth(int count, double tileWidth, double pad) =>
            count * tileWidth + _wallGap * (count - 1) + pad * 2;

        /// <summary>
        /// Draws one unit — one card on most walls, hero + buddy + powers on the hero wall — and
        /// hands its tiles back so the viewport pump can load and release them without walking the
        /// visual tree looking for borders inside slabs.
        /// </summary>
        private static bool CanTrack(Card card) => card.IsMinion && !string.IsNullOrEmpty(card.ExternalId);

        private static void AddTrackingMenu(FrameworkElement element, Card card)
        {
            if (!CanTrack(card)) return;
            element.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (CodexSettings.TrackModifier == 0 || (int)Keyboard.Modifiers != CodexSettings.TrackModifier) return;
                e.Handled = true;
                CodexSettings.ToggleTracking(card.ExternalId);
            };
            var menu = new ContextMenu();
            var toggle = new MenuItem();
            menu.Items.Add(toggle);
            menu.Opened += (_, _) => toggle.Header = CodexSettings.TrackedMinions.Contains(card.ExternalId)
                ? "取消追踪" : "追踪随从";
            toggle.Click += (_, _) => CodexSettings.ToggleTracking(card.ExternalId);
            element.ContextMenu = menu;
        }

        private void AddUnit(StackPanel row, List<ITile> tiles, List<Card> group,
            double tileWidth, double pad, bool slab)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < group.Count; i++)
            {
                var tile = new CardTile(group[i], _art, tileWidth)
                {
                    Margin = new Thickness(0, 0, i == group.Count - 1 ? 0 : _wallGap, 0),
                    VerticalAlignment = VerticalAlignment.Top
                };
                tile.Hover += OnTileHover;
                tile.Leave += OnTileLeave;
                tile.Activate += OnTileActivate;
                AddTrackingMenu(tile, group[i]);
                // A Dark Gift's two deciding facts — when it is offered, and the minion it is for —
                // are not printed on its face, so they ride on the picture's bottom edge.
                if (group[i].IsDarkGift)
                    tile.SetGiftOverlay(_store.GiftCondition(group[i]));
                strip.Children.Add(tile);
                tiles.Add(tile);
            }

            if (!slab)
            {
                row.Children.Add(strip);
                return;
            }

            row.Children.Add(new Border
            {
                Child = strip,
                Padding = new Thickness(pad),
                Margin = new Thickness(0, 0, Gap, 0),
                Background = Skin.Alpha(Skin.Gold, 0x07),
                BorderBrush = Skin.Alpha(Skin.Gold, 0x1E),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                VerticalAlignment = VerticalAlignment.Top
            });
        }

        /// <summary>
        /// What sits next to what on the wall. Everywhere but the hero wall a unit is one card, and
        /// the packing loop degenerates into the plain grid it was. On the hero wall a unit is the
        /// ensemble a player actually meets at the table — the hero, the buddy it brings, the power
        /// it clicks — because those three are one answer to "who is this".
        /// </summary>
        private List<List<Card>> Units()
        {
            if (_tab != "hero")
            {
                var cards = Filtered();
                var singles = new List<List<Card>>(cards.Count);
                foreach (var card in cards) singles.Add(new List<Card>(1) { card });
                return singles;
            }

            return HeroUnits();
        }

        /// <summary>
        /// The hero wall, grouped. The narrowing is applied to the unit rather than to each card:
        /// the query matches the hero, its buddy or any of its powers, so searching 大地祈咒 still
        /// finds 布鲁坎 — a filter that could only match the hero's own name would hide the only
        /// route to half the powers in the file.
        /// </summary>
        private List<List<Card>> HeroUnits()
        {
            var units = new List<List<Card>>();

            foreach (var hero in _store.All.Where(c => c.IsHero).OrderBy(c => c.Name, StringComparer.CurrentCulture))
            {
                var buddy = _store.CompanionOf(hero);
                if (_kind == "buddy" && buddy == null) continue;
                if (_kind == "alone" && buddy != null) continue;
                if (!MatchMode(hero)) continue;
                if (!MatchKeyword(hero)) continue;   // a 技能 keyword the hero's powers do not carry

                var unit = new List<Card>(4) { hero };
                if (buddy != null) unit.Add(buddy);
                foreach (var power in _store.PowersOf(hero)) unit.Add(power);

                if (!string.IsNullOrWhiteSpace(_query)
                    && !unit.Any(member => CardStore.Matches(member, _query))) continue;

                units.Add(unit);
            }

            // Four powers hang off an anomaly in the snapshot instead of a hero, so no unit owns
            // them. They are still cards in this drawer and are shown on their own.
            foreach (var power in _store.OrphanPowers().OrderBy(c => c.Name, StringComparer.CurrentCulture))
            {
                if (_kind != null) continue;                  // 有伙伴/没伙伴 says nothing about these
                if (!MatchMode(power)) continue;
                if (_keyword != null && !power.HasKeyword(_keyword)) continue;   // its own keywords, no powers of its own
                if (!CardStore.Matches(power, _query)) continue;
                units.Add(new List<Card>(1) { power });
            }

            return units;
        }

        /// <summary>Scrolls the wall to a pixel offset and decodes what lands in view (shot mode, and
        /// the tray's "jump to" later).</summary>
        public void ScrollTo(double offset)
        {
            _scroll.ScrollToVerticalOffset(offset);
            _scroll.UpdateLayout();
            Pump();
        }

        /// <summary>Opens the sheet for the first card whose name contains the text, on the wall if
        /// it is there and in the whole file otherwise — what the screenshot mode's --detail needs,
        /// and what a future "open from a search result" would call.</summary>
        public bool ShowDetailFor(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var card = Filtered().FirstOrDefault(c => NameHas(c, text))
                ?? _store.All.FirstOrDefault(c => NameHas(c, text));
            if (card == null) return false;
            ShowDetail(card);
            return true;
        }

        private static bool NameHas(Card card, string text) =>
            card.Name != null && card.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Self-check: raise the hover preview on the first tile the pump has visible,
        /// without a pointer. Used by --ghost-shot to capture the preview's own window.</summary>
        public bool PreviewFirstVisible()
        {
            foreach (var row in _rowTiles)
                foreach (var tile in row)
                {
                    _hoverHost = tile as FrameworkElement;
                    _hoverCard = tile.Card;
                    ShowGhost();
                    return true;
                }
            return false;
        }

        /// <summary>Shows the golden preview beside a named tile without a pointer — the screenshot
        /// mode's --hover, so the one layer that normally needs a mouse can be reviewed.</summary>
        public bool PreviewGolden(string text)
        {
            foreach (var row in _rowTiles)
            {
                foreach (var tile in row)
                {
                    if (!NameHas(tile.Card, text)) continue;
                    _hoverHost = tile as FrameworkElement;
                    _hoverCard = tile.Card;
                    ShowGhost();
                    return true;
                }
            }
            return false;
        }

        private void SchedulePump()
        {
            _pump.Stop();
            _pump.Start();
        }

        /// <summary>
        /// Decodes the rows in view, plus one either side, and releases everything else. That margin
        /// is what makes a flick of the wheel land on pictures instead of paper, without paying for
        /// the four hundred rows below it.
        /// </summary>
        private void Pump()
        {
            if (_rowHeight <= 0 || _rows.Count == 0) return;

            double viewport = _scroll.ViewportHeight > 0 ? _scroll.ViewportHeight : _scroll.ActualHeight;
            if (viewport <= 0) return;

            double offset = _scroll.VerticalOffset;
            int first = Math.Max(0, (int)(offset / _rowHeight) - 1);
            // Ceiling, not truncation: the row straddling the bottom edge is only half visible and
            // its top half is on screen — the first version left those three cards as paper.
            // One row of slack below: the row straddling the bottom edge counts as visible, and
            // without it a scrolled screen shows its last row as paper.
            int last = Math.Min(_rows.Count - 1, (int)Math.Ceiling((offset + viewport) / _rowHeight) + 1);

            _visibleFirst = first;
            _visibleLast = last;

            int key = first * 100000 + last;
            if (key != _pumpKey) { _pumpKey = key; Diag.Log.Write("pump: vh " + Math.Round(viewport) + " rows " + first + ".." + last); }

            for (int i = first; i <= last; i++)
                foreach (var tile in _rowTiles[i]) tile.Load();

            // Two rows of slack before releasing: scrolling back re-hits the loader's cache rather
            // than the disk, and a one-row overshoot does not tear down what is still half on screen.
            for (int i = 0; i < first - 2; i++) Release(i);
            for (int i = last + 2; i < _rows.Count; i++) Release(i);
        }

        private void Release(int row)
        {
            foreach (var tile in _rowTiles[row]) tile.Unload();
        }

        /// <summary>
        /// The right-hand note: how many cards the narrowing left, and — on the trinket set — how
        /// they split, which is the question the size chips answer. Decode counters belong in the
        /// log: a number about the renderer on screen reads as a number about the cards.
        ///
        /// <para>On the hero wall the count is of heroes, with the two things each unit brings
        /// listed after it: the wall is now 124 units wide, and "379 张" would be a number about
        /// tiles, not about heroes.</para>
        /// </summary>
        private string CountText(List<List<Card>> groups, int tiles)
        {
            if (!_art.HasRoot) return "找不到卡图目录（用 --art <目录> 指定）";

            if (_tab == "hero")
            {
                int heroes = 0, buddies = 0, powers = 0;
                foreach (var group in groups)
                {
                    bool unit = group[0].IsHero;
                    if (unit) heroes++;
                    foreach (var card in group)
                    {
                        if (card.HasCategory("buddy")) buddies++;
                        else if (card.IsHeroPower && unit) powers++;
                    }
                }
                string note = heroes + " 位英雄  ·  伙伴 " + buddies + "  ·  技能 " + powers;
                // Four powers belong to no hero in the snapshot; they are on the wall as their own
                // tile, so the note says so rather than leaving four unexplained cards.
                int lone = groups.Count - heroes;
                if (lone > 0) note += "  ·  单独技能 " + lone;
                return note;
            }

            string text = tiles + " 张";
            if (_tab == "trinket" && _kind == null)
            {
                int lesser = 0;
                foreach (var group in groups)
                    if (string.Equals(group[0].TrinketTier, "lesser", StringComparison.OrdinalIgnoreCase)) lesser++;
                text += "  ·  小 " + lesser + " / 大 " + (groups.Count - lesser);
            }
            return text;
        }
    }
}
