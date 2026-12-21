using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace MarketDock
{
    public sealed class TaskbarMetrics
    {
        public bool Usable;
        public string Reason;
        public int TaskbarLeft;
        public int TaskbarTop;
        public int TaskbarRight;
        public int TaskbarBottom;
        public int Height;
        public int AppButtonsRight;
        public int BandMinLeft;
        public int BandMaxRight;
        public int AvailableWidth;

        public string Key
        {
            get { return TaskbarTop + "|" + TaskbarLeft + "|" + BandMinLeft + "|" + BandMaxRight + "|" + Height + "|" + Usable; }
        }
    }

    /// <summary>
    /// Reads the real taskbar / tray / running-app-button bounds. The ticker band is placed
    /// only in the empty stretch between the app buttons and the notification area.
    /// </summary>
    public static class TaskbarGeometry
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string windowName);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        private static int _lastButtonsRight;

        public static TaskbarMetrics Measure()
        {
            var m = new TaskbarMetrics();
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero)
            {
                m.Reason = "找不到任务栏";
                return m;
            }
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
            int screenHeight = (int)SystemParameters.PrimaryScreenHeight;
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
            m.BandMaxRight = trayRect.Left - 6;
            m.AppButtonsRight = GetButtonsRight(taskbar, rebar, trayRect.Left);
            m.BandMinLeft = Math.Max(rebarRect.Left + 4, m.AppButtonsRight + 8);
            m.AvailableWidth = m.BandMaxRight - m.BandMinLeft;
            m.Usable = m.AvailableWidth >= 220;
            if (!m.Usable) m.Reason = "任务栏暂无可用的空位";
            return m;
        }

        private static int GetButtonsRight(IntPtr taskbar, IntPtr rebar, int trayLeft)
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
