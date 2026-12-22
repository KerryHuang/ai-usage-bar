using AiUsageBar.Core;
using Avalonia;

namespace AiUsageBar.App;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var lockPath = Path.Combine(Path.GetDirectoryName(AppPaths.Default.Settings)!, "instance.lock");
        using var instance = SingleInstance.TryAcquire(lockPath);
        if (instance is null) return SingleInstance.NotifyExisting(lockPath) ? 0 : 1;
        App.Instance = instance;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new MacOSPlatformOptions { ShowInDock = false });
}
