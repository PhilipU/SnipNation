using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using SnipNation.Core;

namespace SnipNation.Windows;

internal sealed class CaptureSession(DesktopSnapshot snapshot, Dispatcher dispatcher) : IDisposable
{
    private readonly CaptureSelection _selection = new(snapshot.Bounds, snapshot.Windows.Select(window => window.Bounds).ToArray());
    private readonly List<CaptureOverlay> _overlays = [];
    private readonly TaskCompletionSource<PixelRect?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _controlLookup = new();
    private readonly Dictionary<nint, PixelRect[]> _components = [];
    private IReadOnlyList<DesktopWindow> _windows = snapshot.Windows;
    private CaptureOverlay? _pressedOverlay;
    private DispatcherTimer? _clickTimer;
    private PixelRect? _pressedTarget;
    private PixelRect? _pendingClick;
    private bool _secondClick;
    private bool _readingComponents;

    internal PixelRect? Highlight => _selection.Highlight;

    internal Task<PixelRect?> Show()
    {
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        foreach (var frame in snapshot.Frames)
        {
            var overlay = new CaptureOverlay(frame);
            _overlays.Add(overlay);
            overlay.PreviewMouseMove += PointerMoved;
            overlay.PreviewMouseLeftButtonDown += PointerPressed;
            overlay.PreviewMouseLeftButtonUp += PointerReleased;
            overlay.PreviewMouseRightButtonDown += (_, e) =>
            {
                Cancel();
                e.Handled = true;
            };
            overlay.LostMouseCapture += PointerCaptureLost;
            overlay.PreviewKeyDown += KeyPressed;
            overlay.PreviewKeyUp += ModifierChanged;
            overlay.Closed += OverlayClosed;
            overlay.Show();
        }

        var cursor = NativeMethods.CursorPosition();
        RefreshSelection(cursor);
        (_overlays.Find(overlay => overlay.MonitorBounds.Contains(cursor)) ?? _overlays[0]).Activate();
        if (snapshot.PendingWindows is { } pendingWindows)
            _ = ReadWindowsAsync(pendingWindows);
        return _result.Task;
    }

    internal void Cancel()
    {
        Finish(null);
        ReleasePointer();
    }

    private void Finish(PixelRect? bounds)
    {
        _clickTimer?.Stop();
        _pendingClick = null;
        if (_result.TrySetResult(bounds))
            _controlLookup.Cancel();
    }

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        Cancel();
        _controlLookup.Dispose();
        foreach (var overlay in _overlays.ToArray())
            overlay.Close();
    }

    private void PointerMoved(object sender, MouseEventArgs e) => RefreshSelection(NativeMethods.CursorPosition());

    private void RefreshSelection(PixelPoint cursor)
    {
        if (_result.Task.IsCompleted)
            return;

        _selection.Move(cursor, ComponentAt(cursor));
        Repaint(cursor);
    }

    private async Task ReadWindowsAsync(Task<IReadOnlyList<DesktopWindow>> pending)
    {
        try
        {
            var windows = await pending;
            if (_result.Task.IsCompleted)
                return;

            _windows = windows;
            _selection.SetWindows(windows.Select(window => window.Bounds).ToArray());
            if (_pressedOverlay is null)
                RefreshSelection(NativeMethods.CursorPosition());
        }
        catch (Exception error) when (error is InvalidOperationException or OverflowException)
        {
            Trace.TraceWarning("Find capture windows: {0}", error.Message);
        }
    }

    private PixelRect? ComponentAt(PixelPoint cursor)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
            _windows.FirstOrDefault(window => window.Bounds.Contains(cursor)) is not { Handle: not 0 } window)
            return null;

        if (_components.TryGetValue(window.Handle, out var components))
        {
            foreach (var component in components)
                if (component.Contains(cursor))
                    return component;
        }
        else if (!_readingComponents && _pressedOverlay is null && !_result.Task.IsCompleted)
            _ = ReadComponentsAsync(window);

        return null;
    }

    private async Task ReadComponentsAsync(DesktopWindow window)
    {
        _readingComponents = true;
        _components[window.Handle] = await WindowComponents.ReadAsync(window, _controlLookup.Token);
        _readingComponents = false;
        if (!_result.Task.IsCompleted && _pressedOverlay is null)
            RefreshSelection(NativeMethods.CursorPosition());
    }

    private void PointerPressed(object sender, MouseButtonEventArgs e)
    {
        if (_pressedOverlay is not null || _result.Task.IsCompleted)
            return;

        if (_pendingClick is { } pending && e.ClickCount < 2)
        {
            Finish(pending);
            e.Handled = true;
            return;
        }

        var overlay = (CaptureOverlay)sender;
        if (overlay.CaptureMouse())
        {
            _secondClick = _pendingClick is not null;
            _clickTimer?.Stop();
            _pendingClick = null;
            _pressedOverlay = overlay;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(overlay);
            var threshold = (int)Math.Ceiling(SystemParameters.MinimumHorizontalDragDistance * dpi.DpiScaleX);
            var cursor = NativeMethods.CursorPosition();
            _selection.Press(cursor, Math.Max(3, threshold), ComponentAt(cursor));
            _pressedTarget = _selection.Highlight;
            Repaint(cursor);
        }
        e.Handled = true;
    }

    private void PointerReleased(object sender, MouseButtonEventArgs e)
    {
        if (_result.Task.IsCompleted)
            return;

        var point = NativeMethods.CursorPosition();
        var (region, clicked) = _selection.Release(point);
        ReleasePointer();
        if (region is { } bounds)
            Finish(bounds);
        else if (clicked && _secondClick)
            Finish(snapshot.Bounds);
        else if (clicked && snapshot.Frames.FirstOrDefault(frame => frame.Bounds.Contains(point)) is { } frame)
        {
            _pendingClick = _pressedTarget ?? frame.Bounds;
            _clickTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(NativeMethods.GetDoubleClickTime()),
                DispatcherPriority.Input, (_, _) => Finish(_pendingClick), dispatcher);
            _clickTimer.Start();
        }
        RefreshSelection(point);
        e.Handled = true;
    }

    private void ReleasePointer()
    {
        var pressed = _pressedOverlay;
        _pressedOverlay = null;
        pressed?.ReleaseMouseCapture();
    }

    private void PointerCaptureLost(object sender, MouseEventArgs e)
    {
        if (_pressedOverlay != sender)
            return;

        _pressedOverlay = null;
        _selection.CancelPress();
        RefreshSelection(NativeMethods.CursorPosition());
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Cancel();
                e.Handled = true;
                break;
            case Key.Enter:
                RefreshSelection(NativeMethods.CursorPosition());
                if (_selection.Confirm() is { } bounds)
                    Finish(bounds);
                e.Handled = true;
                break;
            default:
                ModifierChanged(sender, e);
                break;
        }
    }

    private void ModifierChanged(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift)
            RefreshSelection(NativeMethods.CursorPosition());
    }

    private void OverlayClosed(object? sender, EventArgs e)
    {
        _overlays.Remove((CaptureOverlay)sender!);
        Cancel();
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e) => dispatcher.BeginInvoke(Cancel);

    private void Repaint(PixelPoint cursor)
    {
        foreach (var overlay in _overlays)
            overlay.DrawSelection(_selection.Highlight, cursor);
    }
}
