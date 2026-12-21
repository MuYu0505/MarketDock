using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace MarketDock
{
    public sealed class TaskbarMetrics
    {
        public bool TaskbarFound;
        public bool IsWindows11;
        public int WindowsBuild;
        public string WindowsName;
        public bool AppButtonsDetected;
        public bool Usable;
        public string Mode;
        public string Reason;
        public int TaskbarLeft;
        public int TaskbarTop;
        public int TaskbarRight;
        public int TaskbarBottom;
        public int Height;
        public int TrayLeft;
        public int AppButtonsRight;
        public int AppButtonCount;
        public int LeftBoundary;
        public int LeftGapWidth;
        public int FreeGapWidth;
        public int BandMinLeft;
        public int BandMaxRight;
        public int AvailableWidth;

        public bool IsFloating
        {
            get { return Mode == "floating"; }
        }

        public bool IsCompactLeft
        {
            get { return Mode == "left"; }
        }

        public string ModeLabel
        {
            get
            {
                if (Mode == "left") return "任务栏左侧行情区";
                if (Mode == "docked") return "任务栏内嵌";
                if (Mode == "floating") return "任务栏上方悬浮";
                return "未显示";
            }
        }

        public string ModeSummary
        {
            get
            {
                if (Mode == "left") return "已嵌入任务栏左侧空位";
                if (Mode == "docked") return "已嵌入任务栏空位";
                if (Mode == "floating") return "已悬浮在任务栏正上方";
                return "当前未显示";
            }
        }

        public string Explanation
        {
            get
            {
                if (!Usable) return "行情条暂不可显示：" + (string.IsNullOrEmpty(Reason) ? "未检测到可用的任务栏空位" : Reason);
                if (IsFloating) return Reason;
                if (IsCompactLeft)
                    return "已按 Windows 11 新版任务栏的实际按钮边界，在左侧空位嵌入无品牌标识的紧凑行情区；空位足够时全部已固定行情可并排显示，不再折叠成 +N。";
                return IsWindows11
                    ? "已按 Windows 11 新版任务栏的实际按钮边界避开程序按钮和托盘，嵌入任务栏空位。"
                    : "已按传统任务栏按钮边界避开程序按钮和托盘，嵌入任务栏空位。";
            }
        }

        public string Key
        {
            get
            {
                return WindowsBuild + "|" + Mode + "|" + TaskbarLeft + "|" + TaskbarTop + "|" + TaskbarRight + "|" +
                       TaskbarBottom + "|" + TrayLeft + "|" + AppButtonsRight + "|" + AppButtonCount + "|" +
                       LeftBoundary + "|" + AvailableWidth + "|" + Usable;
            }
        }
    }

    /// <summary>
    /// Reads the real taskbar / tray / running-app-button bounds. The ticker band is placed
    /// in the empty stretch between the app buttons and the notification area.
    ///
    /// Windows 11's XAML taskbar can draw app buttons beyond the legacy ReBarWindow32 /
    /// MSTaskListWClass bounds. Those legacy rectangles are therefore only a fallback on
    /// old Windows 10 taskbars; on Windows 11 the visible TaskListButtonAutomationPeer
    /// bounds are measured directly. If the user removes the Widgets/weather button and
    /// the taskbar leaves open space on its left, a compact logo-free ticker is docked
    /// there. When neither side leaves a safe stretch, it floats just above the taskbar
    /// instead of hiding or covering application buttons.
    /// </summary>
    public static class TaskbarGeometry
    {
        // With the brand wordmark removed from the strip, the smallest right-side dock
        // (self button + "+N" overflow, no quote chips) is 144 DIPs wide.
        public const int MinDockWidth = 144;
        // Left compact dock needs room for its buttons plus at least one quote and "+N".
        public const int MinCompactDockWidth = 196;
        public const int CompactLeftMargin = 8;
        public const int FloatingGap = 8;
        public const int FloatingMargin = 12;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RTL_OSVERSIONINFOEXW
        {
            public uint dwOSVersionInfoSize;
            public uint dwMajorVersion;
            public uint dwMinorVersion;
            public uint dwBuildNumber;
            public uint dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string windowName);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);
        [DllImport("ntdll.dll")]
        private static extern int RtlGetVersion(ref RTL_OSVERSIONINFOEXW versionInfo);

        private static int _lastButtonsRight;

        private static Version GetRealOsVersion()
        {
            try
            {
                var info = new RTL_OSVERSIONINFOEXW();
                info.dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(RTL_OSVERSIONINFOEXW));
                if (RtlGetVersion(ref info) == 0)
                    return new Version((int)info.dwMajorVersion, (int)info.dwMinorVersion, (int)info.dwBuildNumber);
            }
            catch { }
            return Environment.OSVersion.Version;
        }

        public static TaskbarMetrics Measure()
        {
            var m = new TaskbarMetrics();
            Version os = GetRealOsVersion();
            m.WindowsBuild = os.Build;
            m.IsWindows11 = os.Build >= 22000;
            m.WindowsName = m.IsWindows11 ? "Windows 11" : (os.Major >= 10 ? "Windows 10" : "Windows");
            m.Mode = "hidden";

            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero)
            {
                m.Reason = "找不到任务栏";
                return m;
            }
            m.TaskbarFound = true;
            RECT tb;
            if (!GetWindowRect(taskbar, out tb))
            {
                m.Reason = "无法读取任务栏位置";
                return m;
            }
            m.TaskbarLeft = tb.Left; m.TaskbarTop = tb.Top; m.TaskbarRight = tb.Right; m.TaskbarBottom = tb.Bottom;
            m.Height = tb.Bottom - tb.Top;
            if (m.Height <= 0 || tb.Right - tb.Left <= m.Height)
            {
                m.Reason = "不支持的任务栏方向";
                return m;
            }
            // This taskbar component is designed for the standard bottom Windows taskbar.
            int screenHeight = GetSystemMetrics(1);
            if (screenHeight <= 0) screenHeight = (int)SystemParameters.PrimaryScreenHeight;
            if (tb.Top < screenHeight / 2)
            {
                m.Reason = "仅支持底部任务栏";
                return m;
            }
            IntPtr tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            IntPtr rebar = FindWindowEx(taskbar, IntPtr.Zero, "ReBarWindow32", null);
            RECT trayRect, rebarRect;
            if (tray == IntPtr.Zero || rebar == IntPtr.Zero || !GetWindowRect(tray, out trayRect) || !GetWindowRect(rebar, out rebarRect))
            {
                m.Reason = "找不到任务栏托盘区域";
                return m;
            }

            m.TrayLeft = trayRect.Left;
            int appButtonsRight = -1;
            int appButtonCount = 0;
            int leftBoundary = -1;
            if (m.IsWindows11)
            {
                int uiaTrayLeft;
                m.AppButtonsDetected = MeasureWin11Taskbar(taskbar, tb, out appButtonsRight, out appButtonCount,
                    out uiaTrayLeft, out leftBoundary);
                // The first real tray item can start before the broad legacy TrayNotifyWnd
                // if a future shell build draws some of its chrome outside that HWND.
                if (uiaTrayLeft >= tb.Left && uiaTrayLeft < tb.Right) m.TrayLeft = Math.Min(m.TrayLeft, uiaTrayLeft);
            }
            else
            {
                appButtonsRight = GetLegacyButtonsRight(taskbar, rebar, trayRect.Left);
                m.AppButtonsDetected = appButtonsRight > 0;
            }

            m.AppButtonsRight = appButtonsRight;
            m.AppButtonCount = appButtonCount;
            m.LeftBoundary = leftBoundary;
            m.LeftGapWidth = leftBoundary >= tb.Left ? Math.Max(0, leftBoundary - tb.Left) : 0;
            m.BandMaxRight = m.TrayLeft - 6;
            if (appButtonsRight >= 0)
            {
                m.FreeGapWidth = Math.Max(0, m.TrayLeft - appButtonsRight);
                m.BandMinLeft = Math.Max(rebarRect.Left + 4, appButtonsRight + 8);
            }
            else
            {
                m.FreeGapWidth = 0;
                m.BandMinLeft = m.BandMaxRight;
            }
            m.AvailableWidth = Math.Max(0, m.BandMaxRight - m.BandMinLeft);

            if (m.IsWindows11)
            {
                int usableLeft = m.LeftGapWidth - (2 * CompactLeftMargin);
                if (m.AppButtonsDetected && m.LeftGapWidth > 0 && usableLeft >= MinCompactDockWidth)
                {
                    // Brand-free left dock: the now-unused tile immediately before Start /
                    // Search (where Widgets/weather used to live) is used for real quotes.
                    m.Usable = true;
                    m.Mode = "left";
                    return m;
                }
                if (m.AppButtonsDetected && m.AvailableWidth >= MinDockWidth)
                {
                    m.Usable = true;
                    m.Mode = "docked";
                    return m;
                }
                // Windows 11 commonly centers a row of XAML app buttons across the legacy
                // taskbar band. Do not draw over them and do not silently disappear: use
                // a topmost floating strip just above the taskbar instead. This fallback
                // also covers a transient UI Automation failure safely.
                m.Usable = true;
                m.Mode = "floating";
                m.Reason = m.AppButtonsDetected
                    ? "Windows 11 任务栏左侧与右侧均没有足够的内嵌空位，已自动切换为「任务栏上方悬浮」"
                    : "Windows 11 任务栏按钮边界检测失败，已自动切换为「任务栏上方悬浮」以避开程序按钮";
                return m;
            }

            m.Usable = m.AppButtonsDetected && m.AvailableWidth >= 220;
            if (m.Usable)
            {
                m.Mode = "docked";
            }
            else
            {
                m.Reason = "任务栏暂无可用的空位";
            }
            return m;
        }

        /// <summary>
        /// Measures Windows 11's visible XAML taskbar buttons without clamping them to the
        /// legacy ReBarWindow32 rectangle. On current Windows 11 builds the app buttons use
        /// class Taskbar.TaskListButtonAutomationPeer (or an Appid: automation id), while
        /// system-tray items use SystemTray.* classes / SystemTrayIcon ids. leftBoundary is
        /// the left edge of the first interactive taskbar item (Widgets, Start, Search,
        /// Task View or an app button), i.e. the right limit of the left-side free space.
        /// </summary>
        private static bool MeasureWin11Taskbar(IntPtr taskbar, RECT taskbarRect, out int buttonsRight,
            out int buttonCount, out int trayLeft, out int leftBoundary)
        {
            buttonsRight = -1;
            buttonCount = 0;
            trayLeft = -1;
            leftBoundary = -1;
            try
            {
                var shell = AutomationElement.FromHandle(taskbar);
                if (shell == null) return false;
                var nodes = shell.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                for (int i = 0; i < nodes.Count; i++)
                {
                    try
                    {
                        var c = nodes[i].Current;
                        var r = c.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0 || r.Width >= 500) continue;
                        if (r.Top < taskbarRect.Top - 4 || r.Bottom > taskbarRect.Bottom + 4) continue;
                        string cls = c.ClassName ?? "";
                        string id = c.AutomationId ?? "";
                        bool isAppButton = string.Equals(cls, "Taskbar.TaskListButtonAutomationPeer", StringComparison.Ordinal) ||
                                           id.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase);
                        bool isTaskbarControl = string.Equals(id, "WidgetsButton", StringComparison.Ordinal) ||
                                                string.Equals(id, "StartButton", StringComparison.Ordinal) ||
                                                string.Equals(id, "SearchButton", StringComparison.Ordinal) ||
                                                string.Equals(id, "TaskViewButton", StringComparison.Ordinal);
                        if (isAppButton)
                        {
                            int right = (int)Math.Ceiling(r.Right);
                            if (right > buttonsRight) buttonsRight = right;
                            buttonCount++;
                        }
                        if (isAppButton || isTaskbarControl)
                        {
                            int left = (int)Math.Floor(r.Left);
                            if (left >= taskbarRect.Left && left < taskbarRect.Right &&
                                (leftBoundary < 0 || left < leftBoundary)) leftBoundary = left;
                        }
                        if (!isAppButton && (cls.StartsWith("SystemTray.", StringComparison.Ordinal) ||
                                 string.Equals(id, "SystemTrayIcon", StringComparison.Ordinal) ||
                                 string.Equals(id, "NotifyItemIcon", StringComparison.Ordinal)))
                        {
                            int left = (int)Math.Floor(r.Left);
                            if (left >= taskbarRect.Left && left < taskbarRect.Right && (trayLeft < 0 || left < trayLeft)) trayLeft = left;
                        }
                    }
                    catch { }
                }
                return buttonCount > 0 && buttonsRight > 0;
            }
            catch
            {
                return false;
            }
        }

        private static int GetLegacyButtonsRight(IntPtr taskbar, IntPtr rebar, int trayLeft)
        {
            RECT rebarRect;
            GetWindowRect(rebar, out rebarRect);
            IntPtr switcher = FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null);
            IntPtr list = switcher != IntPtr.Zero ? FindWindowEx(switcher, IntPtr.Zero, "MSTaskListWClass", null) : IntPtr.Zero;
            if (list == IntPtr.Zero) list = FindWindowEx(rebar, IntPtr.Zero, "MSTaskListWClass", null);
            RECT listRect;
            int listLeft = rebarRect.Left, listRight = trayLeft;
            if (list != IntPtr.Zero && GetWindowRect(list, out listRect))
            {
                listLeft = listRect.Left;
                listRight = Math.Min(listRect.Right, trayLeft);
            }
            int maxRight = -1;
            try
            {
                // A window-handle peer alone does not expose explorer's toolbar buttons; the
                // taskbar element obtained from the desktop root does. Filter its descendants
                // to the running-apps band so Start, Task View and tray icons are excluded.
                var root = AutomationElement.RootElement;
                var shell = root.FindFirst(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ClassNameProperty, "Shell_TrayWnd"));
                if (shell != null)
                {
                    var nodes = shell.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        try
                        {
                            var r = nodes[i].Current.BoundingRectangle;
                            if (r.IsEmpty || r.Width <= 0 || r.Height <= 0 || r.Width >= 500) continue;
                            if (r.Top < rebarRect.Top - 4 || r.Bottom > rebarRect.Bottom + 4) continue;
                            if (r.Left < listLeft - 4 || r.Right > listRight + 4) continue;
                            if (r.Right > maxRight)
                                maxRight = (int)Math.Ceiling(r.Right);
                        }
                        catch { }
                    }
                }
            }
            catch
            {
                // If UI Automation is busy, reuse the last known safe boundary rather than
                // covering any application buttons.
            }
            if (maxRight >= listLeft)
            {
                _lastButtonsRight = maxRight;
                return maxRight;
            }
            if (_lastButtonsRight > rebarRect.Left) return _lastButtonsRight;
            return Math.Min(rebarRect.Left + 480, trayLeft - 260);
        }
    }
}
