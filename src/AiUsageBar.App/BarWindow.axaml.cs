using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AiUsageBar.App;

/// <summary>懸浮小條：拖曳移動，點一下通知開關面板。</summary>
public partial class BarWindow : Window
{
    const int DragThreshold = 4;

    PixelPoint _pointerStart, _windowStart;
    bool _pressed, _dragging;

    public BarWindow()
    {
        InitializeComponent();
        RefreshButton.Click += (_, _) => RefreshRequested?.Invoke();
    }

    public bool IsDragging => _pressed && _dragging;

    public event Action? Pressed;
    public event Action? Clicked;
    public event Action? Moved;
    public event Action? RefreshRequested;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        (_pressed, _dragging) = (true, false);
        (_pointerStart, _windowStart) = (this.PointToScreen(e.GetPosition(this)), Position);
        e.Pointer.Capture(this);
        Pressed?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_pressed) return;
        var delta = this.PointToScreen(e.GetPosition(this)) - _pointerStart;
        if (!_dragging && Math.Abs(delta.X) < DragThreshold && Math.Abs(delta.Y) < DragThreshold) return;
        _dragging = true;
        Position = _windowStart + delta;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);
        if (_dragging) Moved?.Invoke();
        else Clicked?.Invoke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_pressed && _dragging) Moved?.Invoke();
        _pressed = false;
    }
}
