using System.ComponentModel;
using AiUsageBar.Core;
using AiUsageBar.Core.Projects;
using AiUsageBar.Core.Quota;
using Avalonia.Media;

namespace AiUsageBar.App;

public sealed record BarCell(Provider Provider, string Percent, string Date, IBrush Color, double Opacity)
{
    public Geometry Icon => Icons.Of(Provider);
    public IBrush IconColor => Icons.ColorOf(Provider);
}

public sealed record QuotaRow(string Provider, string Name, string Percent, string Reset, string Status, IBrush Color, double Opacity);
public sealed record ProjectRow(string Name, string Percent, double BarWidth);

/// <summary>把 Core 的狀態轉成畫面文字；不持有計時器，每次 Update 整批重算。</summary>
public sealed class MainViewModel(TimeZoneInfo zone) : INotifyPropertyChanged
{
    const double ProjectBarMax = 130;
    const double Dimmed = 0.45;
    static readonly Provider[] TabOrder = [Provider.Claude, Provider.Codex, Provider.Antigravity];
    static readonly IBrush Normal = Brush.Parse("#E6E6E6"), Warning = Brush.Parse("#F2C14E"), Critical = Brush.Parse("#F0655B");

    UsageSnapshot _snapshot = new([], null, false);
    int _tab;

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<BarCell> Bar { get; private set; } = [];
    public IReadOnlyList<QuotaRow> Quotas { get; private set; } = [];
    public IReadOnlyList<string> Tabs { get; } = [.. TabOrder.Select(p => p.ToString())];
    public IReadOnlyList<ProjectRow> Projects { get; private set; } = [];
    public string ProjectMessage { get; private set; } = "";
    public string ProjectNote => TabOrder[_tab] == Provider.Antigravity ? "依步數估算" : "依 token 估算，不等於額度百分比";
    public bool Refreshing => _snapshot.Refreshing;

    public int SelectedTab
    {
        get => _tab;
        set
        {
            if (value < 0 || value == _tab) return;
            _tab = value;
            UpdateProjects();
            Notify();
        }
    }

    public void Update(UsageSnapshot snapshot, DateTimeOffset now)
    {
        _snapshot = snapshot;
        Bar = [.. snapshot.Quotas.Select(q => Cell(q, now))];
        Quotas = [.. snapshot.Quotas.SelectMany(q => Rows(q, now))];
        UpdateProjects();
        Notify();
    }

    BarCell Cell(ProviderState q, DateTimeOffset now)
    {
        var item = QuotaStatus.ToBarItem(q.Provider, q.Windows, q.Error, now);
        var date = item.ResetsAt is { } at ? Local(at) : item.AwaitingReset ? "待更新" : q.Error is null ? "讀取中" : "無資料";
        return new(q.Provider, PercentText(item.UsedPercent), date, ColorOf(item.Severity), item.Stale ? Dimmed : 1);
    }

    IEnumerable<QuotaRow> Rows(ProviderState q, DateTimeOffset now)
    {
        var provider = q.Provider.ToString();
        if (q.Windows.Count == 0) yield return new(provider, "", "--", "", q.Error ?? "讀取中", Normal, Dimmed);
        foreach (var w in q.Windows)
        {
            var expired = QuotaStatus.IsExpired(w, now);
            var item = QuotaStatus.ToBarItem(q.Provider, [w], q.Error, now);
            var updated = Ago(now - w.ReadAt);
            yield return new(provider, w.Name, PercentText(item.UsedPercent),
                expired ? "待更新" : w.ResetsAt is { } at ? $"{Local(at)} 重置（{Remaining(at - now)}）" : "",
                q.Error is null ? updated : $"{q.Error}・{updated}", ColorOf(item.Severity), item.Stale ? Dimmed : 1);
        }
    }

    void UpdateProjects()
    {
        var usage = _snapshot.Projects?.FirstOrDefault(p => p.Provider == TabOrder[_tab]);
        Projects = [.. (usage?.Projects ?? []).Select(p => new ProjectRow(p.Name, $"{p.Percent:0.0}%", p.Percent / 100 * ProjectBarMax))];
        ProjectMessage = Projects.Count > 0 ? "" : usage is null ? "統計中…" : usage.Error ?? "近 7 天沒有使用記錄";
    }

    void Notify() => PropertyChanged?.Invoke(this, new(null));

    string Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, zone).ToString("MM'/'dd HH':'mm");

    // 還沒用完就不顯示 100%
    static string PercentText(double? percent) => percent is not { } p ? "--"
        : p < 100 ? $"{Math.Min(99, Math.Round(p, MidpointRounding.AwayFromZero))}%" : "100%";

    static string Remaining(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays} 天後"
        : t.TotalHours >= 1 ? $"{(int)t.TotalHours} 小時後" : $"{Math.Max(1, (int)t.TotalMinutes)} 分鐘後";

    static string Ago(TimeSpan t) => t.TotalMinutes < 1 ? "剛剛更新"
        : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} 分鐘前更新"
        : t.TotalDays < 1 ? $"{(int)t.TotalHours} 小時前更新" : $"{(int)t.TotalDays} 天前更新";

    static IBrush ColorOf(Severity s) => s switch { Severity.Critical => Critical, Severity.Warning => Warning, _ => Normal };
}

/// <summary>自繪的簡單圖形，24×24 座標；不使用各家商標圖檔。</summary>
static class Icons
{
    static readonly Geometry Arch = Geometry.Parse("M3,21 C7,19 8,3 12,3 C16,3 17,19 21,21 C16,21 15,14 12,14 C9,14 8,21 3,21 Z");
    static readonly Geometry Prompt = Geometry.Parse("M12,1 L22,6.5 L22,17.5 L12,23 L2,17.5 L2,6.5 Z M12,3.6 L4.2,7.8 L4.2,16.2 L12,20.4 L19.8,16.2 L19.8,7.8 Z M8,8 L12.5,12 L8,16 L6.8,14.6 L9.7,12 L6.8,9.4 Z M12.5,14.5 L17,14.5 L17,16.3 L12.5,16.3 Z");
    static readonly Geometry Burst = Geometry.Parse("M11,1 L13,1 L12.8,9.2 L18.9,3.7 L20.3,5.1 L14.8,11.2 L23,11 L23,13 L14.8,12.8 L20.3,18.9 L18.9,20.3 L12.8,14.8 L13,23 L11,23 L11.2,14.8 L5.1,20.3 L3.7,18.9 L9.2,12.8 L1,13 L1,11 L9.2,11.2 L3.7,5.1 L5.1,3.7 L11.2,9.2 Z");
    static readonly IBrush Blue = Brush.Parse("#5B9DF5"), White = Brush.Parse("#E6E6E6"), Orange = Brush.Parse("#DE7A56");

    public static Geometry Of(Provider p) => p switch { Provider.Antigravity => Arch, Provider.Codex => Prompt, _ => Burst };
    public static IBrush ColorOf(Provider p) => p switch { Provider.Antigravity => Blue, Provider.Codex => White, _ => Orange };
}
