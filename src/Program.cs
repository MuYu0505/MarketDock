using System;
using System.Globalization;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace MarketDock
{
    internal static class Program
    {
        private const string MutexName = "Local\\MarketDock.TaskbarTicker.5D8B1C2E";
        internal const string ShowEventName = "Local\\MarketDock.TaskbarTicker.Show.5D8B1C2E";
        internal const string ExitEventName = "Local\\MarketDock.TaskbarTicker.Exit.5D8B1C2E";

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && Array.IndexOf(args, "--exit") >= 0)
            {
                try
                {
                    using (var exitSignal = EventWaitHandle.OpenExisting(ExitEventName))
                        exitSignal.Set();
                }
                catch { }
                return 0;
            }
            bool autoStart = args != null && Array.IndexOf(args, "--autostart") >= 0;
            bool isNew;
            using (var mutex = new Mutex(true, MutexName, out isNew))
            {
                if (!isNew)
                {
                    if (autoStart) return 0;
                    try
                    {
                        using (var existing = EventWaitHandle.OpenExisting(ShowEventName))
                            existing.Set();
                    }
                    catch { }
                    return 0;
                }
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    var culture = CultureInfo.GetCultureInfo("zh-CN");
                    Thread.CurrentThread.CurrentCulture = culture;
                    Thread.CurrentThread.CurrentUICulture = culture;
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    var controller = new AppController(app, !autoStart);
                    app.Run();
                    controller.Dispose();
                }
                catch (Exception ex)
                {
                    AppLog.Write("FATAL: " + ex);
                    try { MessageBox.Show("行情条启动失败：" + ex.Message, "行情条", MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
                    return 1;
                }
                finally { GC.KeepAlive(mutex); }
            }
            return 0;
        }
    }
}
