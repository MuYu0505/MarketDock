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
    /// A compact paper-ticket price strip. On Windows 11 it prefers the logo-free compact
    /// layout in the taskbar's left free stretch (the old Widgets/weather tile), then a
    /// regular taskbar slot, and finally a floating strip just above the taskbar.
    /// </summary>
    public sealed class TickerBarWindow : Window
    {
        private const double ChipW = 180;
        private const double CompactSelfW = 52;
        private const double CompactChipMinW = 84;
        private const double CompactChipMaxW = 132;
        private const double OverflowW = 50;
        private const double SelfW = 84;
        private const double RootPad = 10; // 2px border + 8px horizontal padding

        private readonly StateStore _state;
        private readonly Func<string, Quote> _quoteLookup;
        private readonly Border _root;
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
        private bool _builtCompact;
        private double _builtChipWidth = -1;
        private bool _compactLayout;
        private double _compactChipWidth = CompactChipMinW;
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

            _stack.Children.Add(_selfButton);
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

        private void UpdateSelfStyle()
        {
            if (_selfButton == null || _selfContent == null) return;
            _selfButton.Width = _compactLayout ? CompactSelfW : SelfW;
            _selfButton.Height = _compactLayout ? 36 : 28;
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
            var label = Ui.Txt("自选", _compactLayout ? 11.0 : 11.8, fg, true);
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
                    AppLog.Write("Dock " + m.WindowsName + " build=" + m.WindowsBuild + " mode=" + m.Mode +
                                 " usable=" + m.Usable + " gap=" + m.AvailableWidth + " freeGap=" + m.FreeGapWidth +
                                 " appsRight=" + m.AppButtonsRight + " apps=" + m.AppButtonCount +
                                 " leftBoundary=" + m.LeftBoundary + " leftGap=" + m.LeftGapWidth +
                                 " trayLeft=" + m.TrayLeft + " band=" + m.BandMinLeft + ".." + m.BandMaxRight +
                                 (string.IsNullOrEmpty(m.Reason) ? "" : " note=" + m.Reason));
                if (changed || !_built) ApplyLayout(m, changed || !_built);
            }
            catch { }
            finally { _docking = false; }
        }

        private static double NaturalWidth(int shown, bool overflow)
        {
            return RootPad + SelfW + (shown * ChipW) + (overflow ? OverflowW : 0);
        }

        private static double CompactNaturalWidth(int shown, bool overflow, double chipWidth)
        {
            return RootPad + CompactSelfW + (shown * chipWidth) + (overflow ? OverflowW : 0);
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
            bool compact = m.IsCompactLeft;
            if (_compactLayout != compact)
            {
                _compactLayout = compact;
                UpdateSelfStyle();
            }
            // Win11's preferred mode uses the left free stretch with a logo-free,
            // two-line quote tile. A floating fallback has nearly the full taskbar
            // width available and can also show every pinned quote.
            int layoutWidth = m.IsFloating
                ? Math.Max(0, m.TaskbarRight - m.TaskbarLeft - (2 * TaskbarGeometry.FloatingMargin))
                : (compact ? Math.Max(0, m.LeftGapWidth - (2 * TaskbarGeometry.CompactLeftMargin)) : m.AvailableWidth);
            int shown = total;
            double chipWidth = compact ? CompactChipMinW : ChipW;
            if (compact)
            {
                while (shown > 0 && CompactNaturalWidth(shown, shown < total, CompactChipMinW) > layoutWidth) shown--;
                int visibleRight = total - shown;
                if (shown > 0)
                {
                    double forChips = layoutWidth - RootPad - CompactSelfW - (visibleRight > 0 ? OverflowW : 0);
                    chipWidth = Math.Min(CompactChipMaxW, Math.Floor((forChips / shown) * 2.0) / 2.0);
                    if (chipWidth < CompactChipMinW) chipWidth = CompactChipMinW;
                }
            }
            else
            {
                while (shown > 0 && NaturalWidth(shown, shown < total) > layoutWidth - 6) shown--;
            }
            int hidden = total - shown;
            double natural = compact
                ? CompactNaturalWidth(shown, hidden > 0, chipWidth)
                : NaturalWidth(shown, hidden > 0);
            if (natural > layoutWidth)
            {
                if (IsVisible) Hide();
                return;
            }
            if (rebuild || !_built || _builtShown != shown || _builtHidden != hidden ||
                _builtCompact != compact || Math.Abs(_builtChipWidth - chipWidth) > 0.1)
            {
                _compactChipWidth = chipWidth;
                RebuildContent(_pinnedItems.Take(shown).Select(f => f.Id).ToList(), hidden, compact);
                _built = true;
                _builtShown = shown;
                _builtHidden = hidden;
                _builtCompact = compact;
                _builtChipWidth = chipWidth;
            }
            if (m.IsFloating)
            {
                // Prefer the right edge just above the tray, but keep the full strip on the
                // taskbar's monitor if the taskbar itself does not span the whole width.
                Left = Math.Max(m.TaskbarLeft + TaskbarGeometry.FloatingMargin,
                    m.TaskbarRight - TaskbarGeometry.FloatingMargin - natural);
                Top = Math.Max(0, m.TaskbarTop - m.Height - TaskbarGeometry.FloatingGap);
            }
            else if (compact)
            {
                Left = m.TaskbarLeft + TaskbarGeometry.CompactLeftMargin;
                Top = m.TaskbarTop;
            }
            else
            {
                Left = m.BandMaxRight - natural;
                Top = m.TaskbarTop;
            }
            Width = natural;
            Height = m.Height;
            Opacity = 1;
            _selfButton.ToolTip = "打开自选行情 · " + m.ModeLabel + "\n点击任意行情也可打开自选";
            if (!IsVisible) Show();
            EnsureAboveTaskbar();
        }

        private void RebuildContent(List<string> shownIds, int hidden, bool compact)
        {
            _stack.Children.Clear();
            _chips.Clear();
            _shownIds.Clear();
            _dragCandidateId = null;
            _dragId = null;
            _dragActive = false;
            _dragOriginalIndex = -1;
            var seen = new HashSet<string>();
            var lookup = _pinnedItems.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (string id in shownIds)
            {
                if (!seen.Add(id)) continue;
                FavoriteItem item;
                if (!lookup.TryGetValue(id, out item)) continue;
                var chip = new TickerChip(item, _quoteLookup(item.Id), RaiseOpen, compact,
                    compact ? _compactChipWidth : ChipW);
                _chips[item.Id] = chip;
                _shownIds.Add(item.Id);
                _stack.Children.Add(chip);
            }
            if (hidden > 0)
            {
                var more = new ActionBorder
                {
                    Width = OverflowW, Height = compact ? 36 : 28, CornerRadius = new CornerRadius(4),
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

        /// <summary>
        /// Human-readable snapshot for the tray's "任务栏适配检测…" entry. It reports the
        /// OS/build, the real occupied bounds read from the Win11 taskbar, the selected
        /// docked/floating mode and the ticker's actual on-screen rectangle.
        /// </summary>
        public string BuildTaskbarDiagnostics()
        {
            var sb = new StringBuilder();
            TaskbarMetrics m = _metrics;
            sb.AppendLine("检测时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (m == null)
            {
                sb.AppendLine("任务栏检测尚未完成，请稍候再试。");
                return sb.ToString().TrimEnd();
            }
            sb.AppendLine("系统版本：" + m.WindowsName + "（Build " + m.WindowsBuild + "）");
            sb.AppendLine("检测方式：" + (m.IsWindows11
                ? "Windows 11 新版任务栏（UI Automation 实际按钮边界）"
                : "传统任务栏按钮区域"));
            if (!m.TaskbarFound)
            {
                sb.AppendLine("任务栏：未找到");
                sb.AppendLine("适配结论：" + m.Explanation);
                sb.AppendLine("行情条状态：未显示");
                sb.AppendLine("诊断日志：" + AppLog.FilePath);
                return sb.ToString().TrimEnd();
            }
            sb.AppendLine("任务栏范围：x=" + m.TaskbarLeft + ".." + m.TaskbarRight + "，y=" + m.TaskbarTop + ".." +
                          m.TaskbarBottom + "，高度 " + m.Height + " px");
            if (m.LeftBoundary > 0)
            {
                int leftSafe = Math.Max(0, m.LeftGapWidth - (2 * TaskbarGeometry.CompactLeftMargin));
                sb.AppendLine("左侧首个任务栏控件左边界：x=" + m.LeftBoundary + " px；左侧空位 " + m.LeftGapWidth +
                              " px（扣除两侧 " + TaskbarGeometry.CompactLeftMargin + " px 后可用 " + leftSafe +
                              " px，紧凑内嵌至少需 " + TaskbarGeometry.MinCompactDockWidth + " px）");
            }
            else
            {
                sb.AppendLine("任务栏左侧空位：未检测到可安全使用的左侧区域");
            }
            if (m.AppButtonsDetected)
            {
                sb.AppendLine("程序按钮最右边界：x=" + m.AppButtonsRight + " px" +
                              (m.AppButtonCount > 0 ? "（已识别 " + m.AppButtonCount + " 个 Win11 任务栏按钮）" : ""));
            }
            else
            {
                sb.AppendLine("程序按钮边界：未能可靠识别");
            }
            if (m.TrayLeft > 0) sb.AppendLine("系统托盘左边界：x=" + m.TrayLeft + " px");
            sb.AppendLine("任务栏右侧安全空位：" + m.AvailableWidth + " px（原始间隔 " + m.FreeGapWidth +
                          " px；右侧内嵌至少需 " + TaskbarGeometry.MinDockWidth + " px）");
            sb.AppendLine("适配结论：" + m.Explanation);
            sb.AppendLine("当前模式：" + m.ModeLabel);
            if (IsVisible && m.Usable)
            {
                sb.AppendLine("行情条位置：x=" + (int)Math.Round(Left) + "，y=" + (int)Math.Round(Top) +
                              "；尺寸 " + (int)Math.Round(Width) + "×" + (int)Math.Round(Height) + " px");
                int hidden = Math.Max(0, _pinnedItems.Count - _shownIds.Count);
                sb.AppendLine("显示内容：已固定 " + _pinnedItems.Count + " 条，当前显示 " + _shownIds.Count + " 条" +
                              (hidden > 0 ? "，折叠 " + hidden + " 条到 +" + hidden : ""));
            }
            else if (_suppressedByFullscreen)
            {
                sb.AppendLine("行情条当前：因全屏应用在前台而临时隐藏");
            }
            else
            {
                sb.AppendLine("行情条当前：未显示");
            }
            if (m.IsCompactLeft)
            {
                sb.AppendLine("说明：已隐藏 MarketDock 标识，使用任务栏左侧无品牌紧凑区；行情以两行卡片显示代码、涨跌幅与最新价，点击任意行情或「自选」打开面板。");
            }
            else if (m.IsFloating)
            {
                sb.AppendLine("说明：Windows 11 任务栏没有足够空间时，行情条会自动悬浮在任务栏正上方，不遮挡程序按钮与托盘。");
            }
            else if (m.Usable)
            {
                sb.AppendLine("说明：行情条位于程序按钮与系统托盘之间的真实空位，并会在点击任务栏后继续保持置顶。");
            }
            sb.AppendLine("诊断日志：" + AppLog.FilePath);
            return sb.ToString().TrimEnd();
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
            private readonly bool _compact;
            public readonly string FavoriteId;

            public TickerChip(FavoriteItem fav, Quote initial, Action<string> clicked, bool compact, double width)
            {
                _fav = fav;
                _compact = compact;
                FavoriteId = fav.Id;
                Width = width; Height = compact ? 36 : 30; CornerRadius = new CornerRadius(4);
                Background = Brushes.Transparent; VerticalAlignment = VerticalAlignment.Center;
                BorderBrush = Palette.Line; BorderThickness = new Thickness(1, 0, 0, 0);
                if (compact)
                {
                    // Two-line tile for the narrow Win11 left-side quote zone:
                    // code + change on top, bold last price below. This keeps all
                    // essential quote information readable in roughly 90-100 px.
                    var compactGrid = new Grid { Margin = new Thickness(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center };
                    compactGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    compactGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    compactGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    compactGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var compactLabel = Ui.Txt(Catalog.DeriveBandCode(fav), 9.2, Palette.Muted, false);
                    compactLabel.VerticalAlignment = VerticalAlignment.Center;
                    compactLabel.TextTrimming = TextTrimming.CharacterEllipsis;
                    Grid.SetRow(compactLabel, 0);
                    Grid.SetColumn(compactLabel, 0);
                    compactGrid.Children.Add(compactLabel);
                    _price = Ui.Txt("…", 12.4, Palette.Ink, true, true);
                    _price.HorizontalAlignment = HorizontalAlignment.Stretch;
                    _price.TextAlignment = TextAlignment.Right;
                    _price.Margin = new Thickness(0, -1, 0, 0);
                    Grid.SetRow(_price, 1);
                    Grid.SetColumn(_price, 0);
                    Grid.SetColumnSpan(_price, 2);
                    compactGrid.Children.Add(_price);
                    _pct = Ui.Txt("", 9.3, Palette.Flat, true, false);
                    _pct.FontFamily = Fonts.Latin;
                    _pct.HorizontalAlignment = HorizontalAlignment.Right;
                    _pct.VerticalAlignment = VerticalAlignment.Center;
                    _pct.TextAlignment = TextAlignment.Right;
                    _pct.Margin = new Thickness(3, 0, 0, 0);
                    Grid.SetRow(_pct, 0);
                    Grid.SetColumn(_pct, 1);
                    compactGrid.Children.Add(_pct);
                    Child = compactGrid;
                }
                else
                {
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
                }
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
                _price.FontSize = _compact
                    ? (_price.Text.Length > 9 ? 10.8 : 12.4)
                    : (_price.Text.Length > 10 ? 11.3 : 12.8);
                _pct.Text = Fmt.BandChange(q);
                _pct.Foreground = Fmt.ChangeColor(q);
            }
        }
    }
}
