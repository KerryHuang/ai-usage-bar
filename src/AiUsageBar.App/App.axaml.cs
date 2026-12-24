using AiUsageBar.Core;
using AiUsageBar.Core.Cli;
using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;
using AiUsageBar.Core.Update;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;

namespace AiUsageBar.App;

public partial class App : Application
{
    /// <summary>由 Program 設定；測試環境沒有。</summary>
    internal static SingleInstance? Instance { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var (paths, time, runner) = (AppPaths.Default, TimeProvider.System, new CliRunner());
        var settings = new JsonStore<AppSettings>(paths.Settings);
        var locator = CliLocator.CreateDefault(settings.Load()?.CliPaths ?? [], paths.Home);
        var claude = new ClaudeQuotaSource(paths.ClaudeQuota, time);
        var projects = new ProjectUsageService(
            [new AntigravityUsageScanner(paths.AntigravityDatabase), new CodexUsageScanner(paths.CodexLogs), new ClaudeUsageScanner(paths.ClaudeLogs)],
            new(paths.ProjectMap));
        var scanned = false;
        IReadOnlyList<ProviderUsage> ScanProjects(DateTimeOffset now)
        {
            var usage = projects.Refresh(now);
            // 首次要讀完 7 天的記錄，會留下大量暫存；之後只讀新增內容，不必再做
            if (!scanned) GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive);
            scanned = true;
            return usage;
        }
        var monitor = new UsageMonitor(
            [new AntigravityQuotaSource(locator, runner, time), new CodexQuotaSource(locator, runner, time), claude, new CopilotQuotaSource(locator, runner, time)],
            ScanProjects, new(paths.QuotaCache), time);

        var model = new MainViewModel(TimeZoneInfo.Local);
        void Render() => model.Update(monitor.Current, time.GetUtcNow());
        void Refresh() => _ = monitor.RefreshAsync();
        Render();
        var shell = new ShellController(model, settings, Refresh);
        monitor.Changed += _ => Dispatcher.UIThread.Post(Render);
        if (Instance is not null) Instance.Activated += () => Dispatcher.UIThread.Post(shell.ShowBar);

        SetTray(shell, StartupRegistration.CreateDefault(paths.Home), Refresh, desktop);
        var (update, hidden) = StartUpdates(shell, paths, time, desktop);
        desktop.Exit += (_, _) =>
        {
            if (update is not null) Task.Run(async () => await update.DisposeAsync()).Wait(TimeSpan.FromSeconds(1));
            // 給子程序一點時間收掉；查詢都可取消，不會久等
            Task.Run(async () => await monitor.DisposeAsync()).Wait(TimeSpan.FromSeconds(3));
            claude.Dispose();
        };
        if (!hidden) shell.ShowBar();
        monitor.Start();
    }

    static (UpdateLoop? Loop, bool Hidden) StartUpdates(ShellController shell, AppPaths paths, TimeProvider time, IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (UpdateInstaller.ForCurrentInstall(AppContext.BaseDirectory) is not { } installer) return (null, false);
        var updater = new Updater(new HttpClient(), paths.Update, AppVersion, installer.Suffix, time);
        updater.Clean();
        var loop = new UpdateLoop(updater.DownloadAsync, () => Dispatcher.UIThread.Invoke(() => shell.IsBusy), file =>
        {
            // Windows 由安裝程式關閉小條；macOS 的替換腳本在等這個程式結束
            if (updater.MarkAttempt(Dispatcher.UIThread.Invoke(() => !shell.Bar.IsVisible)) && installer.Start(file) && OperatingSystem.IsMacOS()) Dispatcher.UIThread.Post(() => desktop.Shutdown());
        }, time);
        loop.Start();
        return (loop, updater.TakeHidden());
    }

    static Version AppVersion => typeof(App).Assembly.GetName().Version!;

    void SetTray(ShellController shell, StartupRegistration startup, Action refresh, IClassicDesktopStyleApplicationLifetime desktop)
    {
        void Toggle()
        {
            if (shell.Bar.IsVisible) shell.HideBar();
            else shell.ShowBar();
        }

        NativeMenuItem Item(string header, Action action)
        {
            var item = new NativeMenuItem(header);
            item.Click += (_, _) => action();
            return item;
        }

        var startupItem = new NativeMenuItem("開機時啟動") { ToggleType = MenuItemToggleType.CheckBox, IsChecked = startup.IsEnabled };
        startupItem.Click += (_, _) =>
        {
            try { startup.Set(!startup.IsEnabled); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            startupItem.IsChecked = startup.IsEnabled; // 以實際寫入結果為準
        };

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AiUsageBar/Assets/app.png"))),
            ToolTipText = "AI 用量",
            Menu = new NativeMenu
            {
                Items =
                {
                    new NativeMenuItem($"AI 用量 {AppVersion.ToString(3)}") { IsEnabled = false }, new NativeMenuItemSeparator(),
                    Item("顯示／隱藏小條", Toggle), Item("立即更新", refresh), startupItem,
                    new NativeMenuItemSeparator(), Item("結束", () => desktop.Shutdown()),
                },
            },
        };
        tray.Clicked += (_, _) => Toggle();
        TrayIcon.SetIcons(this, [tray]);
    }
}
