using System.Runtime.InteropServices;

namespace AiUsageBar.App;

/// <summary>
/// macOS 螢幕休眠時沒有作用中的顯示器，Avalonia 啟動會直接拋錯（CVDisplayLink -6661）。
/// 開機自動啟動可能遇到這種情況，所以等螢幕亮起再開始；查詢本身失敗就不等。
/// </summary>
static partial class MacDisplay
{
    public static void WaitUntilActive()
    {
        while (CGGetActiveDisplayList(0, 0, out var count) == 0 && count == 0) Thread.Sleep(2000);
    }

    [LibraryImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static partial int CGGetActiveDisplayList(uint max, nint displays, out uint count);
}
