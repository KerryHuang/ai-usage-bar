using System.Runtime.InteropServices;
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
        // 子程序可能對整個程序群組送 SIGHUP；桌面程式沒有終端機，不該因此結束
        using var hangup = OperatingSystem.IsMacOS() ? PosixSignalRegistration.Create(PosixSignal.SIGHUP, c => c.Cancel = true) : null;
        if (OperatingSystem.IsMacOS()) MacDisplay.WaitUntilActive();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        // 畫面很小且幾乎不動，不值得為它載入顯示卡驅動
        .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
        // Avalonia 內建的 app delegate 啟動時一定會搶走前景；它的功能（開檔、Dock 選單等）這裡都用不到
        .With(new MacOSPlatformOptions { ShowInDock = false, DisableAvaloniaAppDelegate = true });
}
