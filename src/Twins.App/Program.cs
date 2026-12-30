using System.Windows;
using Twins.App.Shell;

namespace Twins.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, "Local\\TwinsPlayground_SingleInstance", out bool first);
        if (!first)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.WriteCrash("AppDomain", e.ExceptionObject as Exception);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.WriteCrash("Dispatcher", e.Exception);
            e.Handled = true;
        };

        try
        {
            using var host = new Host(app);
            app.Run();
        }
        catch (Exception ex)
        {
            Log.WriteCrash("Startup", ex);
            MessageBox.Show($"둥이 놀이터를 켜지 못했어요.\n\n{ex.Message}\n\n기록: {Log.CrashLogPath}", "둥이 놀이터");
        }
    }
}
