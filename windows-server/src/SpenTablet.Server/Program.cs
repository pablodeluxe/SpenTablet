using SpenTablet.Server.Input;

namespace SpenTablet.Server;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        // DPI awareness for correct monitor coordinates
        try { NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); } catch { }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
