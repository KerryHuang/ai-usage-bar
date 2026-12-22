using AiUsageBar.App;
using Avalonia;

namespace AiUsageBar.Tests;

public sealed class ShellTests : IDisposable
{
    readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    static readonly PixelRect Main = new(0, 0, 1920, 1040), Left = new(-1280, 0, 1280, 984);
    static readonly PixelSize Size = new(300, 60);
    static readonly PixelPoint Corner = new(1920 - 300 - 16, 1040 - 60 - 16);

    [Fact]
    public void 首次啟動放在主螢幕右下角() => Assert.Equal(Corner, WindowPlacement.Restore(null, Size, [Main, Left]));

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(-1000, 50, true)]   // 左側螢幕
    [InlineData(-150, 50, true)]    // 橫跨兩個螢幕
    [InlineData(1770, 100, true)]   // 剛好露出一半
    [InlineData(1771, 100, false)]
    [InlineData(5000, 100, false)]
    public void 露出不足一半就移回右下角(int x, int y, bool keep) =>
        Assert.Equal(keep ? new PixelPoint(x, y) : Corner, WindowPlacement.Restore(new(x, y), Size, [Main, Left]));

    [Fact]
    public void 螢幕拔除後移回主螢幕() => Assert.Equal(Corner, WindowPlacement.Restore(new(-1000, 50), Size, [Main]));

    [Theory]
    [InlineData(1600, 300, 1520)]   // 原本剛好貼右緣（寬 320）：左移到放得下
    [InlineData(1500, 300, 1500)]   // 變寬後仍放得下
    [InlineData(1700, 300, 1700)]   // 使用者自己拖到部分在外：不動
    [InlineData(-320, 50, -320)]    // 變寬後跨到相鄰螢幕，仍完整可見
    public void 變寬才超出右緣時左移(int x, int y, int expected) =>
        Assert.Equal(new PixelPoint(expected, y), WindowPlacement.AfterResize(new(x, y), new(320, 60), new(400, 60), [Main, Left]));

    [Fact]
    public void 首次取得尺寸時不動() =>
        Assert.Equal(new PixelPoint(1900, 300), WindowPlacement.AfterResize(new(1900, 300), default, new(400, 60), [Main]));

    [Fact]
    public void 面板優先在上方_放不下改到下方_左右不超出()
    {
        PixelSize panel = new(400, 500);
        Assert.Equal(new PixelPoint(800, 900 - 500 - 8), WindowPlacement.PanelPosition(new(new(800, 900), Size), panel, Main));
        Assert.Equal(new PixelPoint(800, 10 + 60 + 8), WindowPlacement.PanelPosition(new(new(800, 10), Size), panel, Main));
        Assert.Equal(1920 - 400, WindowPlacement.PanelPosition(new(new(1700, 900), Size), panel, Main).X);
        Assert.Equal(0, WindowPlacement.PanelPosition(new(new(-50, 900), Size), panel, Main).X);
        Assert.Equal(Main.Bottom - 600, WindowPlacement.PanelPosition(new(new(800, 500), Size), new(400, 600), Main).Y); // 上下都放不下：不超出螢幕
    }

    [Fact]
    public async Task 第二個執行個體會通知第一個()
    {
        var shown = new TaskCompletionSource();
        var path = _dir["lock"];
        using (var first = SingleInstance.TryAcquire(path))
        {
            Assert.NotNull(first);
            first.Activated += () => shown.TrySetResult();
            Assert.Null(SingleInstance.TryAcquire(path));
            Assert.True(SingleInstance.NotifyExisting(path));
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        using var next = SingleInstance.TryAcquire(path);
        Assert.NotNull(next);
    }

    sealed class MemoryStore : IStartupStore
    {
        public string? Value;
        public string? Read() => Value;
        public void Write(string content) => Value = content;
        public void Delete() => Value = null;
    }

    [Fact]
    public void 開機啟動_Windows()
    {
        var store = new MemoryStore();
        var s = new StartupRegistration(store, @"C:\a b\AiUsageBar.exe", macOS: false);
        Assert.False(s.IsEnabled);
        s.Set(true);
        Assert.Equal("\"C:\\a b\\AiUsageBar.exe\"", store.Value);
        Assert.True(s.IsEnabled);
        Assert.False(new StartupRegistration(store, @"C:\moved.exe", false).IsEnabled);
        s.Set(false);
        Assert.Null(store.Value);
    }

    [Fact]
    public void 開機啟動_macOS()
    {
        var store = new MemoryStore();
        new StartupRegistration(store, "/Applications/A&B.app/Contents/MacOS/AiUsageBar", macOS: true).Set(true);
        var plist = System.Xml.Linq.XDocument.Parse(store.Value!);
        Assert.Equal(["local.ai-usage-bar", "/Applications/A&B.app/Contents/MacOS/AiUsageBar"], plist.Descendants("string").Select(e => e.Value));
        Assert.Single(plist.Descendants("true"));
    }
}
