using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace MarketDock
{
    /// <summary>Wires the data engine, taskbar band, popup and tray icon together.</summary>
    internal sealed class AppController : IDisposable
    {
        private readonly Application _app;
        private readonly Dispatcher _dispatcher;
        private readonly StateStore _state;
        private readonly QuoteService _service;
        private readonly TickerBarWindow _bar;
        private readonly MarketPopupWindow _popup;
        private readonly TrayHost _tray;
        private EventWaitHandle _showEvent;
        private EventWaitHandle _exitEvent;
        private Thread _showWaiter;
        private bool _exiting;
        private bool _disposed;
        private bool _manualRefreshing;

        public AppController(Application app, bool showPanel)
        {
            _app = app;
            _dispatcher = app.Dispatcher;
            _dispatcher.UnhandledException += OnUnhandled;
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                AppLog.Write("Unobserved task exception: " + e.Exception);
                e.SetObserved();
            };
            AppLog.Write("Startup pid=" + Process.GetCurrentProcess().Id + " exe=" + AutoStartManager.ExecutablePath);

            _state = new StateStore();
            _state.EnsureSaved();
            _service = new QuoteService(_state);
            _bar = new TickerBarWindow(_state, _service.GetQuote, _service.GetItemError);
            _popup = new MarketPopupWindow(_state, _service);
            _tray = new TrayHost(AutoStartManager.IsEnabled());

            _bar.OpenRequested += OnBarOpenRequested;
            _bar.MoveRequested += OnBarMoveRequested;
            _bar.PreviewMouseRightButtonUp += (s, e) => { _tray.ShowContextMenu(); e.Handled = true; };
            _bar.IsVisibleChanged += (s, e) => { if (!_bar.IsVisible && _popup.IsVisible) _popup.HidePanel(); };
            _popup.IsVisibleChanged += (s, e) => _bar.SetPopupOpen(_popup.IsVisible);
            _popup.RefreshRequested += OnRefreshRequested;

            _tray.ShowPanelRequested += ShowPopupFromTray;
            _tray.RefreshRequested += OnRefreshRequested;
            _tray.DiagnosticsRequested += OnDiagnosticsRequested;
            _tray.ToggleCompact += ()=>_state.SetDisplay(_state.State.LightTheme,!_state.State.Compact,_state.State.Floating);
            _tray.ToggleFloating += ()=>_state.SetDisplay(_state.State.LightTheme,_state.State.Compact,!_state.State.Floating);
            _tray.AutoStartRequested += OnAutoStartRequested;
            _tray.HelpRequested += OnHelpRequested;
            _tray.ExitRequested += OnExitRequested;

            _state.Changed += OnStateChanged;
            _service.QuoteUpdated += q => _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_exiting || !ReferenceEquals(q,_service.GetQuote(q.Id))) return;
                string alert=_state.CheckAlert(q,_service.GetItemError(q.Id),DateTime.UtcNow);
                if (alert!=null)
                {
                    _tray.ShowAlert(alert);
                    _popup.RecordAlert(alert);
                }
                _bar.UpdateQuote(q);
                _popup.UpdateQuote(q);
            }));
            _service.HealthChanged += () => _dispatcher.BeginInvoke(new Action(() =>
            {
                _popup.RefreshHealthUi();
                _bar.RefreshHealth();
            }));
            _service.InstrumentsChanged += () => _dispatcher.BeginInvoke(new Action(() =>
            {
                _popup.OnInstrumentsUpdated();
            }));

            SetupShowSignal();
            _bar.RefreshFromState();
            _bar.Show();
            _popup.Hotkey=_bar.Hotkey;
            if (showPanel) _dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(ShowPopupFromTray));
            _bar.RefreshFromState();
            UpdateTrayChecks();
            _service.Start();
            AppLog.Write("Started; favorites=" + _state.SnapshotFavorites().Length +
                         " pinned=" + _state.SnapshotPinnedIds().Length +
                         " showBand=" + _state.State.ShowBand);
        }

        private void SetupShowSignal()
        {
            try
            {
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
                _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEventName);
                _showWaiter = new Thread(() =>
                {
                    var signals = new WaitHandle[] { _showEvent, _exitEvent };
                    while (true)
                    {
                        try
                        {
                            int signaled = WaitHandle.WaitAny(signals);
                            if (_exiting) break;
                            if (signaled == 0) _dispatcher.BeginInvoke(new Action(ShowPopupFromTray));
                            else if (signaled == 1) _dispatcher.BeginInvoke(new Action(ExitApplication));
                        }
                        catch { break; }
                    }
                });
                _showWaiter.IsBackground = true;
                _showWaiter.Name = "MarketDock.ShowSignal";
                _showWaiter.Start();
            }
            catch (Exception ex) { AppLog.Write("Show signal unavailable: " + ex.Message); }
        }

        private void OnStateChanged()
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(OnStateChanged));
                return;
            }
            _bar.RefreshFromState();
            _popup.RefreshFavorites();
            UpdateTrayChecks();
            if (_state.SaveFailed) _tray.ShowError("设置未能写入磁盘，重启后可能丢失。");
            AppLog.Write("StateChanged favorites=" + _state.SnapshotFavorites().Length +
                         " pinned=" + _state.SnapshotPinnedIds().Length);
        }

        private void OnBarOpenRequested(string id)
        {
            if (_popup.IsVisible)
            {
                if (!string.IsNullOrEmpty(id)) { _popup.ShowPanel(_bar, id); return; }
                _popup.HidePanel();
                return;
            }
            // A click on the band while the popup is open first deactivates (and hides) the
            // unpinned popup. Clicking a specific quote still reopens on that quote; clicking
            // the '自选' control itself is the intended close toggle.
            if (_popup.IsRecentlyHidden(350) && string.IsNullOrEmpty(id)) return;
            _popup.ShowPanel(_bar, id);
        }

        private void OnBarMoveRequested(string id, int targetIndex)
        {
            bool moved = _state.MovePinnedTo(id, targetIndex);
            if (moved) AppLog.Write("DragReorder " + id + " -> " + targetIndex);
        }

        private void ShowPopupFromTray()
        {
            if (_exiting) return;
            // Waking from the tray, Start-menu shortcut, a repeated launch, or the show signal
            // always restores the taskbar strip as well as opening the watchlist.
            if (!_state.State.ShowBand) _state.SetShowBand(true);
            var dockRefresh = _bar.RefreshDockNowAsync();
            if (_popup.IsVisible) { _popup.Activate(); return; }
            _popup.ShowPanel(_bar, null);
            AppLog.Write("Panel visible=" + _popup.IsVisible + " hotkey=" + _bar.Hotkey);
        }

        private async void OnRefreshRequested()
        {
            if (_manualRefreshing) return;
            _manualRefreshing = true;
            try { await _service.RefreshAllAsync(); }
            catch (Exception ex) { AppLog.Write("Manual refresh: " + ex.Message); }
            finally { _manualRefreshing = false; }
        }

        private void OnAutoStartRequested(bool enabled)
        {
            bool ok = AutoStartManager.SetEnabled(enabled);
            if (!ok)
            {
                _tray.ShowError("无法修改开机启动设置，请稍后再试。");
                UpdateTrayChecks();
                return;
            }
            _state.SetAutoStart(enabled);
            UpdateTrayChecks();
        }

        private void OnHelpRequested()
        {
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                string path = Path.Combine(dir, "使用说明.html");
                if (!File.Exists(path)) path = Path.Combine(dir, "README.md");
                if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                else _tray.ShowError("使用说明文件位于安装目录中。");
            }
            catch (Exception ex) { AppLog.Write("Help open failed: " + ex.Message); }
        }

        private void OnDiagnosticsRequested()
        {
            try
            {
                string report = _bar.BuildTaskbarDiagnostics();
                MessageBox.Show(report, "MarketDock · 任务栏适配检测",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AppLog.Write("Taskbar diagnostics failed: " + ex);
                _tray.ShowError("无法读取任务栏检测结果，请查看日志。");
            }
        }

        private void UpdateTrayChecks()
        {
            try { _tray.UpdateChecks(AutoStartManager.IsEnabled(),_state.State.Compact,_state.State.Floating,_bar.Hotkey); } catch { }
        }

        private void OnExitRequested()
        {
            ExitApplication();
        }

        private void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            AppLog.Write("Exit requested");
            try { if (_popup.IsLoaded) _popup.ForceClose(); } catch { }
            try { _bar.Close(); } catch { }
            try { _tray.Dispose(); } catch { }
            try { _service.Stop(); } catch { }
            try { _app.Shutdown(); } catch { }
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLog.Write("UI exception: " + e.Exception);
            e.Handled = true;
            try { _tray.ShowError("行情条刚刚遇到异常，已记录到日志。"); } catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _exiting = true;
            try { if (_showEvent != null) _showEvent.Set(); } catch { }
            try { if (_exitEvent != null) _exitEvent.Set(); } catch { }
            try { _service.Dispose(); } catch { }
            try { _tray.Dispose(); } catch { }
            try { if (_showEvent != null) _showEvent.Dispose(); } catch { }
            try { if (_exitEvent != null) _exitEvent.Dispose(); } catch { }
            AppLog.Write("Stopped");
        }
    }
}
