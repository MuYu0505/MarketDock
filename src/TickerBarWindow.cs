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
    /// A responsive price strip that sits in the taskbar's free stretch.
    /// Pinned instruments can be reordered by dragging a quote left or right.
    /// </summary>
    public sealed class TickerBarWindow : Window
    {
        private const double OverflowW = 42;
        private const double RootPad = 10;
        private double BrandW { get { return _hideBrand ? 0 : _compact ? 36 : 124; } }
        private double SelfW { get { return _leftDock ? 52 : _compact ? 30 : 66; } }
        private double ChipW { get { return _leftDock ? _leftChipWidth : _compact ? 149 : 188; } }
        private const double MinLeftChipWidth = 84;
        private const double MaxLeftChipWidth = 132;
        private double _leftChipWidth = MinLeftChipWidth;
        private bool _compact, _floating, _leftDock, _hideBrand;
        private bool _moving, _closed;
        private Point? _brandDown;
        private readonly Func<string,string> _errorLookup;
        private const int HotkeyId = 0x4D44;
        public string Hotkey { get; private set; }
        public bool IsFloating { get { return _floating; } }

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

        public TickerBarWindow(StateStore state, Func<string, Quote> quoteLookup, Func<string,string> errorLookup = null)
        {
            _state = state;
            _quoteLookup = quoteLookup;
            _errorLookup = errorLookup ?? (id=>null);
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
                BorderBrush = Palette.Line,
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
            _brandButton.ToolTip = "MarketDock · 点击打开自选，右键切换模式";
            ToolTipService.SetInitialShowDelay(_selfButton, 500);

            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Interval = TimeSpan.FromMilliseconds(1800);
            _timer.Tick += async (s, e) =>
            {
                // A busy Explorer must not leave the strip parked off-screen at startup.
                if (_docking && _metrics==null)
                {
                    _metrics = new TaskbarMetrics();
                    ApplyLayout(_metrics,true);
                }
                RefreshHealth();
                await RefreshDockAsync();
            };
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
            Closed += (s, e) => { _closed=true; _timer.Stop(); _zTimer.Stop(); };
            Closing += (s,e) => { if (!string.IsNullOrEmpty(Hotkey)) UnregisterHotKey(_hwnd,HotkeyId); };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                _hwnd = hwnd;
                HwndSource.FromHwnd(hwnd).AddHook(HandleHotkey);
                foreach (char key in new[]{'M','K'})
                {
                    if (RegisterHotKey(hwnd, HotkeyId, 0x4003, key))
                    {
                        Hotkey="Ctrl + Alt + "+key;
                        break;
                    }
                }
                if (Hotkey==null) AppLog.Write("No free keyboard shortcut for MarketDock");
                int ex = GetWindowLong(hwnd, -20);
                if (!RuntimeConfig.ShowInTaskbar)
                    SetWindowLong(hwnd, -20, ex | 0x00000080); // WS_EX_TOOLWINDOW: not in Alt+Tab
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        private IntPtr HandleHotkey(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if (msg==0x0312 && wParam.ToInt32()==HotkeyId)
            {
                handled=true;
                Dispatcher.BeginInvoke(new Action(()=>RaiseOpen(null)));
            }
            return IntPtr.Zero;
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
            var button = new ActionBorder {
                Width=BrandW,Height=28,Background=Brushes.Transparent,CornerRadius=new CornerRadius(5)
            };
            AutomationProperties.SetName(button,"MarketDock，打开自选行情");
            Ui.Clickable(button,()=>RaiseOpen(null));
            Ui.Hover(button,h=>button.Background=h?Palette.PanelHover:Brushes.Transparent);
            button.PreviewMouseLeftButtonDown+=(s,e)=>{ if (_floating) _brandDown=e.GetPosition(this); };
            button.MouseMove+=(s,e)=>{
                if (!_floating || _moving || !_brandDown.HasValue || e.LeftButton!=MouseButtonState.Pressed) return;
                if ((e.GetPosition(this)-_brandDown.Value).Length < 4) return;
                _brandDown=null;
                _moving=true;
                try { DragMove(); _state.SetFloatPosition(Left,Top); }
                catch (InvalidOperationException) { }
                finally { _moving=false; if (_metrics!=null) ApplyLayout(_metrics,false); }
            };
            return button;
        }

        private void RefreshBrand()
        {
            var logo=Ui.Box(Ui.Icon(IconData.Trend,14,Palette.OnInverse),Palette.Inverse,6,new Thickness(0));
            logo.Width=logo.Height=22;
            var label=Ui.Txt("MarketDock",13.5,Palette.Ink,true,true);
            label.Margin=new Thickness(6,0,0,1);
            var content=_compact?Ui.Line(logo):Ui.Line(logo,label);
            content.HorizontalAlignment=HorizontalAlignment.Center;
            _brandButton.Child=content;
            _brandButton.Width=BrandW;
            _brandButton.Visibility=_hideBrand?Visibility.Collapsed:Visibility.Visible;
            _brandButton.Cursor=_floating?Cursors.SizeAll:Cursors.Hand;
            _brandButton.ToolTip=_floating?"悬浮行情 · 拖动图标移动，右键切换模式":"MarketDock · 右键切换模式";
            _selfButton.Width=SelfW;
            _selfButton.Height=_leftDock?36:28;
            _selfContent.HorizontalAlignment=HorizontalAlignment.Center;
            UpdateSelfStyle();
        }

        private void UpdateSelfStyle()
        {
            if (_selfButton == null || _selfContent == null) return;
            _selfContent.Children.Clear();
            Brush fg;
            if (_popupOpen)
            {
                _selfButton.Background = _selfHover ? Palette.InverseHover : Palette.Inverse;
                fg = Palette.OnInverse;
            }
            else
            {
                _selfButton.Background = _selfHover ? Palette.PanelHover : Brushes.Transparent;
                fg = Palette.AccentDeep;
            }
            var label = Ui.Txt("自选", 11.8, fg, true);
            if (!_compact || _leftDock) _selfContent.Children.Add(label);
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
            if (_docking || _closed) return;
            _docking = true;
            try
            {
                var m = await Task.Run(() => TaskbarGeometry.Measure());
                if (_closed) return;
                bool changed = _metrics == null || _metrics.Key != m.Key;
                _metrics = m;
                if (changed)
                    AppLog.Write("Dock " + m.WindowsName + " build=" + m.WindowsBuild + " mode=" + m.Mode +
                                 " usable=" + m.Usable + " gap=" + m.AvailableWidth + " freeGap=" + m.FreeGapWidth +
                                 " appsRight=" + m.AppButtonsRight + " apps=" + m.AppButtonCount +
                                 " leftBoundary=" + m.LeftBoundary + " leftGap=" + m.LeftGapWidth +
                                 " trayLeft=" + m.TrayLeft + " band=" + m.BandMinLeft + ".." + m.BandMaxRight +
                                 (string.IsNullOrEmpty(m.Reason) ? "" : " note=" + m.Reason));
                if (!_dragActive && !_moving) ApplyLayout(m, !_built);
            }
            catch (Exception ex)
            {
                if (!_closed && (_metrics==null || _metrics.Usable))
                {
                    AppLog.Write("Dock fallback " + ex.Message);
                    _metrics=new TaskbarMetrics();
                    ApplyLayout(_metrics,true);
                }
            }
            finally { _docking = false; }
        }

        private double NaturalWidth(int shown, bool overflow)
        {
            return RootPad + BrandW + SelfW + (shown * ChipW) + (overflow ? OverflowW : 0);
        }

        private void ApplyLayout(TaskbarMetrics m, bool rebuild)
        {
            if (m==null || _closed || _moving || _dragActive) return;
            if (_suppressedByFullscreen || !_state.State.ShowBand)
            {
                if (IsVisible) Hide();
                return;
            }
            var dpi=VisualTreeHelper.GetDpi(this);
            var work=SystemParameters.WorkArea;
            double room=m.AvailableWidth/dpi.DpiScaleX-3;
            int total=_pinnedItems.Count;
            bool oldCompact=_compact, oldFloat=_floating, oldLeft=_leftDock, oldHide=_hideBrand;
            double oldWidth=ChipW;
            _compact=_state.State.Compact;
            _floating=_state.State.Floating || !m.Usable || m.IsFloating || m.Height/dpi.DpiScaleY < 30 ||
                m.TaskbarTop/dpi.DpiScaleY > work.Bottom+8;
            // Explorer gives us physical pixel bounds. Compute the layout in WPF DIPs.
            double leftRoom=(m.LeftGapWidth-2*TaskbarGeometry.CompactLeftMargin)/dpi.DpiScaleX;
            _leftDock=!_floating && m.IsCompactLeft && leftRoom>=TaskbarGeometry.MinCompactDockWidth
                && m.Height/dpi.DpiScaleY>=38;
            _hideBrand=m.IsWindows11 && !_floating;
            if (_leftDock)
            {
                _compact=true;
                room=leftRoom;
                _leftChipWidth=MinLeftChipWidth;
            }
            else if (!_floating)
            {
                if (NaturalWidth(total,false)>room) _compact=true;
                int min=Math.Min(1,total);
                if (NaturalWidth(min,total>min)>room) _floating=true;
            }
            if (_floating)
            {
                _hideBrand=false;
                room=work.Width-2*TaskbarGeometry.FloatingMargin;
                _compact=_state.State.Compact || !_state.State.Floating;
                if (NaturalWidth(total,false)>room) _compact=true;
            }
            int shown=total;
            while (shown>0 && NaturalWidth(shown,shown<total)>room) shown--;
            int hidden=total-shown;
            if (_leftDock && shown>0)
            {
                double perChip=(room-RootPad-SelfW-(hidden>0?OverflowW:0))/shown;
                _leftChipWidth=Math.Min(MaxLeftChipWidth,Math.Floor(perChip*2)/2);
            }
            double natural=NaturalWidth(shown,hidden>0);
            if (oldLeft!=_leftDock || oldHide!=_hideBrand || oldWidth!=ChipW) rebuild=true;
            if (rebuild || !_built || _builtShown!=shown || _builtHidden!=hidden || oldCompact!=_compact || oldFloat!=_floating)
            {
                RefreshBrand();
                RebuildContent(_pinnedItems.Take(shown).Select(f=>f.Id).ToList(),hidden);
                _built=true; _builtShown=shown; _builtHidden=hidden;
            }
            Width=natural;
            Height=_floating?42:m.Height/dpi.DpiScaleY;
            double inset=Math.Min(4,Math.Max(0,(Height-(_leftDock?38:30))/2));
            _root.Margin=new Thickness(0,inset,0,inset);
            _selfButton.ToolTip="打开自选行情 · "+CurrentModeLabel;
            if (_floating)
            {
                Left=Math.Max(work.Left,Math.Min(_state.State.FloatX??work.Right-Width-TaskbarGeometry.FloatingMargin,work.Right-Width));
                Top=Math.Max(work.Top,Math.Min(_state.State.FloatY??work.Bottom-Height-TaskbarGeometry.FloatingGap,work.Bottom-Height));
            }
            else
            {
                Left=_leftDock ? (m.TaskbarLeft+TaskbarGeometry.CompactLeftMargin)/dpi.DpiScaleX
                    : m.BandMaxRight/dpi.DpiScaleX-natural;
                Top=m.TaskbarTop/dpi.DpiScaleY;
            }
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
                var chip = new TickerChip(item, RaiseOpen, ChipW, _compact, _leftDock);
                chip.SetQuote(_quoteLookup(item.Id),_errorLookup(item.Id));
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
                Ui.Hover(more, h => more.Background = h ? Palette.PanelHover : Brushes.Transparent);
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
            _brandDown=null;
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
            _brandDown=null;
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
            if (_chips.TryGetValue(quote.Id, out chip)) chip.SetQuote(quote,_errorLookup(quote.Id));
        }

        public void RefreshHealth()
        {
            foreach (var pair in _chips) pair.Value.SetQuote(_quoteLookup(pair.Key),_errorLookup(pair.Key));
        }

        private string CurrentModeLabel
        {
            get { return _state.State.Floating ? "桌面悬浮" : _floating ? "任务栏上方悬浮" :
                _leftDock ? "任务栏左侧行情区" : "任务栏内嵌"; }
        }

        public string BuildTaskbarDiagnostics()
        {
            var sb = new StringBuilder();
            var dpi = VisualTreeHelper.GetDpi(this);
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
            if (!m.TaskbarFound) sb.AppendLine("任务栏：未找到");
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
            sb.AppendLine("适配结论：" + (_state.State.Floating ? "已启用桌面悬浮模式" :
                (_floating && !m.IsFloating ? "未检测到足够的安全空位，自动悬浮" : m.Explanation)));
            sb.AppendLine("当前模式：" + CurrentModeLabel);
            if (IsVisible)
            {
                sb.AppendLine("行情条位置：x=" + (int)Math.Round(Left * dpi.DpiScaleX) + "，y=" + (int)Math.Round(Top * dpi.DpiScaleY) +
                              "；尺寸 " + (int)Math.Round(Width * dpi.DpiScaleX) + "×" + (int)Math.Round(Height * dpi.DpiScaleY) + " px");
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
            if (_leftDock)
            {
                sb.AppendLine("说明：已隐藏 MarketDock 标识，使用任务栏左侧无品牌紧凑区；行情以两行卡片显示代码、涨跌幅与最新价，点击任意行情或「自选」打开面板。");
            }
            else if (_floating && !_state.State.Floating)
            {
                sb.AppendLine("说明：任务栏没有足够空间时，行情条会自动悬浮在任务栏正上方，不遮挡程序按钮与托盘。");
            }
            else if (!_floating)
            {
                sb.AppendLine("说明：行情条位于程序按钮与系统托盘之间的真实空位，并会在点击任务栏后继续保持置顶。");
            }
            sb.AppendLine("诊断日志：" + AppLog.FilePath);
            return sb.ToString().TrimEnd();
        }


        private sealed class TickerChip : ActionBorder
        {
            private readonly FavoriteItem _fav;
            private readonly TextBlock _price;
            private readonly TextBlock _pct;
            public readonly string FavoriteId;

            private readonly bool _compact, _twoLine;
            public TickerChip(FavoriteItem fav, Action<string> clicked, double width, bool compact, bool twoLine)
            {
                _fav=fav; _compact=compact; FavoriteId=fav.Id;
                _twoLine=twoLine;
                Width=width; Height=twoLine?36:28; CornerRadius=new CornerRadius(4);
                Background=Brushes.Transparent; VerticalAlignment=VerticalAlignment.Center;
                BorderBrush=Palette.Line; BorderThickness=new Thickness(1,0,0,0);
                string code=Catalog.DeriveBandCode(fav);
                if (fav.Source==Catalog.SrcOkx && code.Length>(compact?5:6))
                    code=RowVisuals.Code(fav).Substring(0,compact?2:3)+"…永续";
                var label=Ui.Txt(code,compact?10.5:11.5,Palette.InkSoft,true);
                label.MaxWidth=compact?52:66;
                _price=Ui.Txt("…",13,Palette.Ink,true,true);
                _price.TextAlignment=TextAlignment.Right;
                _price.Margin=new Thickness(2,0,3,0);
                _pct=Ui.Txt("",11.5,Palette.Flat,true,true);
                _pct.TextAlignment=TextAlignment.Right;
                var priceBox=new Viewbox { Child=_price, Stretch=Stretch.Uniform, StretchDirection=StretchDirection.DownOnly, HorizontalAlignment=HorizontalAlignment.Right };
                var pctBox=new Viewbox { Child=_pct, Stretch=Stretch.Uniform, StretchDirection=StretchDirection.DownOnly, HorizontalAlignment=HorizontalAlignment.Right };
                if (twoLine)
                {
                    label.FontSize=9.5;
                    var top=Ui.Columns(new double[]{-1,0},label,pctBox);
                    var stack=new StackPanel { Margin=new Thickness(4,0,4,0), VerticalAlignment=VerticalAlignment.Center };
                    stack.Children.Add(top);
                    stack.Children.Add(priceBox);
                    Child=stack;
                }
                else
                {
                    var grid=Ui.Columns(new double[]{0,-1,compact?45:52},label,priceBox,pctBox);
                    grid.Margin=new Thickness(compact?4:8,0,compact?4:8,0);
                    Child=grid;
                }
                Ui.Hover(this,h=>Background=h?Palette.PanelHover:Brushes.Transparent);
                Activated+=()=>clicked(fav.Id);
                AutomationProperties.SetName(this,"打开 "+fav.Name+" "+fav.Market+" 行情");
                ToolTipService.SetInitialShowDelay(this,400);
            }

            public void SetQuote(Quote q,string error)
            {
                string issue=QuoteHealth.Problem(q,error,DateTime.UtcNow);
                _price.Text=q==null?"—":Fmt.Price(q.Price,_fav);
                _price.FontSize=_twoLine ? (_price.Text.Length>9?10.8:12.4) : _compact ? (_price.Text.Length>7?10:11.5) : (_price.Text.Length>10?11:13);
                _price.Foreground=issue!=null?Palette.Muted:Palette.Ink;
                _pct.Text=issue??Fmt.BandChange(q);
                _pct.FontSize=_twoLine ? 9.5 : _compact ? 10.5 : 11.5;
                _pct.Foreground=issue!=null?Palette.Warn:Fmt.ChangeColor(q);
                ToolTip=_fav.Symbol+" · "+_fav.Market+"\n"+_price.Text+"  "+_pct.Text+
                    (q==null?"":"  "+q.MarketState+" · 接收 "+Fmt.TimeLocal(q.ReceivedAtUtc))+
                    (error==null?"":"\n"+error)+"\n打开自选 · 左右拖动排序";
            }
        }
    }
}
