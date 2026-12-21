namespace MarketDock
{
    internal static class RuntimeConfig
    {
        // Development builds allow the UI test driver to enumerate the tool windows.
        // Release builds keep the band and popup out of the taskbar and Alt+Tab.
        public static bool ShowInTaskbar
        {
            get
            {
#if MARKETDOCK_DEV
                return true;
#else
                return false;
#endif
            }
        }
    }
}
