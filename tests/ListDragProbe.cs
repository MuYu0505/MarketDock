using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using MarketDock;

/// <summary>
/// Verifies dragging any watchlist row reorders the pinned taskbar order. Uses a temporary
/// state folder and the real MarketPopupWindow layout; the user's favorites are untouched.
/// </summary>
internal static class ListDragProbe
{
    private static StateStore _state;
    private static MarketPopupWindow _popup;
    private static int _exitCode = 1;

    [STAThread]
    private static int Main()
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "MarketDock-listdrag-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            _state = new StateStore(dataDir);
            var service = new QuoteService(_state);
            _popup = new MarketPopupWindow(_state, service);
            _state.Changed += () => { _popup.RefreshFavorites(); };
            _popup.ShowPanel(null, null);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                try { RunChecks(); }
                catch (Exception ex) { Console.Error.WriteLine("LIST DRAG PROBE FAIL: " + ex); }
                finally
                {
                    try { _popup.ForceClose(); } catch { }
                    try { service.Dispose(); } catch { }
                    app.Shutdown();
                }
            };
            timer.Start();
            app.Run();
        }
        catch (Exception ex) { Console.Error.WriteLine("LIST DRAG PROBE FAIL: " + ex); }
        finally { try { Directory.Delete(dataDir, true); } catch { } }
        return _exitCode;
    }

    private static void RunChecks()
    {
        var initialFavorites = _state.SnapshotFavorites();
        var initial = _state.SnapshotPinnedIds();
        if (initial.Length < 2) throw new Exception("not enough pinned rows");
        string a = initial[0], b = initial[1];
        string middleUnpinned = initialFavorites[1].Id;
        IDictionary rows = (IDictionary)GetField(_popup, "_rows");
        FrameworkElement rowB = (FrameworkElement)rows[b];
        double centerB = rowB.TranslatePoint(new Point(0, rowB.ActualHeight / 2.0), _popup).Y;
        SetField(_popup, "_listDragActive", true);
        SetField(_popup, "_listDragId", a);
        SetField(_popup, "_listDragOriginalRowIndex", 0);
        SetField(_popup, "_listDragOriginalPinnedIndex", 0);
        Invoke(_popup, "UpdateListDragPreview", centerB + 2.0);
        var favoritesRight = _state.SnapshotFavorites();
        var afterRight = _state.SnapshotPinnedIds();
        Check(favoritesRight[0].Id == middleUnpinned && favoritesRight[2].Id == a,
            "dragged row actually moves in the visible watchlist: " + string.Join(",", Array.ConvertAll(favoritesRight, f => f.Name)));
        Check(afterRight[0] == b && afterRight[1] == a, "row drag down swaps first two taskbar items: " + string.Join(",", afterRight));
        Invoke(_popup, "CompleteListDrag");
        Check(!(bool)GetField(_popup, "_listDragActive"), "row drag state cleared after release");

        _popup.RefreshFavorites();
        rows = (IDictionary)GetField(_popup, "_rows");
        FrameworkElement rowMiddle = (FrameworkElement)rows[middleUnpinned];
        double centerMiddle = rowMiddle.TranslatePoint(new Point(0, rowMiddle.ActualHeight / 2.0), _popup).Y;
        SetField(_popup, "_listDragActive", true);
        SetField(_popup, "_listDragId", a);
        SetField(_popup, "_listDragOriginalRowIndex", 2);
        SetField(_popup, "_listDragOriginalPinnedIndex", 1);
        Invoke(_popup, "UpdateListDragPreview", centerMiddle - 2.0);
        var favoritesRestored = _state.SnapshotFavorites();
        var afterLeft = _state.SnapshotPinnedIds();
        Check(favoritesRestored[0].Id == a && favoritesRestored[1].Id == middleUnpinned && favoritesRestored[2].Id == b,
            "row drag up restores the visible watchlist order");
        Check(afterLeft[0] == a && afterLeft[1] == b, "row drag up restores the taskbar order: " + string.Join(",", afterLeft));
        Invoke(_popup, "CompleteListDrag");
        Check(!(bool)GetField(_popup, "_listDragActive"), "row drag state cleared after restore");
        Console.WriteLine("LIST DRAG PROBE PASS: dragging a row swaps the actual taskbar order and restores it.");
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
}
