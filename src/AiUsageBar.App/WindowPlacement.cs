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
            if (workAreas.Sum(a => Overlap(a, new(p, size))) * 2 >= (long)size.Width * size.Height) return p;
        }
        var main = workAreas[0];
        return new(main.Right - size.Width - Margin, main.Bottom - size.Height - Margin);
    }

    /// <summary>原本完整可見、變寬後才超出時，左移到放得下；使用者自己拖到部分在外的不動。</summary>
    public static PixelPoint AfterResize(PixelPoint position, PixelSize before, PixelSize after, IReadOnlyList<PixelRect> workAreas)
    {
        bool Visible(PixelSize s) => workAreas.Sum(a => Overlap(a, new(position, s))) >= (long)s.Width * s.Height;
        if (before.Width == 0 || !Visible(before) || Visible(after)) return position;
        var area = workAreas.MaxBy(a => Overlap(a, new(position, before)));
        return position.WithX(Math.Max(area.X, Math.Min(position.X, area.Right - after.Width)));
    }

    static long Overlap(PixelRect a, PixelRect b) => a.Intersect(b) is { Width: > 0, Height: > 0 } i ? (long)i.Width * i.Height : 0;

    /// <summary>面板優先放在小條上方，放不下改放下方；都放不下時寧可蓋住小條，也不超出工作區。</summary>
    public static PixelPoint PanelPosition(PixelRect bar, PixelSize panel, PixelRect workArea)
    {
        var above = bar.Y - panel.Height - PanelGap;
        return new(
            Math.Max(workArea.X, Math.Min(bar.X, workArea.Right - panel.Width)),
            above >= workArea.Y ? above : Math.Max(workArea.Y, Math.Min(bar.Bottom + PanelGap, workArea.Bottom - panel.Height)));
    }
}
