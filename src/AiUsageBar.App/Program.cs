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
        if (OperatingSystem.IsMacOS()) MacDisplay.WaitUntilActive();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        // 畫面很小且幾乎不動，不值得為它載入顯示卡驅動
        .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
        .With(new MacOSPlatformOptions { ShowInDock = false });
}
