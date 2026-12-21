using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MarketDock
{
    /// <summary>The watchlist / search panel that opens from the taskbar band.</summary>
    public sealed class MarketPopupWindow : Window
    {
        public const double WinW = 888;
        public const double WinH = 688;
        public const double Shadow = 24;
        private const double PanelW = WinW - Shadow * 2;
        private const double PanelH = WinH - Shadow * 2;

        private readonly StateStore _state;
        private readonly QuoteService _service;
        private readonly Dictionary<string, FavoriteRow> _rows = new Dictionary<string, FavoriteRow>();

        private Border _panel;
        private Border _statusPill;
        private System.Windows.Shapes.Ellipse _statusDot;
        private TextBlock _statusText;
        private Border _closeButton;
        private Border _refreshButton;
        private ActionBorder _pinPanelButton;
        private bool _panelPinned;
        private bool _pinPanelHover;
        private Border _searchBorder;
        private TextBox _searchBox;
        private TextBlock _placeholder;
        private ActionBorder _addButton;
        private TextBlock _addButtonText;
        private bool _addHover;
        private TextBlock _sectionTitle;
        private TextBlock _sectionCount;
        private TextBlock _sectionHint;
        private Border _sectionCountPill;
        private StackPanel _watchPanel;
        private StackPanel _searchPanel;
        private Border _watchCard;
        private Border _searchCard;
        private ScrollViewer _scroll;
        private TextBlock _updatedText;
        private TextBlock _sourceText;
        private Border _toast;
        private TextBlock _toastText;
        private DispatcherTimer _toastTimer;
        private DispatcherTimer _clockTimer;
        private DispatcherTimer _searchDebounce;
        private CancellationTokenSource _searchCts;
        private int _searchVersion;
        private bool _searching;
        private bool _remoteFailed;
        private List<SearchCandidate> _localResults = new List<SearchCandidate>();
        private List<SearchCandidate> _currentResults = new List<SearchCandidate>();
        private string _pendingFlashId;
        private DateTime _lastHiddenUtc = DateTime.MinValue;
        private DateTime _openingUntilUtc = DateTime.MinValue;
        private bool _allowClose;
        private int _statusKind = -1;
        private string _listDragCandidateId;
        private string _listDragId;
        private int _listDragOriginalRowIndex = -1;
        private int _listDragOriginalPinnedIndex = -1;
        private bool _listDragActive;
        private Point _listDragOrigin;

        public event Action RefreshRequested;

        public MarketPopupWindow(StateStore state, QuoteService service)
        {
            _state = state;
            _service = service;
            _panelPinned = _state.State.PinPanel;
            Title = "行情条 · 自选行情";
            Width = WinW; Height = WinH;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = RuntimeConfig.ShowInTaskbar;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            BuildUi();
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseLeftButtonDown += OnListPreviewMouseLeftButtonDown;
            PreviewMouseMove += OnListPreviewMouseMove;
            PreviewMouseLeftButtonUp += OnListPreviewMouseLeftButtonUp;
            LostMouseCapture += OnListLostMouseCapture;
            Deactivated += (s, e) => { if (!_panelPinned && DateTime.UtcNow > _openingUntilUtc) HidePanel(); };
            Closing += (s, e) =>
            {
                if (!_allowClose) { e.Cancel = true; HidePanel(); }
            };
            HandleQueryChanged();
        }

        // ============================================================== layout
        private void BuildUi()
        {
            var host = new Grid();
            _panel = new Border
            {
                Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(14),
                Background = Palette.Paper, BorderBrush = Palette.B("#CCBFA9"), BorderThickness = new Thickness(1),
                Padding = new Thickness(28, 22, 28, 17), Effect = Ui.WarmShadow(34, 0.46, 10)
            };
            var main = new Grid();
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _panel.Child = main;
            host.Children.Add(_panel);

            // ---------------------------------------------------------- header
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brandMark = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(5),
                Background = Palette.Inverse,
                Child = new TextBlock
                {
                    Text = "M", FontFamily = Fonts.Serif, FontSize = 22, FontWeight = FontWeights.Bold,
                    Foreground = Palette.OnInverse, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                VerticalAlignment = VerticalAlignment.Center
            };
            var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) };
            var wordmark = new TextBlock
            {
                Text = "MarketDock", FontFamily = Fonts.Serif, FontSize = 20.5, FontWeight = FontWeights.Bold,
                Foreground = Palette.Ink, VerticalAlignment = VerticalAlignment.Center
            };
            TextOptions.SetTextFormattingMode(wordmark, TextFormattingMode.Display);
            titleBlock.Children.Add(wordmark);
            var subTitle = Ui.Txt("自选行情   ·   个人市场简报", 10.0, Palette.Muted, false);
            subTitle.Margin = new Thickness(1, 1.5, 0, 0);
            titleBlock.Children.Add(subTitle);
            var leftHead = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftHead.Children.Add(brandMark);
            leftHead.Children.Add(titleBlock);
            Grid.SetColumn(leftHead, 0);
            header.Children.Add(leftHead);

            _statusDot = new System.Windows.Shapes.Ellipse
            {
                Width = 6.5, Height = 6.5, Fill = Palette.Down, Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusText = Ui.Txt("正在连接…", 11.0, Palette.InkSoft, true);
            _statusText.TextTrimming = TextTrimming.None;
            var statusStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            statusStack.Children.Add(_statusDot);
            statusStack.Children.Add(_statusText);
            _statusPill = new Border
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 6, 10, 6), Child = statusStack,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0)
            };
            _refreshButton = MakeIconButton(IconData.Refresh, "立即刷新全部行情 (F5)", () =>
            {
                ShowToast("正在刷新实时行情…");
                var handler = RefreshRequested;
                if (handler != null) handler();
            });
            _closeButton = MakeIconButton(IconData.Close, "关闭 (Esc)", HidePanel);
            _closeButton.Margin = new Thickness(2, 0, 0, 0);
            _pinPanelButton = new ActionBorder
            {
                Width = 98, Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
            };
            Ui.Clickable(_pinPanelButton, TogglePanelPin);
            Ui.Hover(_pinPanelButton, h => { _pinPanelHover = h; UpdatePanelPinStyle(); });
            UpdatePanelPinStyle();
            var rightHead = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rightHead.Children.Add(_statusPill);
            rightHead.Children.Add(_pinPanelButton);
            rightHead.Children.Add(_refreshButton);
            rightHead.Children.Add(_closeButton);
            Grid.SetColumn(rightHead, 2);
            header.Children.Add(rightHead);
            Grid.SetRow(header, 0);
            main.Children.Add(header);

            // ---------------------------------------------------------- search
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = Palette.Ink, CaretBrush = Palette.Ink, SelectionBrush = Palette.B("#D9C9A9"),
                FontFamily = Fonts.Ui, FontSize = 13.3, VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 0, 0, 1), AcceptsReturn = false, AcceptsTab = false,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center,
                FocusVisualStyle = null, IsUndoEnabled = true
            };
            TextOptions.SetTextFormattingMode(_searchBox, TextFormattingMode.Display);
            SpellCheck.SetIsEnabled(_searchBox, false);
            AutomationProperties.SetName(_searchBox, "搜索并添加股票、指数、黄金或 OKX 合约");
            _searchBox.TextChanged += (s, e) => HandleQueryChanged();
            _searchBox.GotKeyboardFocus += (s, e) => _searchBorder.BorderBrush = Palette.AccentDeep;
            _searchBox.LostKeyboardFocus += (s, e) => _searchBorder.BorderBrush = Palette.B("#CCBFA9");
            _placeholder = Ui.Txt("输入名称或代码，如 美光、NVDA、BTC-USDT-SWAP", 12.5, Palette.Muted, false);
            _placeholder.Opacity = 0.82;
            _placeholder.IsHitTestVisible = false;
            _placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
            _placeholder.Margin = new Thickness(0, 0, 8, 0);
            _addButtonText = Ui.Txt("添加", 11.8, Palette.OnInverse, true);
            _addButtonText.HorizontalAlignment = HorizontalAlignment.Center;
            _addButtonText.VerticalAlignment = VerticalAlignment.Center;
            _addButtonText.TextAlignment = TextAlignment.Center;
            _addButtonText.TextTrimming = TextTrimming.None;
            _addButton = new ActionBorder
            {
                Width = 64, Height = 32, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                Child = _addButtonText, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0), Padding = new Thickness(0),
                Cursor = Cursors.Hand, ToolTip = "添加搜索到的行情 (Enter)"
            };
            AutomationProperties.SetName(_addButton, "添加当前搜索到的行情");
            _addButton.MouseEnter += (s, e) => { _addHover = true; StyleAddButton(); };
            _addButton.MouseLeave += (s, e) => { _addHover = false; StyleAddButton(); };
            _addButton.Activated += delegate { AddBest(); };
            var searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var searchIcon = Ui.Icon(IconData.Search, 16, Palette.Muted);
            Grid.SetColumn(searchIcon, 0);
            searchGrid.Children.Add(searchIcon);
            Grid.SetColumn(_searchBox, 1);
            searchGrid.Children.Add(_searchBox);
            Grid.SetColumn(_placeholder, 1);
            searchGrid.Children.Add(_placeholder);
            Grid.SetColumn(_addButton, 2);
            searchGrid.Children.Add(_addButton);
            _searchBorder = new Border
            {
                Height = 46, CornerRadius = new CornerRadius(8), Background = Palette.PaperBright,
                BorderBrush = Palette.B("#CCBFA9"), BorderThickness = new Thickness(1), Child = searchGrid,
                Margin = new Thickness(0, 14, 0, 0)
            };
            Grid.SetRow(_searchBorder, 1);
            main.Children.Add(_searchBorder);

            // ---------------------------------------------- section heading
            _sectionTitle = Ui.Txt("我的自选", 15.0, Palette.Ink, true);
            _sectionCount = Ui.Txt("0", 10.5, Palette.AccentDeep, true, true);
            _sectionCountPill = new Border
            {
                CornerRadius = new CornerRadius(4), Background = Palette.B("#E9DFCC"), Padding = new Thickness(7, 1, 7, 1),
                Child = _sectionCount, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                MinWidth = 23
            };
            var sectionLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sectionLeft.Children.Add(_sectionTitle);
            sectionLeft.Children.Add(_sectionCountPill);
            _sectionHint = Ui.Txt("上下拖动任意行情可调整顺序", 10.3, Palette.Muted, false);
            _sectionHint.HorizontalAlignment = HorizontalAlignment.Right;
            _sectionHint.VerticalAlignment = VerticalAlignment.Center;
            _sectionHint.TextAlignment = TextAlignment.Right;
            var sectionGrid = new Grid();
            sectionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sectionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(sectionLeft, 0);
            sectionGrid.Children.Add(sectionLeft);
            Grid.SetColumn(_sectionHint, 1);
            sectionGrid.Children.Add(_sectionHint);
            sectionGrid.Margin = new Thickness(0, 14, 0, 10);
            Grid.SetRow(sectionGrid, 2);
            main.Children.Add(sectionGrid);

            // ------------------------------------------------------------- list
            _watchPanel = new StackPanel();
            _searchPanel = new StackPanel();
            _watchCard = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Palette.Panel, BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1), Child = _watchPanel, SnapsToDevicePixels = true,
                VerticalAlignment = VerticalAlignment.Top
            };
            _searchCard = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Palette.Panel, BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1), Child = _searchPanel, SnapsToDevicePixels = true,
                Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Top
            };
            var body = new Grid();
            body.Children.Add(_watchCard);
            body.Children.Add(_searchCard);
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false, Padding = new Thickness(0),
                Content = body, Background = Brushes.Transparent
            };
            Grid.SetRow(_scroll, 3);
            main.Children.Add(_scroll);

            // ----------------------------------------------------------- footer
            _sourceText = Ui.Txt("数据源 OKX · Yahoo Finance · TradingView(OANDA) / Gold API    ·    仅供参考", 9.4, Palette.Dim, false);
            _updatedText = Ui.Txt("等待更新…", 9.8, Palette.Muted, false, true);
            _updatedText.HorizontalAlignment = HorizontalAlignment.Right;
            var footer = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_sourceText, 0);
            footer.Children.Add(_sourceText);
            Grid.SetColumn(_updatedText, 1);
            footer.Children.Add(_updatedText);
            Grid.SetRow(footer, 4);
            main.Children.Add(footer);

            // ------------------------------------------------------------ toast
            _toastText = Ui.Txt("", 11.8, Palette.OnInverse, true);
            _toastText.TextTrimming = TextTrimming.None;
            _toast = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Palette.Inverse,
                BorderBrush = Palette.B("#4A5A50"), BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 9, 15, 9), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 52),
                Child = _toastText, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
                Effect = Ui.WarmShadow(16, 0.4, 4)
            };
            host.Children.Add(_toast);
            Content = host;

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2800) };
            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toast.Visibility = Visibility.Collapsed; };
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (s, e) => { if (IsVisible) { UpdateStatus(); } };
            _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _searchDebounce.Tick += (s, e) => { _searchDebounce.Stop(); StartRemoteSearch(); };
            StyleAddButton();
        }

        private Border MakeIconButton(string iconData, string tip, Action click)
        {
            var button = new ActionBorder
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(5),
                Background = Brushes.Transparent, Child = Ui.Icon(iconData, 14.5, Palette.Muted),
                Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = tip
            };
            AutomationProperties.SetName(button, tip);
            button.MouseEnter += (s, e) => { button.Background = Palette.B("#E8DFCF"); };
            button.MouseLeave += (s, e) => { button.Background = Brushes.Transparent; };
            Ui.Clickable(button, click);
            return button;
        }

        private void UpdatePanelPinStyle()
        {
            if (_pinPanelButton == null) return;
            Brush fg, bg, border;
            string label;
            if (_panelPinned)
            {
                fg = Palette.OnInverse;
                bg = _pinPanelHover ? Palette.InverseHover : Palette.Inverse;
                border = bg;
                label = "已保持展开";
                _pinPanelButton.ToolTip = "面板已保持展开 · 点击其他窗口时仍留在屏幕上；点击此处恢复自动收起";
                AutomationProperties.SetName(_pinPanelButton, "已保持展开，点击恢复自动收起");
            }
            else
            {
                fg = Palette.InkSoft;
                bg = _pinPanelHover ? Palette.B("#E3D8C5") : Palette.B("#EFE7D9");
                border = Palette.B("#C4B69F");
                label = "保持展开";
                _pinPanelButton.ToolTip = "保持展开 · 点击其他窗口时这个窗口也不收起；固定行情请在对应行点「固定到任务栏」";
                AutomationProperties.SetName(_pinPanelButton, "保持展开，点击让窗口不自动收起");
            }
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(Ui.Icon(IconData.Pin, 11.5, fg));
            var text = Ui.Txt(label, 11.0, fg, true);
            text.TextTrimming = TextTrimming.None;
            text.Margin = new Thickness(3.5, 0, 0, 0);
            content.Children.Add(text);
            _pinPanelButton.Child = content;
            _pinPanelButton.Background = bg;
            _pinPanelButton.BorderBrush = border;
        }

        private void TogglePanelPin()
        {
            bool next = !_state.State.PinPanel;
            _state.SetPinPanel(next);
            _panelPinned = next;
            _pinPanelHover = false;
            UpdatePanelPinStyle();
            AppLog.Write("PanelPin=" + next);
            ShowToast(next ? "面板会保持展开 · 点击其他窗口时不收起，点 × 关闭" : "已改为自动收起 · 点击其他窗口时收起面板");
        }

        // ====================================================== visibility / anchor
        public void ShowPanel(TickerBarWindow bar, string focusId = null)
        {
            if (IsVisible)
            {
                Activate();
                if (!string.IsNullOrEmpty(focusId)) FocusFavoriteRow(focusId);
                return;
            }
            PositionAbove(bar);
            _pendingFlashId = focusId;
            if (_searchBox.Text.Length > 0) _searchBox.Text = "";
            else HandleQueryChanged();
            RefreshFavorites();
            UpdateStatus();
            _openingUntilUtc = DateTime.UtcNow.AddMilliseconds(320);
            Show();
            Topmost = true;
            Activate();
            _clockTimer.Start();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!IsVisible) return;
                _searchBox.Focus();
                Keyboard.Focus(_searchBox);
                if (!string.IsNullOrEmpty(_pendingFlashId))
                {
                    FavoriteRow row;
                    if (_rows.TryGetValue(_pendingFlashId, out row)) row.FlashHighlight();
                    _pendingFlashId = null;
                }
            }));
            var handler = RefreshRequested;
            if (handler != null) handler();
        }

        private void FocusFavoriteRow(string id)
        {
            if (_searchBox.Text.Length > 0) _searchBox.Text = "";
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!IsVisible) return;
                FavoriteRow row;
                if (_rows.TryGetValue(id, out row)) row.FlashHighlight();
            }));
        }

        private void PositionAbove(TickerBarWindow bar)
        {
            Rect work = SystemParameters.WorkArea;
            double bandRight = bar != null && bar.IsVisible ? bar.Left + bar.Width : work.Right - 80;
            double bandTop = bar != null && bar.IsVisible ? bar.Top : work.Bottom;
            double left = bandRight - (WinW - Shadow);
            double rightLimit = work.Right - WinW + Shadow - 10;
            double leftLimit = work.Left - Shadow + 10;
            left = Math.Max(leftLimit, Math.Min(left, rightLimit));
            double top = bandTop - 8 - (WinH - Shadow);
            top = Math.Max(work.Top - Shadow + 10, top);
            Left = left;
            Top = top;
        }

        public bool IsRecentlyHidden(int milliseconds)
        {
            return !IsVisible && (DateTime.UtcNow - _lastHiddenUtc).TotalMilliseconds < milliseconds;
        }

        public void HidePanel()
        {
            if (!IsVisible) return;
            _clockTimer.Stop();
            _toastTimer.Stop();
            _lastHiddenUtc = DateTime.UtcNow;
            Hide();
        }

        public void ForceClose()
        {
            _allowClose = true;
            CancelSearch();
            _clockTimer.Stop();
            _toastTimer.Stop();
            _searchDebounce.Stop();
            Close();
        }

        // ============================================================ search UI
        private void UpdatePlaceholder()
        {
            bool empty = string.IsNullOrEmpty(_searchBox.Text);
            _placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        }

        private void StyleAddButton()
        {
            bool active = !string.IsNullOrWhiteSpace(_searchBox.Text);
            if (_addButton == null) return;
            _addButton.Visibility = active ? Visibility.Visible : Visibility.Hidden;
            if (active)
            {
                _addButton.Background = _addHover ? Palette.InverseHover : Palette.Inverse;
                _addButton.BorderBrush = _addHover ? Palette.InverseHover : Palette.Inverse;
                _addButtonText.Foreground = Palette.OnInverse;
                _addButtonText.Text = "添加";
                _addButton.Cursor = Cursors.Hand;
                _addButton.Opacity = 1;
            }
            else
            {
                _addButton.Background = Palette.B("#E8DFD1");
                _addButton.BorderBrush = Palette.B("#E8DFD1");
                _addButtonText.Foreground = Palette.B("#9B9384");
                _addButtonText.Text = "添加";
                _addButton.Cursor = Cursors.Hand;
                _addButton.Opacity = 1;
            }
        }

        private void AddBest()
        {
            if (_currentResults.Count == 0)
            {
                ShowToast(_searching ? "正在全网搜索，请稍候…" : "请先输入并选择要添加的股票或合约");
                _searchBox.Focus();
                return;
            }
            AddCandidate(_currentResults[0]);
        }

        private static bool HasAsciiQuery(string s)
        {
            foreach (char c in s ?? "")
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return true;
            return false;
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsWhiteSpace(ch)) continue;
                if (ch == '^' || ch == '/' || ch == '\\' || ch == '_' || ch == '·' || ch == '•' || ch == '（' || ch == '）' || ch == '(' || ch == ')') continue;
                sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        private static double ScoreOne(string field, string q, double bonus)
        {
            string n = Norm(field);
            if (n.Length == 0 || q.Length == 0) return 0;
            if (n == q) return 1400 + bonus;
            if (n.StartsWith(q, StringComparison.Ordinal))
                return 1060 + bonus - Math.Min(120, (n.Length - q.Length) * 6);
            int idx = n.IndexOf(q, StringComparison.Ordinal);
            if (idx >= 0) return 800 + bonus - Math.Min(120, idx * 10);
            return 0;
        }

        private static double ScoreEntry(CatalogEntry e, string q)
        {
            double best = 0;
            best = Math.Max(best, ScoreOne(e.Item.Symbol, q, 50));
            best = Math.Max(best, ScoreOne(e.Item.Name, q, 35));
            best = Math.Max(best, ScoreOne(e.Item.BandCode, q, 20));
            foreach (string alias in e.Aliases) best = Math.Max(best, ScoreOne(alias, q, 0));
            return best;
        }

        private static double ScoreGeneric(FavoriteItem f, string q)
        {
            double best = Math.Max(ScoreOne(f.Symbol, q, 50), ScoreOne(f.Name, q, 35));
            best = Math.Max(best, ScoreOne(f.BandCode, q, 20));
            return best;
        }

        private static double ScoreOkx(OkxInstrument inst, string q)
        {
            double quoteBonus = inst.IsUsdt ? 45 : (inst.IsUsdc ? 20 : 0);
            string instId = Norm(inst.InstId), baseN = Norm(inst.Base), nameN = Norm(inst.ChineseName), aliasN = Norm(inst.AliasText);
            if (instId == q) return 1830;
            if (baseN == q) return 1370 + quoteBonus;
            if (instId.StartsWith(q, StringComparison.Ordinal))
                return 1190 + quoteBonus - Math.Min(110, (instId.Length - q.Length) * 4);
            if (nameN == q) return 1385 + quoteBonus;
            if (aliasN == q) return 1350 + quoteBonus;
            if (aliasN.StartsWith(q, StringComparison.Ordinal))
                return 1060 + quoteBonus - Math.Min(100, (aliasN.Length - q.Length) * 4);
            if (baseN.StartsWith(q, StringComparison.Ordinal))
                return 905 + quoteBonus - Math.Min(100, (baseN.Length - q.Length) * 10);
            if (nameN.StartsWith(q, StringComparison.Ordinal) || nameN.IndexOf(q, StringComparison.Ordinal) >= 0)
                return 920 + quoteBonus;
            if (aliasN.IndexOf(q, StringComparison.Ordinal) >= 0 || instId.IndexOf(q, StringComparison.Ordinal) >= 0)
                return 710 + quoteBonus;
            return 0;
        }

        private List<SearchCandidate> BuildLocalCandidates(string query)
        {
            string q = Norm(query);
            if (q.Length == 0) return new List<SearchCandidate>();
            var favorites = _state.SnapshotFavorites();
            var favIds = new HashSet<string>(favorites.Select(f => f.Id), StringComparer.Ordinal);
            var list = new List<SearchCandidate>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in Catalog.Builtins)
            {
                double score = ScoreEntry(entry, q);
                if (score <= 0) continue;
                seen.Add(entry.Item.Id);
                list.Add(new SearchCandidate
                {
                    Favorite = entry.Item.Clone(), Score = score, AlreadyAdded = favIds.Contains(entry.Item.Id),
                    Description = entry.Item.Symbol + " · " + entry.Item.Market
                });
            }
            foreach (var f in favorites)
            {
                if (seen.Contains(f.Id)) continue;
                double score = ScoreGeneric(f, q);
                if (score <= 0) continue;
                seen.Add(f.Id);
                list.Add(new SearchCandidate
                {
                    Favorite = f.Clone(), Score = score, AlreadyAdded = true,
                    Description = f.Symbol + " · " + f.Market
                });
            }
            foreach (var inst in _service.SnapshotOkx())
            {
                string id = "okx:" + inst.InstId;
                if (seen.Contains(id)) continue;
                double score = ScoreOkx(inst, q);
                if (score <= 0) continue;
                seen.Add(id);
                list.Add(new SearchCandidate
                {
                    Favorite = Catalog.MakeOkxFavorite(inst), Score = score, AlreadyAdded = favIds.Contains(id),
                    Description = inst.InstId + " · OKX 永续 · " + inst.Quote
                });
            }
            return list.OrderByDescending(c => c.Score).ThenBy(c => c.AlreadyAdded ? 1 : 0).Take(6).ToList();
        }

        private void HandleQueryChanged()
        {
            UpdatePlaceholder();
            StyleAddButton();
            _searchDebounce.Stop();
            CancelSearch();
            _searchVersion++;
            string query = (_searchBox.Text ?? "").Trim();
            if (query.Length == 0)
            {
                _searching = false;
                _remoteFailed = false;
                _localResults = new List<SearchCandidate>();
                _currentResults = new List<SearchCandidate>();
                _watchCard.Visibility = Visibility.Visible;
                _searchCard.Visibility = Visibility.Collapsed;
                _searchPanel.Children.Clear();
                UpdateSectionHeader();
                _scroll.ScrollToTop();
                return;
            }
            _watchCard.Visibility = Visibility.Collapsed;
            _searchCard.Visibility = Visibility.Visible;
            _localResults = BuildLocalCandidates(query);
            _currentResults = _localResults.Select(CloneCandidate).OrderByDescending(c => c.Score).ToList();
            _searching = HasAsciiQuery(query);
            _remoteFailed = false;
            RenderSearchResults();
            UpdateSectionHeader();
            _scroll.ScrollToTop();
            if (_searching) _searchDebounce.Start();
        }

        private static SearchCandidate CloneCandidate(SearchCandidate c)
        {
            return new SearchCandidate { Favorite = c.Favorite, Description = c.Description, Score = c.Score, AlreadyAdded = c.AlreadyAdded };
        }

        private void CancelSearch()
        {
            if (_searchCts != null)
            {
                try { _searchCts.Cancel(); } catch { }
                _searchCts.Dispose();
                _searchCts = null;
            }
        }

        private async void StartRemoteSearch()
        {
            if (!_searching || string.IsNullOrWhiteSpace(_searchBox.Text)) return;
            string query = _searchBox.Text.Trim();
            int version = _searchVersion;
            CancelSearch();
            _searchCts = new CancellationTokenSource();
            var token = _searchCts.Token;
            try
            {
                var remote = await _service.SearchYahooAsync(query, token);
                if (version != _searchVersion || token.IsCancellationRequested || _searchBox.Text.Trim() != query) return;
                var byId = new HashSet<string>(_localResults.Select(c => c.Favorite.Id), StringComparer.Ordinal);
                var merged = _localResults.Select(CloneCandidate).ToList();
                string exactSymbol = query.Trim();
                foreach (var r in remote)
                {
                    // A plain ticker such as ASML should put the US stock first. The matching OKX
                    // perpetual contract remains available directly below it.
                    if ((r.Favorite.Kind == "stock" || r.Favorite.Kind == "etf") &&
                        string.Equals(r.Favorite.Symbol, exactSymbol, StringComparison.OrdinalIgnoreCase))
                        r.Score = Math.Max(r.Score, 1520);
                    if (byId.Add(r.Favorite.Id)) merged.Add(r);
                }
                _currentResults = merged.OrderByDescending(c => c.Score).Take(9).ToList();
                _searching = false;
                _remoteFailed = false;
                RenderSearchResults();
                UpdateSectionHeader();
            }
            catch (OperationCanceledException) { }
            catch
            {
                if (version == _searchVersion)
                {
                    _searching = false;
                    _remoteFailed = true;
                    RenderSearchResults();
                    UpdateSectionHeader();
                }
            }
        }

        /// <summary>Called by the app when the OKX contract catalog finishes loading.</summary>
        public void OnInstrumentsUpdated()
        {
            if (IsVisible && !string.IsNullOrWhiteSpace(_searchBox.Text)) HandleQueryChanged();
        }

        private void RenderSearchResults()
        {
            _searchPanel.Children.Clear();
            if (_currentResults.Count == 0)
            {
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                var heading = Ui.Txt(_searching ? "正在搜索全网行情…" : "没有找到匹配的行情", 14, Palette.InkSoft, true);
                heading.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(heading);
                var hint = Ui.Txt(_searching ? "正在匹配股票、ETF、指数、期货与 OKX 永续合约" : "试试完整代码、公司英文名，或合约代码（如 MU-USDT-SWAP）", 11.2, Palette.Muted, false);
                hint.HorizontalAlignment = HorizontalAlignment.Center;
                hint.TextAlignment = TextAlignment.Center;
                hint.TextTrimming = TextTrimming.None;
                hint.TextWrapping = TextWrapping.Wrap;
                hint.Margin = new Thickness(0, 7, 0, 0);
                hint.MaxWidth = 540;
                stack.Children.Add(hint);
                var box = new Border { Height = 172, Child = stack };
                _searchPanel.Children.Add(box);
                return;
            }
            int shown = 0;
            var visible = _currentResults.Take(9).ToList();
            foreach (var candidate in visible)
            {
                bool added = _state.ContainsFavorite(candidate.Favorite.Id);
                var row = new SearchResultRow(candidate, added, AddCandidate);
                row.SetLast(shown == visible.Count - 1);
                _searchPanel.Children.Add(row);
                shown++;
            }
        }

        private void AddCandidate(SearchCandidate candidate)
        {
            if (candidate == null || candidate.Favorite == null) return;
            string id = candidate.Favorite.Id;
            bool existed = _state.ContainsFavorite(id);
            if (!existed)
            {
                _state.AddFavorite(candidate.Favorite);
                AppLog.Write("AddFavorite " + id + " (" + candidate.Favorite.Name + ")");
                var refreshHandler = RefreshRequested;
                if (refreshHandler != null) refreshHandler();
            }
            _pendingFlashId = id;
            if (_searchBox.Text.Length > 0) _searchBox.Text = "";
            else HandleQueryChanged();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                FavoriteRow row;
                if (_rows.TryGetValue(id, out row)) row.FlashHighlight();
                _pendingFlashId = null;
            }));
            ShowToast(existed ? "已在自选中 · 点击「固定到任务栏」让它一直显示" : "已加入自选 · 点「固定到任务栏」让它一直显示");
        }

        private void UpdateSectionHeader()
        {
            if (string.IsNullOrWhiteSpace(_searchBox.Text))
            {
                _sectionTitle.Text = "我的自选";
                _sectionCount.Text = _state.SnapshotFavorites().Length.ToString();
                _sectionCountPill.Background = Palette.B("#E9DFCC");
                _sectionCount.Foreground = Palette.AccentDeep;
                _sectionHint.Text = "上下拖动任意行情可调整顺序";
                _sectionHint.Foreground = Palette.Muted;
            }
            else
            {
                _sectionTitle.Text = "搜索结果";
                _sectionCount.Text = _currentResults.Count.ToString();
                _sectionCountPill.Background = Palette.B("#E5DFD2");
                _sectionCount.Foreground = Palette.Blue;
                if (_searching)
                {
                    _sectionHint.Text = "正在查找更多匹配行情…";
                    _sectionHint.Foreground = Palette.AccentDeep;
                }
                else if (_remoteFailed)
                {
                    _sectionHint.Text = "全网搜索暂不可用 · 可尝试完整代码或稍后重试";
                    _sectionHint.Foreground = Palette.Warn;
                }
                else
                {
                    _sectionHint.Text = "按 Enter 添加最匹配行情   ·   Esc 清空";
                    _sectionHint.Foreground = Palette.Muted;
                }
            }
        }

        // ============================================================ favorites
        /// <summary>Called by the app on the UI thread whenever the watchlist or pins change.</summary>
        public void RefreshFavorites()
        {
            var favorites = _state.SnapshotFavorites();
            var pinnedIds = _state.SnapshotPinnedIds();
            var pins = new HashSet<string>(pinnedIds, StringComparer.Ordinal);
            _watchPanel.Children.Clear();
            _rows.Clear();
            for (int i = 0; i < favorites.Length; i++)
            {
                var fav = favorites[i];
                int pinnedIndex = Array.IndexOf(pinnedIds, fav.Id);
                bool pinned = pinnedIndex >= 0;
                var row = new FavoriteRow(fav, _service.GetQuote(fav.Id), _service.GetItemError(fav.Id),
                    pinned, pinned && pinnedIndex > 0, pinned && pinnedIndex < pinnedIds.Length - 1);
                row.PinnedIndex = pinnedIndex;
                row.PinRequested += TogglePin;
                row.RemoveRequested += RemoveFavorite;
                row.MoveRequested += MovePinned;
                row.SetLast(i == favorites.Length - 1);
                _rows[fav.Id] = row;
                _watchPanel.Children.Add(row);
            }
            if (favorites.Length == 0) _watchPanel.Children.Add(BuildEmptyWatchState());
            MarkListDragVisual();
            if (!string.IsNullOrWhiteSpace(_searchBox.Text)) UpdateSectionHeader();
            else UpdateSectionHeader();
        }

        private FrameworkElement BuildEmptyWatchState()
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(Ui.Icon(IconData.Chart, 30, Palette.Dim));
            var title = Ui.Txt("还没有自选行情", 15.5, Palette.Ink, true);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(title);
            var hint = Ui.Txt("在上方搜索框中输入股票名称或代码，例如「美光」「NVDA」「BTC-USDT-SWAP」。\n添加后点「固定到任务栏」，就能一直显示在任务栏上。", 11.4, Palette.Muted, false);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.TextAlignment = TextAlignment.Center;
            hint.TextTrimming = TextTrimming.None;
            hint.Margin = new Thickness(0, 8, 0, 0);
            hint.MaxWidth = 520;
            stack.Children.Add(hint);
            return new Border { Height = 220, Child = stack };
        }

        private void TogglePin(string id)
        {
            string name = "";
            FavoriteItem f = _state.SnapshotFavorites().FirstOrDefault(x => x.Id == id);
            if (f != null) name = f.Name;
            string result = _state.TogglePinned(id);
            AppLog.Write("TogglePin " + id + " -> " + result);
            if (result == "pinned") ShowToast("已固定「" + name + "」· 现在会一直显示在任务栏");
            else if (result == "unpinned") ShowToast("已取消固定「" + name + "」");
            else if (result == "limit") ShowToast("任务栏最多固定 " + StateStore.MaxPinned + " 个行情，请先取消一个已固定品种");
        }

        private void RemoveFavorite(string id)
        {
            FavoriteItem f = _state.SnapshotFavorites().FirstOrDefault(x => x.Id == id);
            string name = f == null ? "" : f.Name;
            if (_state.RemoveFavorite(id)) ShowToast("已从自选移除「" + name + "」");
            if (f != null) AppLog.Write("RemoveFavorite " + id + " (" + name + ")");
        }

        private void MovePinned(string id, int delta)
        {
            FavoriteItem f = _state.SnapshotFavorites().FirstOrDefault(x => x.Id == id);
            string name = f == null ? "" : f.Name;
            if (_state.MovePinned(id, delta))
            {
                AppLog.Write("MovePinned " + id + " delta=" + delta);
                ShowToast("已将「" + name + "」在任务栏" + (delta < 0 ? "向左" : "向右") + "移动一位");
            }
        }

        // -------------------------------------------------- drag any watchlist row
        // You can grab any row in the watchlist (not only the arrow buttons), drag it up/down,
        // and it moves through the pinned order as it crosses each neighbour. Live preview writes
        // the new pinned order immediately so the taskbar and the next mouse frame agree.
        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            int guard = 0;
            while (source != null && guard++ < 100)
            {
                var typed = source as T;
                if (typed != null) return typed;
                try { source = VisualTreeHelper.GetParent(source); }
                catch { return null; }
            }
            return null;
        }

        private static bool HasActionAncestor(DependencyObject source, DependencyObject stopAt)
        {
            int guard = 0;
            while (source != null && guard++ < 100 && !ReferenceEquals(source, stopAt))
            {
                if (source is ActionBorder) return true;
                try { source = VisualTreeHelper.GetParent(source); }
                catch { return false; }
            }
            return false;
        }

        private void OnListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || _listDragActive) return;
            if (_watchCard.Visibility != Visibility.Visible) return;
            var source = e.OriginalSource as DependencyObject;
            if (source == null) return;
            FavoriteRow row = FindAncestor<FavoriteRow>(source);
            if (row == null || !_rows.ContainsKey(row.FavoriteId)) return;
            // Leave pin / cancel / remove / arrow buttons to perform their own click action.
            if (HasActionAncestor(source, row)) return;
            _listDragCandidateId = row.FavoriteId;
            _listDragOrigin = e.GetPosition(this);
        }

        private void OnListPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_listDragCandidateId == null && !_listDragActive) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_listDragActive) CompleteListDrag(); else _listDragCandidateId = null;
                return;
            }
            if (!_listDragActive)
            {
                if (_listDragCandidateId == null) return;
                Point p0 = e.GetPosition(this);
                if (Math.Abs(p0.X - _listDragOrigin.X) <= 4 && Math.Abs(p0.Y - _listDragOrigin.Y) <= 4) return;
                FavoriteRow candidate;
                if (!_rows.TryGetValue(_listDragCandidateId, out candidate))
                {
                    _listDragCandidateId = null;
                    return;
                }
                _listDragActive = true;
                _listDragId = _listDragCandidateId;
                _listDragCandidateId = null;
                _listDragOriginalRowIndex = Array.FindIndex(_state.SnapshotFavorites(), f => f.Id == _listDragId);
                _listDragOriginalPinnedIndex = candidate.PinnedIndex;
                try { if (!IsMouseCaptured) CaptureMouse(); } catch { }
                Cursor = Cursors.SizeNS;
                MarkListDragVisual();
                AppLog.Write("ListDragStart " + _listDragId + " row=" + _listDragOriginalRowIndex + " taskbar=" + _listDragOriginalPinnedIndex);
            }
            if (_listDragActive)
            {
                Point p = e.GetPosition(this);
                UpdateListDragPreview(p.Y);
                e.Handled = true;
            }
        }

        private void OnListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (_listDragActive)
            {
                e.Handled = true;
                CompleteListDrag();
            }
            else _listDragCandidateId = null;
        }

        private void OnListLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_listDragActive) CompleteListDrag();
        }

        private void UpdateListDragPreview(double pointerY)
        {
            var favorites = _state.SnapshotFavorites();
            int current = -1;
            for (int i = 0; i < favorites.Length; i++) if (favorites[i].Id == _listDragId) { current = i; break; }
            if (current < 0) return;
            int target = current;
            while (target > 0)
            {
                FavoriteRow previous;
                if (!_rows.TryGetValue(favorites[target - 1].Id, out previous)) break;
                Point c = previous.TranslatePoint(new Point(0, previous.ActualHeight / 2.0), this);
                if (pointerY < c.Y) target--; else break;
            }
            while (target < favorites.Length - 1)
            {
                FavoriteRow next;
                if (!_rows.TryGetValue(favorites[target + 1].Id, out next)) break;
                Point c = next.TranslatePoint(new Point(0, next.ActualHeight / 2.0), this);
                if (pointerY > c.Y) target++; else break;
            }
            if (target == current) return;
            AppLog.Write("ListDragPreview " + _listDragId + " row " + current + " -> " + target);
            _state.MoveFavoriteTo(_listDragId, target);
        }

        private void MarkListDragVisual()
        {
            foreach (var row in _rows.Values)
            {
                bool dragging = _listDragActive && row.FavoriteId == _listDragId;
                row.Opacity = dragging ? 0.55 : 1.0;
                Panel.SetZIndex(row, dragging ? 20 : 0);
            }
        }

        private void CompleteListDrag()
        {
            if (!_listDragActive) return;
            string id = _listDragId;
            int originalRow = _listDragOriginalRowIndex;
            int originalPinned = _listDragOriginalPinnedIndex;
            int finalRow = Array.FindIndex(_state.SnapshotFavorites(), f => f.Id == id);
            int finalPinned = Array.IndexOf(_state.SnapshotPinnedIds(), id);
            _listDragActive = false;
            _listDragId = null;
            _listDragCandidateId = null;
            _listDragOriginalRowIndex = -1;
            _listDragOriginalPinnedIndex = -1;
            Cursor = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            MarkListDragVisual();
            bool movedRow = finalRow >= 0 && finalRow != originalRow;
            bool movedTaskbar = originalPinned >= 0 && finalPinned >= 0 && finalPinned != originalPinned;
            if (movedRow || movedTaskbar)
            {
                AppLog.Write("ListDragReorder " + id + " row=" + originalRow + "->" + finalRow + " taskbar=" + originalPinned + "->" + finalPinned);
                FavoriteItem f = _state.SnapshotFavorites().FirstOrDefault(x => x.Id == id);
                string name = f == null ? "该行情" : f.Name;
                if (movedTaskbar) ShowToast("已把「" + name + "」移到任务栏第 " + (finalPinned + 1) + " 位");
                else ShowToast("已把「" + name + "」移到自选第 " + (finalRow + 1) + " 项");
            }
        }

        public void UpdateQuote(Quote quote)
        {
            if (quote == null) return;
            FavoriteRow row;
            if (_rows.TryGetValue(quote.Id, out row)) row.SetQuote(quote, _service.GetItemError(quote.Id));
            UpdateStatus();
        }

        /// <summary>Called by the app on the UI thread when any feed reports a change.</summary>
        public void RefreshHealthUi()
        {
            foreach (var pair in _rows)
                pair.Value.SetQuote(_service.GetQuote(pair.Key), _service.GetItemError(pair.Key));
            UpdateStatus();
        }

        // =============================================================== status
        private static string SourceName(string s)
        {
            if (s == Catalog.SrcOkx) return "OKX";
            if (s == Catalog.SrcYahoo) return "Yahoo Finance";
            if (s == Catalog.SrcGold) return "黄金行情";
            return s;
        }

        private void SetStatus(string text, Brush dot, int kind)
        {
            _statusText.Text = text;
            _statusDot.Fill = dot;
            if (_statusKind == kind) return;
            _statusKind = kind;
            if (kind == 0)
            {
                _statusText.Foreground = Palette.B("#2F6152");
            }
            else if (kind == 1)
            {
                _statusText.Foreground = Palette.Warn;
            }
            else
            {
                _statusText.Foreground = Palette.Muted;
            }
        }

        private void UpdateStatus()
        {
            if (!IsVisible) return;
            var favorites = _state.SnapshotFavorites();
            if (favorites.Length == 0)
            {
                SetStatus("等待添加自选", Palette.Muted, 2);
                _updatedText.Text = "暂无行情";
                _statusPill.ToolTip = "输入代码或名称添加行情；固定后的行情将显示在任务栏。";
                return;
            }
            var active = new HashSet<string>(favorites.Select(f => f.Source), StringComparer.Ordinal);
            var health = _service.SnapshotHealth().Where(h => active.Contains(h.Source)).ToArray();
            DateTime last = DateTime.MinValue;
            foreach (var h in health) if (h.LastSuccessUtc > last) last = h.LastSuccessUtc;
            DateTime now = DateTime.UtcNow;
            if (last == DateTime.MinValue)
            {
                SetStatus("正在连接行情…", Palette.Warn, 1);
                _updatedText.Text = "等待首次更新…";
            }
            else if ((now - last).TotalSeconds <= 25)
            {
                SetStatus("实时行情", Palette.Down, 0);
                _updatedText.Text = "最近更新 " + Fmt.TimeLocal(last);
            }
            else if (health.Any(h => !h.Succeeded && h.LastAttemptUtc >= last))
            {
                SetStatus("连接中断 · 正在重试", Palette.Warn, 1);
                _updatedText.Text = "最后更新 " + Fmt.TimeLocal(last);
            }
            else
            {
                SetStatus("等待行情更新…", Palette.Muted, 2);
                _updatedText.Text = "最后更新 " + Fmt.TimeLocal(last);
            }
            var errors = health.Where(h => !string.IsNullOrEmpty(h.LastError))
                .Select(h => SourceName(h.Source) + "：" + h.LastError).ToArray();
            _statusPill.ToolTip = "自动刷新：OKX 永续约 1.5 秒 · 美股约 6 秒 · 黄金约 6 秒\n数据来自公开行情接口，仅供参考" +
                                   (errors.Length > 0 ? "\n\n" + string.Join("\n", errors) : "");
        }

        private void ShowToast(string text)
        {
            _toastText.Text = text;
            _toast.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        // ============================================================= keyboard
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (!string.IsNullOrEmpty(_searchBox.Text))
                {
                    _searchBox.Text = "";
                    _searchBox.Focus();
                }
                else HidePanel();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                AddBest();
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                ShowToast("正在刷新实时行情…");
                var handler = RefreshRequested;
                if (handler != null) handler();
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
                e.Handled = true;
            }
        }
    }
}
