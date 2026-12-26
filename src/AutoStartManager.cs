using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MarketDock
{
    internal static class AutoStartManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "MarketDock";

        public static string ExecutablePath
        {
            get
            {
                try
                {
                    string path = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                }
                catch { }
                return Process.GetCurrentProcess().MainModule.FileName;
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    return key.GetValue(ValueName) != null;
                }
            }
            catch { return false; }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return false;
                    if (enabled) key.SetValue(ValueName, "\"" + ExecutablePath + "\" --autostart");
                    else key.DeleteValue(ValueName, false);
                }
                AppLog.Write("AutoStart=" + enabled + " for " + ExecutablePath);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Write("AutoStart change failed: " + ex.Message);
                return false;
            }
        }
    }

    internal sealed class TrayHost : IDisposable
    {
        private readonly NotifyIcon _notify;
        private readonly ContextMenuStrip _menu;
        private readonly Icon _icon;
        private readonly ToolStripMenuItem _autoStartItem;
        private readonly ToolStripMenuItem _refreshItem;
        private readonly ToolStripMenuItem _diagnosticsItem;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _floatingItem;
        private readonly ToolStripMenuItem _compactItem;
        private bool _disposed;
        private bool _syncing;

        public event Action ShowPanelRequested;
        public event Action RefreshRequested;
        public event Action DiagnosticsRequested;
        public event Action ToggleCompact;
        public event Action ToggleFloating;
        public event Action<bool> AutoStartRequested;
        public event Action HelpRequested;
        public event Action ExitRequested;

        public TrayHost(bool autoStart)
        {
            _menu = new ContextMenuStrip
            {
                ShowImageMargin = false, ShowCheckMargin = true,
                Font = new System.Drawing.Font("Microsoft YaHei UI", 9f)
            };
            _openItem = new ToolStripMenuItem("打开自选行情");
            _openItem.Font = new System.Drawing.Font(_openItem.Font, System.Drawing.FontStyle.Bold);
            _openItem.Click += (s, e) => Raise(ShowPanelRequested);
            _refreshItem = new ToolStripMenuItem("立即刷新行情");
            _refreshItem.Click += (s, e) => Raise(RefreshRequested);
            _diagnosticsItem = new ToolStripMenuItem("任务栏适配检测…");
            _diagnosticsItem.Click += (s, e) => Raise(DiagnosticsRequested);
            _autoStartItem = new ToolStripMenuItem("开机自动显示") { Checked = autoStart, CheckOnClick = true };
            _autoStartItem.CheckedChanged += (s, e) =>
            {
                if (!_syncing)
                {
                    var handler = AutoStartRequested;
                    if (handler != null) handler(_autoStartItem.Checked);
                }
            };
            _floatingItem = new ToolStripMenuItem("桌面悬浮模式");
            _floatingItem.Click += (s,e)=>Raise(ToggleFloating);
            _compactItem = new ToolStripMenuItem("紧凑行情条");
            _compactItem.Click += (s,e)=>Raise(ToggleCompact);
            var helpItem = new ToolStripMenuItem("查看使用说明");
            helpItem.Click += (s, e) => Raise(HelpRequested);
            var exitItem = new ToolStripMenuItem("退出行情条");
            exitItem.Click += (s, e) => Raise(ExitRequested);
            _menu.Items.AddRange(new ToolStripItem[]
            {
                _openItem, new ToolStripSeparator(), _refreshItem, _diagnosticsItem,
                _floatingItem, _compactItem, _autoStartItem,
                helpItem, new ToolStripSeparator(), exitItem
            });
            Icon loaded = null;
            try { loaded = Icon.ExtractAssociatedIcon(AutoStartManager.ExecutablePath); } catch { }
            if (loaded == null) loaded = SystemIcons.Application;
            _icon = loaded;
            _notify = new NotifyIcon
            {
                Icon = _icon, Text = "行情条 · 实时自选行情", Visible = true, ContextMenuStrip = _menu
            };
            _notify.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) Raise(ShowPanelRequested);
            };
        }

        private static void Raise(Action handler)
        {
            if (handler != null) handler();
        }

        public void UpdateChecks(bool autoStart, bool compact, bool floating, string hotkey)
        {
            _syncing = true;
            try
            {
                _autoStartItem.Checked = autoStart;
                _floatingItem.Checked = floating;
                _compactItem.Checked = compact;
                _openItem.Text = "打开自选行情" + (hotkey==null ? "" : "    " + hotkey);
            }
            finally { _syncing = false; }
        }

        public void ShowAlert(string message)
        {
            try { _notify.ShowBalloonTip(8000,"MarketDock · 行情提醒",message,ToolTipIcon.Info); }
            catch (Exception ex) { AppLog.Write("Notification error " + ex.Message); }
        }

        public void ShowError(string message)
        {
            try { _notify.ShowBalloonTip(3500, "行情条", message, ToolTipIcon.Warning); } catch { }
        }

        public void ShowContextMenu()
        {
            try
            {
                var p = System.Windows.Forms.Cursor.Position;
                _menu.Show(new System.Drawing.Point(p.X, p.Y));
            }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _notify.Visible = false; _notify.Dispose(); } catch { }
            try { _menu.Dispose(); } catch { }
            try { if (_icon != null) _icon.Dispose(); } catch { }
        }
    }
}
