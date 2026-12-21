using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using MarketDock;

/// <summary>
/// Runs the real Win11 taskbar detector and TickerBarWindow layout against the current
/// desktop, using a temporary state folder. Verifies that every pinned quote can be shown
/// in the left compact zone when the Win11 taskbar leaves the Widgets/weather tile free,
/// and that the bar never overlaps the detected taskbar buttons/tray.
/// </summary>
internal static class TaskbarDetectionProbe
{
    private static StateStore _state;
    private static TickerBarWindow _bar;
    private static int _exitCode = 1;

    [STAThread]
    private static int Main()
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "MarketDock-taskbar-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            _state = new StateStore(dataDir);
            _bar = new TickerBarWindow(_state, id => null);
            _bar.RefreshFromState();
            _bar.Show();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2300) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                try { RunChecks(); }
                catch (Exception ex) { Console.Error.WriteLine("TASKBAR DETECTION PROBE FAIL: " + ex); }
                finally
                {
                    try { _bar.Close(); } catch { }
                    app.Shutdown();
                }
            };
            timer.Start();
            app.Run();
        }
        catch (Exception ex) { Console.Error.WriteLine("TASKBAR DETECTION PROBE FAIL: " + ex); }
        finally { try { Directory.Delete(dataDir, true); } catch { } }
        return _exitCode;
    }

    private static void RunChecks()
    {
        TaskbarMetrics m = TaskbarGeometry.Measure();
        Console.WriteLine("Detected: OS=" + m.WindowsName + " build=" + m.WindowsBuild + " mode=" + m.Mode +
                          " usable=" + m.Usable + " leftBoundary=" + m.LeftBoundary + " leftGap=" + m.LeftGapWidth +
                          " appRight=" + m.AppButtonsRight + " trayLeft=" + m.TrayLeft +
                          " rightAvailable=" + m.AvailableWidth + " apps=" + m.AppButtonCount);
        Check(m.TaskbarFound, "bottom taskbar found");
        if (!m.IsWindows11)
        {
            Console.WriteLine("TASKBAR DETECTION PROBE SKIP: requires Windows 11 (build 22000+).");
            _exitCode = 0;
            return;
        }
        Check(m.Usable, "Win11 taskbar is always usable (dock, compact-left, or floating fallback)");
        Check(m.Mode == "left" || m.Mode == "docked" || m.Mode == "floating", "a Win11 placement mode was selected");
        Check(_bar.IsVisible, "ticker window is visible");

        var shown = (IList)GetField(_bar, "_shownIds");
        string[] pinned = _state.SnapshotPinnedIds();
        Check(shown.Count >= 0 && shown.Count <= pinned.Length, "shown quote count is within pinned count");

        if (m.Mode == "left")
        {
            Check(_bar.Left >= m.TaskbarLeft, "left-compact bar starts inside the taskbar's left free stretch");
            Check(_bar.Left + _bar.Width <= m.LeftBoundary + 0.5,
                "left-compact bar ends before the first taskbar control (barRight=" + (_bar.Left + _bar.Width) +
                ", boundary=" + m.LeftBoundary + ")");
            int leftAvailable = m.LeftGapWidth - (2 * TaskbarGeometry.CompactLeftMargin);
            double minAllFour = 10 + 52 + (pinned.Length * 84);
            if (leftAvailable >= minAllFour && pinned.Length > 0)
                Check(shown.Count == pinned.Length, "all " + pinned.Length + " pinned quotes fit without overflow");
        }
        else if (m.Mode == "docked")
        {
            Check(_bar.Left >= m.AppButtonsRight, "right-docked bar starts after the last taskbar app button");
            Check(_bar.Left + _bar.Width <= m.TrayLeft, "right-docked bar ends before the system tray");
        }
        else
        {
            Check(_bar.Top + _bar.Height <= m.TaskbarTop - TaskbarGeometry.FloatingGap + 0.5,
                "floating fallback sits above the taskbar instead of covering taskbar controls");
        }

        string report = _bar.BuildTaskbarDiagnostics();
        Console.WriteLine("----- 任务栏适配检测 -----");
        Console.WriteLine(report);
        Console.WriteLine("--------------------------");
        Check(report.Contains("系统版本：Windows 11"), "diagnostic report identifies Windows 11");
        Check(report.Contains("当前模式：" + m.ModeLabel), "diagnostic report shows the selected placement mode");
        Check(report.Contains("当前显示 " + shown.Count + " 条"), "diagnostic report shows the visible quote count");
        Check(report.Contains("诊断日志："), "diagnostic report includes log location");
        _exitCode = 0;
    }

    private static object GetField(object target, string name)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new Exception("field not found: " + name);
        return f.GetValue(target);
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("  ok: " + label);
    }
}
