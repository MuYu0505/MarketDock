using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using MarketDock;

/// <summary>
/// Exercises the window-level drag preview and commit logic against a real TickerBarWindow
/// layout, without touching the user's state directory. Run with a -Dev build in dist/.
/// </summary>
internal static class DragLogicProbe
{
    private static TickerBarWindow _bar;
    private static IList _shown;
    private static IDictionary _chips;
    private static readonly List<KeyValuePair<string, int>> Fired = new List<KeyValuePair<string, int>>();
    private static int _exitCode = 1;

    [STAThread]
    private static int Main()
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "MarketDock-drag-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var state = new StateStore(dataDir);
            _bar = new TickerBarWindow(state, id => null);
            _bar.MoveRequested += (id, index) => Fired.Add(new KeyValuePair<string, int>(id, index));
            _bar.RefreshFromState();
            _bar.Show();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1900) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                try { RunChecks(); }
                catch (Exception ex) { Console.Error.WriteLine("DRAG PROBE FAIL: " + ex); }
                finally { app.Shutdown(); }
            };
            timer.Start();
            app.Run();
        }
        catch (Exception ex) { Console.Error.WriteLine("DRAG PROBE FAIL: " + ex); }
        finally { try { Directory.Delete(dataDir, true); } catch { } }
        return _exitCode;
    }

    private static void RunChecks()
    {
        _shown = (IList)GetField(_bar, "_shownIds");
        _chips = (IDictionary)GetField(_bar, "_chips");
        if (_chips.Count < 2 || _shown.Count < 2) throw new Exception("not enough visible chips (visible=" + _shown.Count + ")");
        string a = (string)_shown[0];
        string b = (string)_shown[1];
        FrameworkElement chipA = (FrameworkElement)_chips[a];
        FrameworkElement chipB = (FrameworkElement)_chips[b];
        Point centerB = chipB.TranslatePoint(new Point(chipB.ActualWidth / 2.0, 0), _bar);

        // Simulate the live-preview phase of dragging the first chip past the second center.
        SetField(_bar, "_dragActive", true);
        SetField(_bar, "_dragId", a);
        SetField(_bar, "_dragOriginalIndex", 0);
        Invoke(_bar, "MoveDragPreview", centerB.X + 6.0);
        Check(_shown[0].Equals(b) && _shown[1].Equals(a), "preview right swap: " + string.Join(",", ToStrings(_shown)));
        Invoke(_bar, "CompleteActiveDrag");
        Check(Fired.Count == 1 && Fired[0].Key == a && Fired[0].Value == 1, "commit event for right swap");
        Check(!(bool)GetField(_bar, "_dragActive"), "drag state cleared after release");

        // Now drag the same chip back left across the center of the first chip.
        _bar.UpdateLayout(); // real input is delivered across frames, so WPF arranges the preview first
        Point centerB2 = chipB.TranslatePoint(new Point(chipB.ActualWidth / 2.0, 0), _bar);
        SetField(_bar, "_dragActive", true);
        SetField(_bar, "_dragId", a);
        SetField(_bar, "_dragOriginalIndex", 1);
        Invoke(_bar, "MoveDragPreview", centerB2.X - 6.0);
        Check(_shown[0].Equals(a) && _shown[1].Equals(b), "preview left restores: " + string.Join(",", ToStrings(_shown)));
        Invoke(_bar, "CompleteActiveDrag");
        Check(Fired.Count == 2 && Fired[1].Key == a && Fired[1].Value == 0, "commit event for left restore");

        Console.WriteLine("DRAG LOGIC PROBE PASS: live preview reordered " + a + " <-> " + b + " and back; MoveRequested targets 1 then 0.");
        _exitCode = 0;
    }

    private static object GetField(object target, string name)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new Exception("field not found: " + name);
        return f.GetValue(target);
    }

    private static void SetField(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new Exception("field not found: " + name);
        f.SetValue(target, value);
    }

    private static void Invoke(object target, string name, params object[] args)
    {
        var m = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (m == null) throw new Exception("method not found: " + name);
        m.Invoke(target, args);
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("  ok: " + label);
    }

    private static string[] ToStrings(IList list)
    {
        var arr = new string[list.Count];
        for (int i = 0; i < list.Count; i++) arr[i] = Convert.ToString(list[i]);
        return arr;
    }
}
