using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MarketDock
{
    /// <summary>
    /// A compact paper-ticket price strip that sits in the taskbar's free stretch.
    /// Pinned instruments can be reordered by dragging a quote left or right.
    /// </summary>
    public sealed class TickerBarWindow : Window
    {
        private const double BrandW = 132;
        private const double ChipW = 180;
        private const double OverflowW = 50;
        private const double SelfW = 84;
        private const double RootPad = 10; // 2px border + 8px horizontal padding
        private const double ChromeW = RootPad + BrandW + SelfW;

        private readonly StateStore _state;
        private readonly Func<string, Quote> _quoteLookup;
        private readonly Border _root;
        private readonly ActionBorder _brandButton;
        private readonly ActionBorder _selfButton;
        private readonly StackPanel _selfContent;
        private readonly StackPanel _stack;
        private readonly DispatcherTimer _timer;
        private readonly DispatcherTimer _zTimer;
        private IntPtr _hwnd;
        private readonly Dictionary<string, TickerChip> _chips = new Dictionary<string, TickerChip>();
        private List<FavoriteItem> _pinnedItems = new List<FavoriteItem>();
        private List<string> _shownIds = new List<string>();
        private TaskbarMetrics _metrics;
        private bool _built;
        private int _builtShown = -1;
        private int _builtHidden = -1;
        private bool _docking;
        private bool _selfHover;
        private bool _popupOpen;
        private bool _suppressedByFullscreen;
        private string _dragId;
        private string _dragCandidateId;
        private bool _dragActive;
        private int _dragOriginalIndex = -1;
        private Point _dragOriginWindow;

        public event Action<string> OpenRequested;
        public event Action<string, int> MoveRequested;

        public TickerBarWindow(StateStore state, Func<string, Quote> quoteLookup)
        {
            _state = state;
            _quoteLookup = quoteLookup;
            Title = "MarketDock 行情条";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = RuntimeConfig.ShowInTaskbar;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000; Top = -32000; Width = 900; Height = 40; Opacity = 0;
            SourceInitialized += OnSourceInitialized;

            _stack = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true
            };
            _root = new Border
            {
                Background = Palette.Paper,
                BorderBrush = Palette.B("#C6B99F"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 4, 0, 4),
                Padding = new Thickness(4, 0, 4, 0),
                Child = _stack,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };
            _root.Effect = Ui.Shadow(10, 0.32, 1, 270);
            Content = _root;

            _brandButton = BuildBrandButton();
            _selfContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _selfButton = new ActionBorder
            {
                Width = SelfW, Height = 28, CornerRadius = new CornerRadius(4),
                BorderBrush = Palette.Line, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(5, 0, 0, 0), Child = _selfContent,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "打开自选行情 · 输入名称或代码添加股票 / OKX 合约"
            };
            AutomationProperties.SetName(_selfButton, "打开自选行情");
            Ui.Clickable(_selfButton, () => RaiseOpen(null));
            Ui.Hover(_selfButton, h => { _selfHover = h; UpdateSelfStyle(); });
            UpdateSelfStyle();
            PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
            PreviewMouseMove += OnPreviewMouseMove;
            PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;

            _stack.Children.Add(_brandButton);
            _stack.Children.Add(_selfButton);
            ToolTipService.SetInitialShowDelay(_brandButton, 650);
            ToolTipService.SetShowDuration(_brandButton, 10000);
            _brandButton.ToolTip = "MarketDock 行情条 · 点击打开自选\n拖动行情可调整顺序 · 右键菜单";
            ToolTipService.SetInitialShowDelay(_selfButton, 500);

            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Interval = TimeSpan.FromMilliseconds(1800);
            _timer.Tick += async (s, e) => await RefreshDockAsync();
            // Shell_TrayWnd is also topmost. Whenever the user clicks the taskbar (or a Start
            // menu / flyout brings it forward), Windows can put the taskbar above us in the
            // topmost band. Re-assert without activation so the price strip can never hide below it.
            _zTimer = new DispatcherTimer(DispatcherPriority.Normal);
            _zTimer.Interval = TimeSpan.FromMilliseconds(300);
            _zTimer.Tick += (s, e) => EnsureAboveTaskbar();
            Loaded += (s, e) =>
            {
                _timer.Start();
                _zTimer.Start();
                var startupMeasure = RefreshDockAsync();
            };
            Closed += (s, e) => { _timer.Stop(); _zTimer.Stop(); };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                _hwnd = hwnd;
                int ex = GetWindowLong(hwnd, -20);
                if (!RuntimeConfig.ShowInTaskbar)
                    SetWindowLong(hwnd, -20, ex | 0x00000080); // WS_EX_TOOLWINDOW: not in Alt+Tab
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>
        /// True when the foreground window is a real fullscreen application/game covering the
        /// primary monitor. Desktop/Explorer shell windows and our own windows are not treated
        /// as fullscreen because the price strip belongs to the taskbar in those states.
        /// </summary>
        private bool IsForegroundFullscreen()
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == _hwnd) return false;
            var cls = new StringBuilder(128);
            GetClassName(foreground, cls, cls.Capacity);
            string name = cls.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd") return false;
            uint pid;
            GetWindowThreadProcessId(foreground, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return false;
            RECT r;
            if (!GetWindowRect(foreground, out r)) return false;
            int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);
            if (sw <= 0 || sh <= 0) return false;
            return r.Left <= 0 && r.Top <= 0 && r.Right >= sw && r.Bottom >= sh;
        }

        private void EnsureAboveTaskbar()
        {
            if (_hwnd == IntPtr.Zero || !_state.State.ShowBand) return;
            // A fullscreen game/video owns the whole monitor. Behave like the real taskbar:
            // step out of its way while it is foreground, then come straight back.
            if (IsForegroundFullscreen())
            {
                _suppressedByFullscreen = true;
                if (IsVisible) Hide();
                return;
            }
            if (_suppressedByFullscreen)
            {
                _suppressedByFullscreen = false;
                if (_metrics != null) ApplyLayout(_metrics, true);
            }
            if (!IsVisible) return;
            try
            {
                // HWND_TOPMOST; NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER
                SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
            }
            catch { }
        }

        private ActionBorder BuildBrandButton()
        {
            var monogram = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Background = Palette.Inverse,
                Child = new TextBlock
                {
                    Text = "M", FontFamily = Fonts.Serif, FontSize = 15.5, FontWeight = FontWeights.Bold,
                    Foreground = Palette.OnInverse, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                VerticalAlignment = VerticalAlignment.Center
            };
            var wordmark = new TextBlock
            {
                Text = "MarketDock", FontFamily = Fonts.Serif, FontSize = 14.2, FontWeight = FontWeights.Bold,
                Foreground = Palette.Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0)
            };
            TextOptions.SetTextFormattingMode(wordmark, TextFormattingMode.Display);
            var inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            inner.Children.Add(monogram);
            inner.Children.Add(wordmark);
            var button = new ActionBorder
            {
                Width = BrandW, Height = 28, CornerRadius = new CornerRadius(4),
                Background = Brushes.Transparent, Child = inner, VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(button, "行情条，打开自选行情");
            Ui.Clickable(button, () => RaiseOpen(null));
            Ui.Hover(button, h => button.Background = h ? Palette.B("#E8DFCF") : Brushes.Transparent);
            return button;
        }

        private void UpdateSelfStyle()
        {
            if (_selfButton == null || _selfContent == null) return;
            _selfContent.Children.Clear();
            Brush fg;
            if (_popupOpen)
            {
                _selfButton.Background = _selfHover ? Palette.B("#354940") : Palette.Inverse;
                fg = Palette.B("#E6D2A4");
            }
            else
            {
                _selfButton.Background = _selfHover ? Palette.B("#E8DFCF") : Brushes.Transparent;
                fg = Palette.AccentDeep;
            }
            var label = Ui.Txt("自选", 11.8, fg, true);
            _selfContent.Children.Add(label);
            var glyph = Ui.Icon(IconData.ChevronUp, 12, fg);
            ((FrameworkElement)glyph).Margin = new Thickness(2, 0, 0, 0);
            _selfContent.Children.Add(glyph);
        }

        private void RaiseOpen(string id)
        {
            var handler = OpenRequested;
            if (handler != null) handler(id);
        }

        public void SetPopupOpen(bool open)
        {
            _popupOpen = open;
            UpdateSelfStyle();
        }

        /// <summary>Call on the UI thread whenever favorites/pins changed.</summary>
        public void RefreshFromState()
        {
            var favorites = _state.SnapshotFavorites().ToList();
            var lookup = favorites.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());
            var pins = new List<FavoriteItem>();
            foreach (string id in _state.SnapshotPinnedIds())
            {
                FavoriteItem item;
                if (lookup.TryGetValue(id, out item)) pins.Add(item);
            }
            _pinnedItems = pins;
            if (_metrics != null) ApplyLayout(_metrics, true);
        }

        public async Task RefreshDockNowAsync()
        {
            await RefreshDockAsync();
        }

        private async Task RefreshDockAsync()
        {
            if (_docking) return;
            _docking = true;
            try
            {
                var m = await Task.Run(() => TaskbarGeometry.Measure());
                bool changed = _metrics == null || _metrics.Key != m.Key;
                _metrics = m;
                if (changed)
                    AppLog.Write("Dock usable=" + m.Usable + " available=" + m.AvailableWidth +
                                 " appsRight=" + m.AppButtonsRight + " band=" + m.BandMinLeft + ".." + m.BandMaxRight +
                                 (string.IsNullOrEmpty(m.Reason) ? "" : " note=" + m.Reason));
                if (changed || !_built) ApplyLayout(m, changed || !_built);
            }
            catch { }
            finally { _docking = false; }
        }

        private static double NaturalWidth(int shown, bool overflow)
        {
            return RootPad + BrandW + SelfW + (shown * ChipW) + (overflow ? OverflowW : 0);
        }

        private void ApplyLayout(TaskbarMetrics m, bool rebuild)
        {
            if (m == null) return;
            if (_suppressedByFullscreen)
            {
                if (IsVisible) Hide();
                return;
            }
            if (!_state.State.ShowBand || !m.Usable)
            {
                if (IsVisible) Hide();
                return;
            }
            int total = _pinnedItems.Count;
            int shown = total;
            while (shown > 0 && NaturalWidth(shown, shown < total) > m.AvailableWidth - 6) shown--;
            int hidden = total - shown;
            double natural = NaturalWidth(shown, hidden > 0);
            if (natural > m.AvailableWidth)
            {
                if (IsVisible) Hide();
                return;
            }
            if (rebuild || !_built || _builtShown != shown || _builtHidden != hidden)
            {
                RebuildContent(_pinnedItems.Take(shown).Select(f => f.Id).ToList(), hidden);
                _built = true;
                _builtShown = shown;
                _builtHidden = hidden;
            }
            double left = m.BandMaxRight - natural;
            Left = left;
            Top = m.TaskbarTop;
            Width = natural;
            Height = m.Height;
            Opacity = 1;
            if (!IsVisible) Show();
            EnsureAboveTaskbar();
        }

        private void RebuildContent(List<string> shownIds, int hidden)
        {
            _stack.Children.Clear();
            _chips.Clear();
            _shownIds.Clear();
            _dragCandidateId = null;
            _dragId = null;
            _dragActive = false;
            _dragOriginalIndex = -1;
            _stack.Children.Add(_brandButton);
            var seen = new HashSet<string>();
            var lookup = _pinnedItems.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (string id in shownIds)
            {
                if (!seen.Add(id)) continue;
                FavoriteItem item;
                if (!lookup.TryGetValue(id, out item)) continue;
                var chip = new TickerChip(item, _quoteLookup(item.Id), RaiseOpen);
                _chips[item.Id] = chip;
                _shownIds.Add(item.Id);
                _stack.Children.Add(chip);
            }
            if (hidden > 0)
            {
                var more = new ActionBorder
                {
                    Width = OverflowW, Height = 28, CornerRadius = new CornerRadius(4),
                    Background = Brushes.Transparent, Child = Ui.Txt("+" + hidden, 11.5, Palette.Muted, true, true),
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(more, "查看另外 " + hidden + " 个已固定的行情");
                Ui.Clickable(more, () => RaiseOpen(null));
                Ui.Hover(more, h => more.Background = h ? Palette.B("#E8DFCF") : Brushes.Transparent);
                more.ToolTip = "还有 " + hidden + " 个已固定行情，打开自选查看全部";
                _stack.Children.Add(more);
            }
            _stack.Children.Add(_selfButton);
        }

        // ------------------------------------------------------ drag reorder
        // Window-level preview events are used instead of per-chip mouse handlers: they see
        // the gesture from the first pixel, survive crossing into sibling chips, and capture
        // the pointer for the whole bar. The chips are reordered live under the cursor.
        private TickerChip FindChipAtWindowX(double windowX)
        {
            foreach (string id in _shownIds)
            {
                TickerChip chip;
                if (!_chips.TryGetValue(id, out chip)) continue;
                Point p = chip.TranslatePoint(new Point(0, 0), this);
                if (windowX >= p.X && windowX <= p.X + chip.ActualWidth) return chip;
            }
            return null;
        }

        private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || _dragActive) return;
            Point p = e.GetPosition(this);
            TickerChip chip = FindChipAtWindowX(p.X);
            if (chip == null) { _dragCandidateId = null; return; }
            _dragCandidateId = chip.FavoriteId;
            _dragOriginWindow = p;
        }

        private void OnPreviewMouseMove(object sender, MouseEventArgs e)
        {
            // After the drag starts the candidate id is cleared, so keep listening while
            // _dragActive is true as well. (Missing this was why only DragStart was logged.)
            if (_dragCandidateId == null && !_dragActive) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                if (_dragActive) { CompleteActiveDrag(); return; }
                _dragCandidateId = null;
                return;
            }
            Point p = e.GetPosition(this);
            if (!_dragActive)
            {
                if (Math.Abs(p.X - _dragOriginWindow.X) <= 4 && Math.Abs(p.Y - _dragOriginWindow.Y) <= 4) return;
                TickerChip chip;
                if (!_chips.TryGetValue(_dragCandidateId, out chip)) { _dragCandidateId = null; return; }
                _dragActive = true;
                _dragId = _dragCandidateId;
                _dragCandidateId = null;
                _dragOriginalIndex = _shownIds.IndexOf(_dragId);
                chip.Opacity = 0.55;
                chip.Cursor = Cursors.SizeWE;
                Panel.SetZIndex(chip, 20);
                try { if (!IsMouseCaptured) CaptureMouse(); } catch { }
                AppLog.Write("DragStart " + _dragId + " at=" + _dragOriginalIndex);
            }
            if (_dragActive)
            {
                MoveDragPreview(p.X);
                e.Handled = true;
            }
        }

        private void MoveDragPreview(double pointerX)
        {
            int current = _shownIds.IndexOf(_dragId);
            if (current < 0) return;
            int idx = current;
            while (idx > 0)
            {
                TickerChip left;
                if (!_chips.TryGetValue(_shownIds[idx - 1], out left)) break;
                double center = left.TranslatePoint(new Point(left.ActualWidth / 2.0, 0), this).X;
                if (pointerX < center) idx--; else break;
            }
            while (idx < _shownIds.Count - 1)
            {
                TickerChip right;
                if (!_chips.TryGetValue(_shownIds[idx + 1], out right)) break;
                double center = right.TranslatePoint(new Point(right.ActualWidth / 2.0, 0), this).X;
                if (pointerX > center) idx++; else break;
            }
            if (idx == current) return;
            TickerChip moving;
            if (!_chips.TryGetValue(_dragId, out moving)) return;
            _shownIds.RemoveAt(current);
            _shownIds.Insert(idx, _dragId);
            // Preview only: the persisted order is updated once when the pointer is released.
            _stack.Children.Remove(moving);
            _stack.Children.Insert(1 + idx, moving);
            AppLog.Write("DragPreview " + _dragId + " " + current + " -> " + idx);
        }

        private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (_dragActive)
            {
                e.Handled = true;
                CompleteActiveDrag();
            }
            else
            {
                _dragCandidateId = null;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_dragActive) CompleteActiveDrag();
        }

        private void CompleteActiveDrag()
        {
            if (!_dragActive) return;
            string id = _dragId;
            int original = _dragOriginalIndex;
            int final = _shownIds.IndexOf(id);
            _dragActive = false;
            _dragId = null;
            _dragCandidateId = null;
            _dragOriginalIndex = -1;
            TickerChip chip;
            if (!string.IsNullOrEmpty(id) && _chips.TryGetValue(id, out chip))
            {
                chip.Opacity = 1;
                chip.Cursor = Cursors.Hand;
                Panel.SetZIndex(chip, 0);
            }
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (final >= 0 && final != original)
            {
                AppLog.Write("DragReorder " + id + " from=" + original + " to=" + final);
                var handler = MoveRequested;
                if (handler != null) handler(id, final);
            }
        }

        /// <summary>Update one chip without rebuilding the bar.</summary>
        public void UpdateQuote(Quote quote)
        {
            if (quote == null) return;
            TickerChip chip;
            if (_chips.TryGetValue(quote.Id, out chip)) chip.SetQuote(quote);
        }

        private sealed class TickerChip : ActionBorder
        {
            private readonly FavoriteItem _fav;
            private readonly TextBlock _price;
            private readonly TextBlock _pct;
            public readonly string FavoriteId;

            public TickerChip(FavoriteItem fav, Quote initial, Action<string> clicked)
            {
                _fav = fav;
                FavoriteId = fav.Id;
                Width = ChipW; Height = 30; CornerRadius = new CornerRadius(4);
                Background = Brushes.Transparent; VerticalAlignment = VerticalAlignment.Center;
                BorderBrush = Palette.Line; BorderThickness = new Thickness(1, 0, 0, 0);
                var grid = new Grid { Margin = new Thickness(9, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
                var label = Ui.Txt(Catalog.DeriveBandCode(fav), 10.1, Palette.Muted, false);
                label.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(label, 0);
                grid.Children.Add(label);
                _price = Ui.Txt("…", 12.8, Palette.Ink, true, true);
                _price.HorizontalAlignment = HorizontalAlignment.Right;
                _price.TextAlignment = TextAlignment.Right;
                _price.Margin = new Thickness(3, 0, 5, 0);
                Grid.SetColumn(_price, 1);
                grid.Children.Add(_price);
                _pct = Ui.Txt("", 10.6, Palette.Flat, true, false);
                _pct.FontFamily = Fonts.Latin;
                _pct.HorizontalAlignment = HorizontalAlignment.Right;
                _pct.TextAlignment = TextAlignment.Right;
                Grid.SetColumn(_pct, 2);
                grid.Children.Add(_pct);
                Child = grid;
                MouseEnter += (s, e) => { Background = Palette.B("#E8DFCF"); };
                MouseLeave += (s, e) => { Background = Brushes.Transparent; };
                Activated += () => clicked(fav.Id);
                AutomationProperties.SetName(this, "打开 " + fav.Name + " " + fav.Market + " 行情");
                ToolTipService.SetInitialShowDelay(this, 600);
                ToolTip = fav.Name + " · " + fav.Market + "\n" + fav.Symbol + "\n点击打开自选 · 左右拖动调整任务栏顺序";
                if (initial != null) SetQuote(initial);
            }

            public void SetQuote(Quote q)
            {
                if (q == null) { _price.Text = "…"; _pct.Text = ""; return; }
                _price.Text = Fmt.Price(q.Price, _fav);
                _price.FontSize = _price.Text.Length > 10 ? 11.3 : 12.8;
                _pct.Text = Fmt.BandChange(q);
                _pct.Foreground = Fmt.ChangeColor(q);
            }
        }
    }
}
