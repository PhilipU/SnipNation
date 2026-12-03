using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Windows;
using Screen = System.Windows.Forms.Screen;

namespace SnipNation.Gallery;

public partial class GalleryWindow : Window
{
    internal const int HistoryLimit = 36;
    private const int LeftButtonUp = 0x0202;
    private readonly ObservableCollection<GalleryItem> _items = [];
    private readonly NativeMethods.HookCallback _mouse;
    private readonly string _runningVersion;
    private readonly ContextMenu _screenshotMenu;
    private readonly ContextMenu _settingsMenu;
    private readonly DispatcherTimer _dismiss = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(16) };
    private nint _mouseHook;
    private int _insideButtonUp;
    private int _outsideButtonUp;
    private bool _dismissOnOutsideClick;
    private bool _updateReady;
    private bool _closing;

    public ScaleTransform ThumbnailScale { get; } = new();

    public GalleryWindow() : this(UpdateService.BuildVersion)
    {
    }

    internal GalleryWindow(string runningVersion)
    {
        _runningVersion = runningVersion;
        _mouse = TrackOutsideClick;
        _dismiss.Tick += DismissAfterRelease;
        InitializeComponent();
        _screenshotMenu = PreviewList.ContextMenu;
        _settingsMenu = (ContextMenu)FindResource("GallerySettingsMenu");
        PreviewList.ItemsSource = _items;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                _dragItem = null;
                StopWatchingOutsideClicks();
            }
        };
        Closed += (_, _) => StopWatchingOutsideClicks();
        SetUpdateState(UpdateState.Unavailable);
    }

    internal event Action? CaptureRequested;
    internal event Action? OpenImageRequested;
    internal event Action? SettingsRequested;
    internal event Action? UpdateCheckRequested;
    internal event Action? UpdateRestartRequested;
    internal event Action<CaptureFile>? EditRequested;
    internal event Action<CaptureFile>? CopyRequested;
    internal nint PreviousForeground { get; private set; }
    internal nint Handle => new WindowInteropHelper(this).Handle;

    internal void Present(bool activate, nint previousForeground, bool fromTrayClick = false)
    {
        if (previousForeground != Handle)
            PreviousForeground = previousForeground;
        ShowActivated = activate;

        if (!IsVisible)
            Show();
        if (fromTrayClick)
        {
            CancelDismissal();
            _insideButtonUp = LeftButtonUp;
        }
        if (_mouseHook == 0)
            WatchOutsideClicks();
        ScrollToNewest();
        if (activate)
            Activate();
    }

    internal void CloseForExit()
    {
        _closing = true;
        Close();
    }

    internal void ClearPreviews()
    {
        _items.Clear();
        SetCaptureTotal(0);
        ShowStatus(null);
    }

    internal void SetHistory(int total, IReadOnlyList<CaptureFile> recent)
    {
        SetCaptureTotal(total);
        for (var index = _items.Count - 1; index >= 0; index--)
            if (!recent.Contains(_items[index].Capture))
                _items.RemoveAt(index);
    }

    internal bool HasCapture(CaptureFile capture) => _items.Any(item => item.Capture == capture);

    private void SetCaptureTotal(int total) => CaptureTotal.Text = total == 1 ? "1 screenshot" :
        FormattableString.Invariant($"{total:N0} screenshots");

    internal void AddOrUpdate(CaptureFile capture, ImageSource? preview, bool replace = true)
    {
        var item = new GalleryItem(capture, preview);
        var index = 0;
        while (index < _items.Count && string.CompareOrdinal(_items[index].Capture.Id, capture.Id) < 0)
            index++;
        if (index < _items.Count && _items[index].Capture.Id == capture.Id)
        {
            if (replace)
                _items[index] = item;
            return;
        }
        if (index == 0 && _items.Count == HistoryLimit)
            return;

        var newest = index == _items.Count;
        _items.Insert(index, item);
        if (_items.Count > HistoryLimit)
            _items.RemoveAt(0);
        if (newest && IsVisible)
            ScrollToNewest();
    }

    private void ScrollToNewest()
    {
        if (_items.Count > 0)
            PreviewList.ScrollIntoView(_items[^1]);
    }

    internal void SetUpdateState(UpdateState state, string? availableVersion = null)
    {
        var version = availableVersion is null ? _runningVersion : $"{_runningVersion} → {availableVersion}";
        var status = state switch
        {
            UpdateState.Checking => "Checking for updates…",
            UpdateState.Downloading => "Downloading update…",
            UpdateState.UpToDate => "Up to date",
            UpdateState.Available => "Update ready",
            UpdateState.Blocked => "Automatic updates blocked",
            UpdateState.Failed when availableVersion is not null => "Could not download update",
            UpdateState.Failed => "Could not check for updates",
            _ => "Updates unavailable"
        };
        UpdateStatus.Text = $"{version}\n{status}";
        _updateReady = state == UpdateState.Available;
        var (action, icon) = state switch
        {
            UpdateState.Available => ("Restart to update", "apply"),
            UpdateState.Blocked => (status, "warning"),
            _ => ("Check for updates", "refresh")
        };
        CheckUpdatesButton.Content = SvgIconExtension.GetIcon(icon);
        CheckUpdatesButton.ToolTip = action;
        AutomationProperties.SetName(CheckUpdatesButton, action);
        CheckUpdatesButton.IsEnabled = state is not (UpdateState.Checking or UpdateState.Downloading or
            UpdateState.Unavailable or UpdateState.Blocked);
    }

    internal void ShowStatus(string? status)
    {
        StatusText.Text = status;
        StatusText.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void WatchOutsideClicks()
    {
        const int lowLevelMouse = 14;
        _mouseHook = NativeMethods.SetWindowsHookEx(lowLevelMouse, _mouse, NativeMethods.GetModuleHandle(null), 0);
        if (_mouseHook == 0)
            Trace.TraceWarning("Watch gallery clicks: {0}", new Win32Exception(Marshal.GetLastWin32Error()).Message);
    }

    private void StopWatchingOutsideClicks()
    {
        if (_mouseHook != 0)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }
        _insideButtonUp = 0;
        _outsideButtonUp = 0;
        CancelDismissal();
    }

    private nint TrackOutsideClick(int code, nint message, nint data)
    {
        if (code >= 0 && !IsDragging)
        {
            var input = (int)message;
            switch (input)
            {
                case 0x0201: // WM_LBUTTONDOWN
                case 0x0204: // WM_RBUTTONDOWN
                case 0x0207: // WM_MBUTTONDOWN
                case 0x020B: // WM_XBUTTONDOWN
                    var outside = IsOutside(data);
                    _insideButtonUp = outside ? 0 : input + 1;
                    _outsideButtonUp = outside ? input + 1 : 0;
                    if (!outside)
                        CancelDismissal();
                    break;
                case LeftButtonUp:
                case 0x0205: // WM_RBUTTONUP
                case 0x0208: // WM_MBUTTONUP
                case 0x020C: // WM_XBUTTONUP
                    var releasedOutsidePress = input == _outsideButtonUp;
                    if (input != _insideButtonUp && (IsOutside(data) || (releasedOutsidePress && !IsActive)))
                    {
                        _dismissOnOutsideClick = true;
                        _dismiss.Start();
                    }
                    if (releasedOutsidePress)
                        _outsideButtonUp = 0;
                    _insideButtonUp = 0;
                    break;
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, code, message, data);
    }

    private bool IsOutside(nint data)
    {
        var target = NativeMethods.TopLevelWindowAt(Marshal.PtrToStructure<NativeMethods.NativePoint>(data));
        return target != Handle &&
            !IsMenuWindow(ContextMenu, target) && !IsMenuWindow(PreviewList.ContextMenu, target);
    }

    private static bool IsMenuWindow(ContextMenu menu, nint target) =>
        menu.IsOpen && PresentationSource.FromVisual(menu) is HwndSource popup && target == popup.Handle;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(Handle)?.AddHook(WindowMessage);
        PlaceAtTray();
    }

    private nint WindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int moving = 0x0216;
        if (message != moving || lParam == 0)
            return 0;

        var proposed = Marshal.PtrToStructure<NativeMethods.NativeRect>(lParam);
        var workArea = Screen.FromRectangle(System.Drawing.Rectangle.FromLTRB(
            proposed.Left, proposed.Top, proposed.Right, proposed.Bottom)).WorkingArea;
        var threshold = Math.Max(1, (int)Math.Round(14 * NativeMethods.GetDpiForWindow(hwnd) / 96.0));
        var dx = SnapOffset(proposed.Left, proposed.Right, workArea.Left, workArea.Right, threshold);
        var dy = SnapOffset(proposed.Top, proposed.Bottom, workArea.Top, workArea.Bottom, threshold);
        proposed.Left += dx;
        proposed.Right += dx;
        proposed.Top += dy;
        proposed.Bottom += dy;
        Marshal.StructureToPtr(proposed, lParam, fDeleteOld: false);
        handled = true;
        return 1;
    }

    private static int SnapOffset(int start, int end, int workStart, int workEnd, int distance) =>
        Math.Abs(workStart - start) <= distance ? workStart - start :
        Math.Abs(workEnd - end) <= distance ? workEnd - end : 0;

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (IsVisible && !IsDragging)
            _dismiss.Start();
    }

    private void DismissAfterRelease(object? sender, EventArgs e)
    {
        if (!IsVisible || IsDragging || (IsActive && !_dismissOnOutsideClick))
        {
            CancelDismissal();
            return;
        }

        // Deactivation can arrive before the application's mouse state reflects the outside press.
        if (NativeMethods.GetAsyncKeyState(0x01) < 0 || NativeMethods.GetAsyncKeyState(0x02) < 0 ||
            NativeMethods.GetAsyncKeyState(0x04) < 0 || NativeMethods.GetAsyncKeyState(0x05) < 0 ||
            NativeMethods.GetAsyncKeyState(0x06) < 0)
            return;

        Hide();
    }

    private void CancelDismissal()
    {
        _dismiss.Stop();
        _dismissOnOutsideClick = false;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    private void PlaceAtTray()
    {
        if (Screen.PrimaryScreen is not { } primary)
            return;

        var handle = Handle;
        var dpi = NativeMethods.GetDpiForWindow(handle);
        var scale = (dpi == 0 ? 96 : dpi) / 96.0;
        var workArea = primary.WorkingArea;
        var margin = (int)Math.Round(12 * scale);
        var width = Math.Min((int)Math.Round(Width * scale), workArea.Width - 2 * margin);
        var height = Math.Min((int)Math.Round(Height * scale), workArea.Height - 2 * margin);
        if (width > 0 && height > 0)
        {
            NativeMethods.SetWindowPos(handle, 0, workArea.Right - width - margin, workArea.Bottom - height - margin,
                width, height, NativeMethods.NoActivateOrZOrder);
        }
    }

    private void ScreenshotClicked(object sender, RoutedEventArgs e) => CaptureRequested?.Invoke();

    private void OpenImageClicked(object sender, RoutedEventArgs e) => OpenImageRequested?.Invoke();

    private void SettingsClicked(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void CheckUpdatesClicked(object sender, RoutedEventArgs e)
    {
        if (_updateReady)
            UpdateRestartRequested?.Invoke();
        else
            UpdateCheckRequested?.Invoke();
    }

    private void RepositoryClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(UpdateService.Repository) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            ShowStatus("Could not open the repository.");
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void PreviewDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && ItemFromEvent(e) is { } item)
        {
            EditRequested?.Invoke(item.Capture);
            e.Handled = true;
        }
    }

    private void PreviewRightClick(object sender, MouseButtonEventArgs e)
    {
        PreviewList.SelectedItem = ItemFromEvent(e);
        ChoosePreviewMenu();
    }

    private void PreviewMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (e.CursorLeft == -1 && e.CursorTop == -1)
            ChoosePreviewMenu();
    }

    private void ChoosePreviewMenu() =>
        PreviewList.ContextMenu = PreviewList.SelectedItem is GalleryItem ? _screenshotMenu : _settingsMenu;

    private void ZoomThumbnails(object sender, MouseWheelEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || _items.Count == 0 || IsDragging)
            return;

        var scale = Math.Clamp(ThumbnailScale.ScaleX * Math.Pow(1.2, e.Delta / 120.0), 0.6, 1.6);
        ThumbnailScale.ScaleX = ThumbnailScale.ScaleY = scale;
        if (ItemFromEvent(e) is { } item)
            PreviewList.ScrollIntoView(item);
        e.Handled = true;
    }

    private GalleryItem? ItemFromEvent(RoutedEventArgs e) =>
        e.OriginalSource is DependencyObject source &&
        ItemsControl.ContainerFromElement(PreviewList, source) is ListBoxItem container
            ? container.Content as GalleryItem
            : null;

    private void EditClicked(object sender, RoutedEventArgs e) => EditSelected();

    private void CopyClicked(object sender, RoutedEventArgs e) => CopySelected();

    private void EditSelected()
    {
        if (PreviewList.SelectedItem is GalleryItem item)
            EditRequested?.Invoke(item.Capture);
    }

    private void CopySelected()
    {
        if (PreviewList.SelectedItem is GalleryItem item)
            CopyRequested?.Invoke(item.Capture);
    }

    private void GalleryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && PreviewList.IsKeyboardFocusWithin)
        {
            EditSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            CopySelected();
            e.Handled = true;
        }
    }

    private sealed record GalleryItem(CaptureFile Capture, ImageSource? Preview)
    {
        public string Label => DateTimeOffset.TryParseExact(Capture.Id.Split('_')[0], "yyyyMMdd'T'HHmmssfff'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var timestamp)
                ? $"Screenshot {timestamp.LocalDateTime.ToString("g", CultureInfo.GetCultureInfo("en-US"))}"
                : "Screenshot";
    }
}
