using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using MarketDock;

internal static class HealthProbe
{
    private sealed class Feed : HttpMessageHandler
    {
        public int Mode;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            bool eth=request.RequestUri.Query.Contains("ETH");
            if (Mode==2 || (eth && Mode==1)) throw new TaskCanceledException("timeout");
            var dt=DateTimeOffset.UtcNow.AddSeconds(Mode==3?-300:0);
            string json="{\"code\":\"0\",\"data\":[{\"last\":\"101.5\",\"open24h\":\"100\",\"ts\":\""+
                dt.ToUnixTimeMilliseconds()+"\"}]}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(json) });
        }
    }

    private static void Assert(bool ok,string title)
    {
        if (!ok) throw new Exception(title);
        Console.WriteLine("PASS "+title);
    }
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Get<T>(object o,string key) { return (T)o.GetType().GetField(key,Flags).GetValue(o); }
    private static void Call(object o,string key,params object[] parameters) { o.GetType().GetMethod(key,Flags).Invoke(o,parameters); }

    [STAThread]
    public static int Main()
    {
        var dir=Path.Combine(Path.GetTempPath(),"md-health-"+Guid.NewGuid().ToString("N"));
        try
        {
            var store=new StateStore(dir);
            foreach (var f in store.SnapshotFavorites().Skip(2)) store.RemoveFavorite(f.Id);
            store.TogglePinned(store.SnapshotFavorites()[1].Id);
            var original=store.SnapshotPinnedIds();
            var legacy=store.State;
            legacy.Version=1;
            File.WriteAllText(store.StatePath,Json.Stringify(legacy));
            store=new StateStore(dir);
            Assert(store.SnapshotPinnedIds().SequenceEqual(original) && store.SnapshotFavorites().Length==2,"v1 migration");
            var feed=new Feed();
            var service=new QuoteService(store,feed);
            service.RefreshAllAsync().GetAwaiter().GetResult();
            string id=original[0], eth=original[1];
            Quote q=service.GetQuote(id);
            Assert(q!=null && Math.Abs(q.ChangePct-1.5)<0.000001 && service.GetItemError(id)==null,"24h change");
            var success=service.LastSuccessUtc;
            var old=service.GetQuote(eth);
            feed.Mode=1;
            service.RefreshAllAsync().GetAwaiter().GetResult();
            Assert(!service.SnapshotHealth().First(h=>h.Source=="okx").Succeeded && success==service.LastSuccessUtc,
                "partial failure cannot advance health clock");
            Assert(service.GetItemError(eth)!=null && service.GetQuote(eth)==old && service.GetItemError(id)==null,
                "per-symbol timeout retains last good price");
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            var popup=new MarketPopupWindow(store,service);
            popup.ShowPanel(null);
            store.Changed+=popup.RefreshFavorites;
            Func<string> status=()=>Get<TextBlock>(popup,"_statusText").Text;
            Assert(status().Contains("1 项异常"),"partial status in rendered panel");
            feed.Mode=2;
            service.RefreshAllAsync().GetAwaiter().GetResult();
            popup.RefreshHealthUi();
            Assert(status().Contains("行情异常"),"all feeds down immediately after last success");
            feed.Mode=3;
            service.RefreshAllAsync().GetAwaiter().GetResult();
            Assert(service.GetQuote(eth)==old && service.GetItemError(eth)!=null,"reject older quote");
            feed.Mode=0;
            service.RefreshAllAsync().GetAwaiter().GetResult();
            popup.RefreshHealthUi();
            Assert(status().Contains("已连接") && service.GetItemError(eth)==null,"recovery");
            Assert(QuoteHealth.Problem(q,null,q.ReceivedAtUtc.AddSeconds(13))!=null,"stale receipt");
            var now=DateTime.UtcNow;
            var delayed=new Quote { Id=id,Source="okx",ReceivedAtUtc=now,QuoteTimeUtc=now.AddMinutes(-10),Price=102 };
            Assert(!QuoteHealth.CanAlert(delayed,null,now),"old exchange timestamps suppress alerts");
            var closed=new Quote { Source="yahoo",MarketState="已收盘", QuoteTimeUtc=now.AddDays(-2),ReceivedAtUtc=now,Price=102 };
            Assert(!QuoteHealth.CanAlert(closed,null,now) && QuoteHealth.Problem(closed,null,now)==null,"regular close exempt from delay and alerting");
            Call(popup,"Expand",id,true);
            var editor=Get<InstrumentDetail>(popup,"_detail");
            var fields=Get<TextBox[]>(editor,"_inputs");
            fields[0].Text="101"; fields[1].Text="102"; fields[2].Text="1.2"; fields[3].Text="3";
            Get<TextBox>(editor,"_group").Text="测试";
            Call(editor,"Save");
            Assert(store.SnapshotFavorites()[0].Alerts==null,"reject reversed limits");
            fields[1].Text="95";
            Call(editor,"Save");
            var saved=new StateStore(dir).SnapshotFavorites()[0];
            Assert(saved.Alerts.Rise==1.2 && saved.Group=="测试","persist group and rules from editor");
            Assert(store.CheckAlert(q,"error",now)==null && store.CheckAlert(delayed,null,now)==null,"block failed, stale notifications");
            Assert(store.CheckAlert(q,null,now)!=null && store.CheckAlert(q,null,now)==null,"rising thresholds fire once");
            var second=new StateStore(dir);
            Assert(second.CheckAlert(q,null,now)==null,"no duplicate after restart");
            q.Price=92; q.ChangePct=-8;
            Assert(second.CheckAlert(q,null,now)!=null && second.SnapshotFavorites()[0].Alerts==null,"remaining falling conditions fire independently");
            Call(popup,"SetFilter","group:测试","测试");
            Assert(Get<StackPanel>(popup,"_watchPanel").Children.Count==1,"group filter");
            Call(popup,"SetFilter","alerts","提醒");
            Assert(Get<StackPanel>(popup,"_watchPanel").Children.Count==1,"alert filter");
            Call(popup,"SetFilter","all","全部");
            Get<TextBox>(popup,"_searchBox").Text="MU";
            Assert(Get<StackPanel>(popup,"_searchPanel").Children.Count>0,"stock search");
            Get<TextBox>(popup,"_searchBox").Text="";
            Call(popup,"OpenInstrument",eth);
            Assert(Get<string>(popup,"_detailId")==eth && !Get<bool>(popup,"_editing"),"pin opens chart");
            Call(popup,"CloseDetail");
            popup.RecordAlert("Test rule");
            Assert(Get<ActionBorder>(popup,"_recent").Visibility==Visibility.Visible,"recent notification history");
            var button=Get<ActionBorder>(popup,"_theme");
            button.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,1,System.Windows.Input.MouseButton.Left) { RoutedEvent=UIElement.MouseLeftButtonDownEvent });
            button.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,2,System.Windows.Input.MouseButton.Left) { RoutedEvent=UIElement.MouseLeftButtonUpEvent });
            Assert(new StateStore(dir).State.LightTheme,"theme persistence");
            popup.ForceClose();
            var bar=new TickerBarWindow(store,service.GetQuote,service.GetItemError);
            bar.RefreshFromState();
            var metrics=new TaskbarMetrics();
            Call(bar,"ApplyLayout",metrics,true);
            Assert(bar.IsVisible && bar.IsFloating,"no taskbar gap falls back to visible floating strip");
            metrics.Usable=true; metrics.AvailableWidth=1300; metrics.TaskbarTop=650; metrics.BandMaxRight=1310; metrics.Height=78;
            Call(bar,"ApplyLayout",metrics,true);
            Assert(bar.IsVisible && !bar.IsFloating,"docks again when free");
            bar.GetType().GetField("_metrics",Flags).SetValue(bar,metrics);
            metrics.Mode="left"; metrics.IsWindows11=true; metrics.WindowsName="Windows 11";
            metrics.TaskbarFound=true; metrics.LeftGapWidth=460; metrics.LeftBoundary=460;
            Call(bar,"ApplyLayout",metrics,true);
            var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(bar);
            Assert(Get<bool>(bar,"_leftDock") && (bar.Left+bar.Width)*dpi.DpiScaleX<=metrics.LeftBoundary,
                "simulated Win11 compact strip stays inside left gap");
            Assert(bar.BuildTaskbarDiagnostics().Contains("当前模式：任务栏左侧行情区") &&
                   bar.BuildTaskbarDiagnostics().Contains("当前显示 2 条"),"Win11 diagnostics match visible quotes");
            metrics.Mode="floating"; metrics.AvailableWidth=0;
            Call(bar,"ApplyLayout",metrics,false);
            Assert(bar.IsVisible && bar.IsFloating,"Win11 no-gap fallback");
            store.SetDisplay(false,true,true);
            bar.RefreshFromState();
            Assert(bar.IsFloating && Get<bool>(bar,"_compact") && new StateStore(dir).State.Floating,"manual compact and floating modes");
            bar.Close();
            service.Dispose();
            var candles=QuoteService.ParseOkxBars("{\"code\":\"0\",\"data\":[[\"1700000060000\",\"4\",\"5\",\"3\",\"5\"],[\"1700000000000\",\"3\",\"4\",\"2\",\"2\"],[\"1700000120000\",\"2\",\"1\",\"3\",\"2\"]]}");
            Assert(candles.Length==2 && candles[0].Close==2,"sorted OHLC and invalid bar dropped");
            app.Shutdown();
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir,true); }
    }
}
