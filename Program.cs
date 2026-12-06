namespace NoxScreenFilter;

static class Program
{
    public const string ShowEventName = @"Local\NoxScreenFilter.Show";

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\NoxScreenFilter.Running", out bool firstCopy);
        if (!firstCopy)
        {
            // Already running: ask that copy to open its window, then leave.
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            return;
        }

        ApplicationConfiguration.Initialize();
#pragma warning disable WFO5001
        Application.SetColorMode(SystemColorMode.Dark); // a bright window would defeat the purpose
#pragma warning restore WFO5001
        bool startInTray = args.Any(a => a.Equals("/tray", StringComparison.OrdinalIgnoreCase));
        Application.Run(new FilterApp(startInTray));
    }
}
