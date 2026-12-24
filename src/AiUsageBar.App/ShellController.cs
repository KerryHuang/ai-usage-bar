using AiUsageBar.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace AiUsageBar.App;

/// <summary>使用者設定；CliPaths 可指定 agy、codex、copilot 的完整路徑。</summary>
public sealed class AppSettings
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public Dictionary<string, string> CliPaths { get; set; } = [];
}

/// <summary>管理小條與面板的顯示、位置與互動。</summary>
public sealed class ShellController
{
    // 點小條時面板會先因失去焦點而關閉；這段時間內的點擊視為「關閉」，不再打開
    static readonly TimeSpan JustClosed = TimeSpan.FromMilliseconds(300);

    readonly JsonStore<AppSettings> _store;
    readonly AppSettings _settings;
    long _closedAt;
    bool _suppressOpen;

    public ShellController(MainViewModel model, JsonStore<AppSettings> store, Action refresh)
    {
        (_store, _settings) = (store, store.Load() ?? new());
        Bar = new() { DataContext = model };
        Panel = new() { DataContext = model };

        Bar.RefreshRequested += refresh;
        Bar.Pressed += () => _suppressOpen = _closedAt != 0 && TimeProvider.System.GetElapsedTime(_closedAt) < JustClosed;
        Bar.Clicked += TogglePanel;
        Bar.Moved += SavePosition;
        Bar.Screens.Changed += (_, _) => PlaceBar();
        Panel.Deactivated += (_, _) =>
        {
            if (!Panel.IsVisible) return;
            HidePanel();
            _closedAt = TimeProvider.System.GetTimestamp();
        };
        Panel.KeyDown += (_, e) => { if (e.Key == Key.Escape) HidePanel(); };
        // 首次顯示與改變縮放比例時，尺寸較晚才確定。要等這次版面結束才移動：
        // macOS 在尺寸變更途中改位置，視窗會變成 0×0
        Panel.SizeChanged += (_, _) => Dispatcher.UIThread.Post(PlacePanel);
        Bar.SizeChanged += (_, e) => Dispatcher.UIThread.Post(() => FitBar(e.PreviousSize));
    }

    public BarWindow Bar { get; }
    public PanelWindow Panel { get; }

    /// <summary>使用者正在看面板或拖曳小條。</summary>
    public bool IsBusy => Panel.IsVisible || Bar.IsDragging;

    public void ShowBar()
    {
        Bar.Show();
        PlaceBar();
    }

    public void HideBar()
    {
        HidePanel();
        Bar.Hide();
    }

    public void HidePanel() => Panel.Hide();

    public void Close()
    {
        Panel.Close();
        Bar.Close();
    }

    void TogglePanel()
    {
        if (Panel.IsVisible || _suppressOpen)
        {
            HidePanel();
            return;
        }
        Panel.Show();
        PlacePanel();
        Panel.Activate();
    }

    void PlaceBar()
    {
        if (WorkAreas() is { Count: > 0 } areas)
            Bar.Position = WindowPlacement.Restore(_settings is { X: { } x, Y: { } y } ? new(x, y) : null, SizeOf(Bar), areas);
    }

    // 多一家時小條會變寬；存下移動後的位置，下次才不會又放回超出畫面的地方
    void FitBar(Size before)
    {
        // 首次取得尺寸要定位；沒拖過的一直靠右下角。其餘以目前位置為準，拖曳中或刻意拖到畫面外的才不會跳回去
        if (before.Width == 0 || (_settings.X is null && !Bar.IsDragging))
        {
            PlaceBar();
            return;
        }
        if (WorkAreas() is not { Count: > 0 } areas) return;
        var fitted = WindowPlacement.AfterResize(Bar.Position, PixelSize.FromSize(before, Bar.DesktopScaling), SizeOf(Bar), areas);
        if (fitted == Bar.Position) return;
        Bar.Position = fitted;
        SavePosition();
    }

    void PlacePanel()
    {
        if (!Panel.IsVisible || (Bar.Screens.ScreenFromWindow(Bar) ?? Bar.Screens.Primary) is not { } screen) return;
        Panel.Position = WindowPlacement.PanelPosition(new(Bar.Position, SizeOf(Bar)), SizeOf(Panel), screen.WorkingArea);
    }

    void SavePosition()
    {
        (_settings.X, _settings.Y) = (Bar.Position.X, Bar.Position.Y);
        _store.Save(_settings);
    }

    List<PixelRect> WorkAreas() => [.. Bar.Screens.All.OrderByDescending(s => s.IsPrimary).Select(s => s.WorkingArea)];

    // 位置與工作區在 Windows 是像素、在 macOS 是點，DesktopScaling 才是對應的比例
    static PixelSize SizeOf(Window w) => PixelSize.FromSize(w.Bounds.Size, w.DesktopScaling);
}
