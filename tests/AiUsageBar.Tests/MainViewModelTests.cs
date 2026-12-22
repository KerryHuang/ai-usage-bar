using AiUsageBar.App;
using AiUsageBar.Core;
using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;

namespace AiUsageBar.Tests;

public class MainViewModelTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    static readonly TimeZoneInfo Taipei = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(8), "t", "t");

    static QuotaWindow W(double pct, DateTimeOffset resets, double minutesAgo = 0, string name = "週額度") =>
        new(name, pct, resets, null, Now.AddMinutes(-minutesAgo));

    static MainViewModel Vm(IReadOnlyList<QuotaWindow> codex, string? error = null, IReadOnlyList<ProviderUsage>? projects = null)
    {
        var vm = new MainViewModel(Taipei);
        vm.Update(new([new(Provider.Antigravity, [], null), new(Provider.Codex, codex, error), new(Provider.Claude, [], null)], projects, false), Now);
        return vm;
    }

    static BarCell Bar(MainViewModel vm) => vm.Bar[1];
    static QuotaRow Row(MainViewModel vm) => vm.Quotas.First(r => r.Provider == "Codex");

    [Fact]
    public void 小條顯示百分比與本機時間()
    {
        var vm = Vm([W(76, DateTimeOffset.FromUnixTimeSeconds(1798420040))]);
        Assert.Equal(("76%", "12/28 09:07"), (Bar(vm).Percent, Bar(vm).Date));
        Assert.Equal([Provider.Antigravity, Provider.Codex, Provider.Claude], vm.Bar.Select(b => b.Provider));
    }

    [Theory]
    [InlineData(99.6, "99%")]
    [InlineData(100, "100%")]
    [InlineData(7.5, "8%")]
    public void 未滿不顯示成百分之百(double pct, string expected) => Assert.Equal(expected, Bar(Vm([W(pct, Now.AddDays(1))])).Percent);

    [Fact]
    public void 沒有讀數時不顯示零()
    {
        Assert.Equal(("--", "讀取中"), (Bar(Vm([])).Percent, Bar(Vm([])).Date));
        Assert.Equal(("--", "無資料"), (Bar(Vm([], "找不到 CLI")).Percent, Bar(Vm([], "找不到 CLI")).Date));
        Assert.Equal("找不到 CLI", Row(Vm([], "找不到 CLI")).Status);
    }

    [Fact]
    public void 已過重置時間顯示待更新()
    {
        var vm = Vm([W(90, Now)]);
        Assert.Equal(("--", "待更新"), (Bar(vm).Percent, Bar(vm).Date));
        Assert.Equal(("--", "待更新"), (Row(vm).Percent, Row(vm).Reset));
    }

    [Theory]
    [InlineData(5 * 24 * 60 + 30, "5 天後")]
    [InlineData(3 * 60 + 59, "3 小時後")]
    [InlineData(12.5, "12 分鐘後")]
    [InlineData(0.5, "1 分鐘後")]
    public void 面板顯示剩餘時間(double minutes, string expected) => Assert.Contains($"（{expected}）", Row(Vm([W(10, Now.AddMinutes(minutes))])).Reset);

    [Theory]
    [InlineData(0.5, "剛剛更新")]
    [InlineData(3.9, "3 分鐘前更新")]
    [InlineData(125, "2 小時前更新")]
    [InlineData(3000, "2 天前更新")]
    public void 面板顯示更新時間(double ago, string expected) => Assert.Equal(expected, Row(Vm([W(10, Now.AddDays(5), ago)])).Status);

    [Fact]
    public void 有舊讀數又失敗時兩者都顯示且變灰()
    {
        var vm = Vm([W(10, Now.AddDays(5), 3)], "查詢逾時");
        Assert.Equal("查詢逾時・3 分鐘前更新", Row(vm).Status);
        Assert.True(Bar(vm).Opacity < 1);
        Assert.Equal(1, Bar(Vm([W(10, Now.AddDays(5), 3)])).Opacity);
    }

    [Fact]
    public void 面板列出全部額度()
    {
        var rows = Vm([W(10, Now.AddDays(5)), W(20, Now.AddHours(2), name: "5 小時")]).Quotas.Where(r => r.Provider == "Codex");
        Assert.Equal(["週額度", "5 小時"], rows.Select(r => r.Name));
    }

    static MainViewModel WithCopilot(IReadOnlyList<QuotaWindow> copilot, string? error)
    {
        var vm = new MainViewModel(Taipei);
        vm.Update(new([new(Provider.Antigravity, [], null), new(Provider.Codex, [], null), new(Provider.Claude, [], null), new(Provider.Copilot, copilot, error)], null, false), Now);
        return vm;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("找不到 CLI")]
    public void 從未查到_Copilot_就不顯示(string? error)
    {
        var vm = WithCopilot([], error);
        Assert.Equal([Provider.Antigravity, Provider.Codex, Provider.Claude], vm.Bar.Select(b => b.Provider));
        Assert.DoesNotContain(vm.Quotas, r => r.Provider == "Copilot");
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("查詢逾時", 0.45)] // 查到過就保留，只變灰
    public void 查到過_Copilot_就排在最後並標明無重置日(string? error, double opacity)
    {
        var vm = WithCopilot([new("對話", 29.9, null, null, Now), new("程式補全", 0, null, null, Now)], error);
        var cell = vm.Bar[3];
        Assert.Equal((Provider.Copilot, "30%", "無重置日", opacity), (cell.Provider, cell.Percent, cell.Date, cell.Opacity));
        var rows = vm.Quotas.Where(r => r.Provider == "Copilot");
        Assert.Equal([("對話", "30%", "無重置日"), ("程式補全", "0%", "無重置日")], rows.Select(r => (r.Name, r.Percent, r.Reset)));
        Assert.DoesNotContain("Copilot", vm.Tabs);
    }

    [Fact]
    public void 專案分頁內容與估算說明()
    {
        Assert.Equal("統計中…", Vm([]).ProjectMessage);
        var vm = Vm([], projects:
        [
            new(Provider.Antigravity, [new("app", 100)], null), new(Provider.Codex, [], null),
            new(Provider.Claude, [new("00-platform", 84.56)], null),
        ]);
        Assert.Equal(["Claude", "Codex", "Antigravity"], vm.Tabs);
        Assert.Equal(("00-platform", "84.6%"), (vm.Projects[0].Name, vm.Projects[0].Percent));
        Assert.Equal("依 token 估算，不等於額度百分比", vm.ProjectNote);
        vm.SelectedTab = 1;
        Assert.Equal((0, "近 7 天沒有使用記錄"), (vm.Projects.Count, vm.ProjectMessage));
        vm.SelectedTab = 2;
        Assert.Equal(("app", "依步數估算"), (vm.Projects[0].Name, vm.ProjectNote));
    }

    [Fact]
    public void 專案統計失敗時顯示原因() =>
        Assert.Equal("找不到使用記錄", Vm([], projects: [new(Provider.Claude, [], "找不到使用記錄")]).ProjectMessage);
}
