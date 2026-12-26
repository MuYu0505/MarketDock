using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MarketDock;

// Optional network and rendering smoke test. Never reads the installed state.
internal static class LiveProbe
{
    private static string _root=AppDomain.CurrentDomain.BaseDirectory;
    private static void Save(Window w,string name)
    {
        w.UpdateLayout();
        var content=(FrameworkElement)w.Content;
        var bmp=new RenderTargetBitmap((int)w.Width,(int)w.Height,96,96,PixelFormats.Pbgra32);
        bmp.Render(content);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(Path.Combine(_root,name+".png"))) encoder.Save(stream);
    }

    [STAThread]
    private static int Main()
    {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var data=Path.Combine(Path.GetTempPath(),"md-live-"+Guid.NewGuid().ToString("N"));
        int status=1;
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        var state=new StateStore(data);
        // Public examples for the README use the two built-in swaps and common equities/ETFs.
        foreach (var f in state.SnapshotFavorites().Where(f=>f.Source!=Catalog.SrcOkx)) state.RemoveFavorite(f.Id);
        foreach (string symbol in new[]{"NVDA","AAPL","QQQ","SPY"})
            state.AddFavorite(Catalog.FindEntry("yahoo:"+symbol).Item);
        state.TogglePinned("yahoo:NVDA");
        state.TogglePinned("yahoo:SPY");
        var service=new QuoteService(state);
        var popup=new MarketPopupWindow(state,service) { Hotkey="Ctrl + Alt + M", ShowActivated=false };
        var bar=new TickerBarWindow(state,service.GetQuote,service.GetItemError);
        state.Changed+=()=>{bar.RefreshFromState();popup.RefreshFavorites();};
        bar.RefreshFromState();
        service.Start();
        var ticks=0;
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(500) };
        timer.Tick+=async (s,e)=>{
            ticks++;
            if (ticks<36 && state.SnapshotFavorites().Any(f=>service.Bars(f.Id).Length<2 || service.GetQuote(f.Id)==null)) return;
            timer.Stop();
            try
            {
                foreach(var f in state.SnapshotFavorites())
                {
                    var q=service.GetQuote(f.Id);
                    Console.WriteLine(f.Id+" / "+service.Bars(f.Id).Length+" bars / "+
                        (q==null?"no data":Fmt.TimeLocal(q.QuoteTimeUtc))+" "+service.GetItemError(f.Id));
                }
                popup.ShowPanel(null);
                popup.RefreshHealthUi();
                Save(popup,"panel");
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var expand=popup.GetType().GetMethod("Expand",flags);
                string first=state.SnapshotFavorites()[0].Id;
                expand.Invoke(popup,new object[]{first,false});
                Save(popup,"detail");
                expand.Invoke(popup,new object[]{first,true});
                Save(popup,"alerts");
                expand.Invoke(popup,new object[]{first,true});
                Palette.SetLight(true);
                state.SetDisplay(true,false,false);
                popup.GetType().GetMethod("UpdateHeader",flags).Invoke(popup,null);
                Save(popup,"light");
                Palette.SetLight(false);
                state.SetDisplay(false,false,false);
                popup.GetType().GetMethod("UpdateHeader",flags).Invoke(popup,null);
                var layout=bar.GetType().GetMethod("ApplyLayout",flags);
                var metrics=new TaskbarMetrics { Usable=true,AvailableWidth=900,Height=40,BandMaxRight=1050,TaskbarTop=800 };
                layout.Invoke(bar,new object[]{metrics,true});
                Save(bar,"strip");
                metrics.AvailableWidth=580;
                layout.Invoke(bar,new object[]{metrics,true});
                Save(bar,"compact");
                metrics.IsWindows11=true;
                metrics.Mode="left";
                metrics.Height=48;
                metrics.LeftGapWidth=380;
                layout.Invoke(bar,new object[]{metrics,true});
                Save(bar,"win11");
                popup.HidePanel();
                bar.Close();
                state.AddFavorite(Catalog.FindEntry("yahoo:MU").Item);
                state.AddFavorite(Catalog.FindEntry("gold:XAU").Item);
                await service.RefreshAllAsync();
                foreach(var f in state.SnapshotFavorites().Skip(6))
                    Console.WriteLine(f.Id+" / "+service.Bars(f.Id).Length+" bars / "+service.GetItemError(f.Id));
                popup.ShowPanel(null);
                popup.RefreshHealthUi();
                Save(popup,"mixed");
                status=service.Bars(first).Length>=2 && service.GetQuote(first)!=null ? 0:1;
            }
            catch(Exception ex) { Console.WriteLine(ex); }
            finally { service.Dispose(); popup.ForceClose(); app.Shutdown(); }
        };
        timer.Start();
        app.Run();
        if (Directory.Exists(data)) Directory.Delete(data,true);
        return status;
    }
}
