using Avalonia;

namespace AiUsageBar.App;

/// <summary>視窗位置計算；單位都是螢幕像素，第一個工作區是主螢幕。</summary>
public static class WindowPlacement
{
    const int Margin = 16;
    const int PanelGap = 8;

    /// <summary>沿用上次位置；露出不足一半（例如螢幕已拔除）就回主螢幕右下角。</summary>
    public static PixelPoint Restore(PixelPoint? saved, PixelSize size, IReadOnlyList<PixelRect> workAreas)
    {
        if (saved is { } p)
        {
            var rect = new PixelRect(p, size);
            var visible = workAreas.Sum(a => a.Intersect(rect) is { Width: > 0, Height: > 0 } i ? (long)i.Width * i.Height : 0);
            if (visible * 2 >= (long)size.Width * size.Height) return p;
        }
        var main = workAreas[0];
        return new(main.Right - size.Width - Margin, main.Bottom - size.Height - Margin);
    }

    /// <summary>面板優先放在小條上方，放不下改放下方；都放不下時寧可蓋住小條，也不超出工作區。</summary>
    public static PixelPoint PanelPosition(PixelRect bar, PixelSize panel, PixelRect workArea)
    {
        var above = bar.Y - panel.Height - PanelGap;
        return new(
            Math.Max(workArea.X, Math.Min(bar.X, workArea.Right - panel.Width)),
            above >= workArea.Y ? above : Math.Max(workArea.Y, Math.Min(bar.Bottom + PanelGap, workArea.Bottom - panel.Height)));
    }
}
