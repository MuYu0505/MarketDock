using System;
using System.IO;
using System.Text;

namespace MarketDock
{
    public static class AppLog
    {
        private static readonly object Sync = new object();
        private static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarketDock", "logs");
        public static readonly string FilePath = Path.Combine(Dir, "marketdock.log");

        public static void Write(string message)
        {
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Dir);
                    var info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > 1500000)
                    {
                        try { File.Copy(FilePath, FilePath + ".old", true); } catch { }
                        File.WriteAllText(FilePath, "", Encoding.UTF8);
                    }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}
