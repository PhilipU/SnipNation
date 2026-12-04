namespace SnipNation.Core;

public sealed class CaptureSelection(PixelRect desktop, IReadOnlyList<PixelRect> windowsInZOrder)
{
    private IReadOnlyList<PixelRect> _windows = windowsInZOrder;
    private PixelPoint? _anchor;
    private int _dragThreshold;
    private bool _dragging;
    private PixelRect? _window;
    private PixelRect? _region;

    public PixelRect? Highlight => _region ?? (_dragging ? null : _window);

    public void SetWindows(IReadOnlyList<PixelRect> windows) => _windows = windows;

    public void Move(PixelPoint point, PixelRect? component = null)
    {
        if (_anchor is { } anchor && (_dragging || ReachedDragThreshold(anchor, point)))
        {
            _dragging = true;
            var bounds = PixelRect.FromCorners(anchor, point).Intersect(desktop);
            _region = bounds.IsEmpty ? null : bounds;
            return;
        }

        _window = component?.Intersect(desktop);
        if (_window is { IsEmpty: false })
            return;

        _window = null;
        foreach (var window in _windows)
        {
            if (window.Contains(point))
            {
                _window = window.Intersect(desktop);
                break;
            }
        }
    }

    public void Press(PixelPoint point, int dragThreshold, PixelRect? component = null)
    {
        _anchor = point;
        _dragThreshold = dragThreshold;
        Move(point, component);
    }

    public (PixelRect? Region, bool Clicked) Release(PixelPoint point)
    {
        if (_anchor is null)
            return default;

        Move(point);
        var result = (_region, !_dragging);
        CancelPress();
        return result;
    }

    public void CancelPress()
    {
        _region = null;
        _anchor = null;
        _dragging = false;
    }

    public PixelRect? Confirm() => _anchor is null && Highlight is { IsEmpty: false } bounds ? bounds : null;

    private bool ReachedDragThreshold(PixelPoint anchor, PixelPoint point) =>
        Math.Abs(point.X - anchor.X) >= _dragThreshold || Math.Abs(point.Y - anchor.Y) >= _dragThreshold;
}
