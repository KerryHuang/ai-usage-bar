using AiUsageBar.App;
using AiUsageBar.Core;
using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;
using AiUsageBar.Tests;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace AiUsageBar.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class WindowTests : IDisposable
{
    static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    readonly TempDir _dir = new();
    readonly MainViewModel _vm = new(TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t"));
    int _refreshes;
    ShellController? _shell;

    public void Dispose() => _dir.Dispose();

    ShellController Shell()
    {
        _vm.Update(new(
        [
            new(Provider.Antigravity, [new("Gemini Models 週額度", 100, new(2026, 12, 28, 0, 55, 22, TimeSpan.Zero), null, Now)], null),
            new(Provider.Codex, [new("週額度", 77, DateTimeOffset.FromUnixTimeSeconds(1798420040), null, Now)], null),
            new(Provider.Claude, [new("7 天", 7, DateTimeOffset.FromUnixTimeSeconds(1797948000), null, Now.AddMinutes(-3))], null),
        ],
        [
            new(Provider.Claude, [new("00-platform", 84.6), new("host-guard", 9.9), new("plugharbor", 1.6), new("其他", 3.9)], null),
        ], false), Now);
        _shell = new(_vm, new(_dir["settings.json"]), () => _refreshes++);
        _shell.ShowBar();
        Dispatcher.UIThread.RunJobs(); // 視窗依內容縮放後的尺寸要等版面跑完
        return _shell;
    }

    static void Click(ShellController s, Point at)
    {
        s.Bar.MouseDown(at, MouseButton.Left);
        s.Bar.MouseUp(at, MouseButton.Left);
    }

    static readonly Point Body = new(60, 20);

    [AvaloniaFact]
    public void 首次顯示時依實際大小貼齊右下角()
    {
        var s = Shell();
        var area = s.Bar.Screens.Primary!.WorkingArea;
        Assert.InRange(s.Bar.Bounds.Width, 250, 350);
        Assert.Equal(new PixelPoint(area.Right - (int)s.Bar.Bounds.Width - 16, area.Bottom - (int)s.Bar.Bounds.Height - 16), s.Bar.Position);
        s.Close();
    }

    [AvaloniaFact]
    public void 各家圖示都不同() =>
        Assert.Equal(4, Enum.GetValues<Provider>().Select(p => new BarCell(p, "", "", Avalonia.Media.Brushes.White, 1).Icon).Distinct().Count());

    [AvaloniaFact]
    public void 貼著右緣時多出_Copilot_仍完整可見並記住位置()
    {
        var s = Shell();
        var area = s.Bar.Screens.Primary!.WorkingArea;
        var x = area.Right - (int)Math.Ceiling(s.Bar.Bounds.Width);
        s.Close();
        new JsonStore<AppSettings>(_dir["settings.json"]).Save(new() { X = x, Y = 100 });
        s = Shell();
        Assert.Equal(new PixelPoint(x, 100), s.Bar.Position);

        AddCopilot();
        var expected = new PixelPoint(area.Right - (int)Math.Ceiling(s.Bar.Bounds.Width), 100);
        Assert.True(expected.X < x);
        Assert.Equal(expected, s.Bar.Position);
        Assert.Equal(expected.X, new JsonStore<AppSettings>(_dir["settings.json"]).Load()!.X);
        s.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)] // 拖過，有存檔位置
    public void 拖曳途中多出_Copilot_不會跳回原位(bool placed)
    {
        if (placed) new JsonStore<AppSettings>(_dir["settings.json"]).Save(new() { X = 300, Y = 300 });
        var s = Shell();
        s.Bar.MouseDown(Body, MouseButton.Left);
        s.Bar.MouseMove(Body + new Point(-200, -40));
        var dragged = s.Bar.Position;
        AddCopilot();
        Assert.Equal(dragged, s.Bar.Position);
        s.Bar.MouseUp(Body, MouseButton.Left);
        s.Close();
    }

    [AvaloniaFact]
    public void 刻意拖到部分在外的小條_變寬後不動()
    {
        var s = Shell();
        var x = s.Bar.Screens.Primary!.WorkingArea.Right - (int)(s.Bar.Bounds.Width * 0.52); // 變寬後露出不足一半
        s.Close();
        new JsonStore<AppSettings>(_dir["settings.json"]).Save(new() { X = x, Y = 100 });
        s = Shell();
        AddCopilot();
        Assert.Equal(new PixelPoint(x, 100), s.Bar.Position);
        s.Close();
    }

    void AddCopilot()
    {
        var quotas = _vm.Bar.Select(b => new ProviderState(b.Provider, [new("週額度", 50, Now.AddDays(2), null, Now)], null));
        _vm.Update(new([.. quotas, new(Provider.Copilot, [new("對話", 29.9, null, null, Now)], null)], null, false), Now);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void 點小條開關面板()
    {
        var s = Shell();
        Click(s, Body);
        Assert.True(s.Panel.IsVisible);
        Click(s, Body);
        Assert.False(s.Panel.IsVisible);
        s.Close();
    }

    [AvaloniaFact]
    public void 移動未滿四像素算點擊_超過算拖曳並記住位置()
    {
        var s = Shell();
        var start = s.Bar.Position;
        s.Bar.MouseDown(Body, MouseButton.Left);
        s.Bar.MouseMove(Body + new Vector(3, 0));
        s.Bar.MouseUp(Body + new Vector(3, 0), MouseButton.Left);
        Assert.Equal((true, start), (s.Panel.IsVisible, s.Bar.Position));
        s.HidePanel();

        s.Bar.MouseDown(Body, MouseButton.Left);
        s.Bar.MouseMove(Body + new Vector(-40, -30));
        s.Bar.MouseUp(Body, MouseButton.Left);
        Assert.False(s.Panel.IsVisible);
        Assert.Equal(new PixelPoint(start.X - 40, start.Y - 30), s.Bar.Position);
        var saved = new JsonStore<AppSettings>(_dir["settings.json"]).Load()!;
        Assert.Equal((s.Bar.Position.X, s.Bar.Position.Y), (saved.X, saved.Y));
        s.Close();
    }

    [AvaloniaFact]
    public void Esc_關閉面板()
    {
        var s = Shell();
        Click(s, Body);
        s.Panel.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(s.Panel.IsVisible);
        s.Close();
    }

    [AvaloniaFact]
    public void 更新按鈕只更新不開面板()
    {
        var s = Shell();
        Click(s, new(s.Bar.Bounds.Width - 16, s.Bar.Bounds.Height / 2));
        Assert.Equal((1, false), (_refreshes, s.Panel.IsVisible));
        s.Close();
    }

    [AvaloniaFact]
    public void 小條不進工作列且置頂不搶焦點()
    {
        var s = Shell();
        Assert.Equal((true, false, false), (s.Bar.Topmost, s.Bar.ShowInTaskbar, s.Bar.ShowActivated));
        s.Close();
    }

    [AvaloniaFact]
    public void 產生畫面截圖()
    {
        var s = Shell();
        Click(s, Body);
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "screens")).FullName;
        foreach (var (name, w) in new[] { ("bar", (Avalonia.Controls.Window)s.Bar), ("panel", s.Panel) })
        {
            using var frame = w.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        s.Close();
    }
}
