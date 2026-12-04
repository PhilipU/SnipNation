using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Gallery;
using SnipNation.Imaging;
using SnipNation.Windows;
using Velopack;
using Velopack.Locators;
using Forms = System.Windows.Forms;

namespace SnipNation;

public partial class App : Application
{
    private readonly ToolPresets _presets = new(UserSettings.PresetFolder);
    private readonly Dictionary<string, EditorWindow> _editors = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _opening = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stopping = new();
    private UpdateService _updates = null!;
    private CaptureStore _store = null!;
    private GalleryWindow _gallery = null!;
    private GlobalHotkey _hotkey = null!;
    private Forms.NotifyIcon _tray = null!;
    private Forms.ToolStripMenuItem _printItem = null!;
    private Forms.ToolStripMenuItem _alternateItem = null!;
    private Forms.ToolStripMenuItem _restartUpdateItem = null!;
    private VelopackAsset? _readyUpdate;
    private Stream? _iconStream;
    private Task? _captureTask;
    private CaptureSession? _session;
    private int _historyRequest;
    private bool _dialogOpen;
    private bool _exiting;
    private bool _applyingWhenIdle;

    internal bool McpMode { get; init; }
    internal UpdateService? StartupUpdates { get; init; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (McpMode)
            return;

        var preferences = UserSettings.LoadPreferences();
        Brand.ApplyTheme(preferences.Theme);
        _updates = StartupUpdates ?? new UpdateService(VelopackLocator.Current, preferences.UpdateChannel, preferences.AutomaticUpdates);
        _store = new CaptureStore(preferences.ScreenshotFolder ?? UserSettings.DefaultCaptureFolder);
        _gallery = new GalleryWindow(_updates.RunningVersion, UserSettings.LoadLastUpdate());
        UserSettings.RememberWindowSize(_gallery, "GallerySize");
        _gallery.CaptureRequested += StartCapture;
        _gallery.OpenImageRequested += () => _ = OpenImageAsync(_gallery);
        _gallery.ImportImagesRequested += ImportImages;
        _gallery.OpenFolderRequested += OpenCaptureFolder;
        _gallery.SettingsRequested += ShowSettings;
        _gallery.UpdateCheckRequested += CheckForUpdates;
        _gallery.UpdateRestartRequested += () => _ = ExitAsync(restartForUpdate: true);
        _gallery.EditRequested += capture => _ = EditAsync(capture);
        _gallery.CopyRequested += capture => _ = CopyAsync(capture);
        _gallery.DragCompleted += ApplyUpdateIfIdle;

        _hotkey = new GlobalHotkey();
        _hotkey.Pressed += StartCapture;
        CreateTray();
        RegisterPreferredShortcut();
        _ = LoadHistoryAsync();
        if (_updates.IsUpdaterBlocked)
            ShowUpdateBlocked();
        else if (_updates.CanInstallUpdates)
        {
            _gallery.SetUpdateState(UpdateState.Checking);
            var token = _stopping.Token;
            _ = Task.Run(() => _updates.RunAsync(UpdateStatusChanged, token), token);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stopping.Cancel();
        _session?.Cancel();
        _hotkey?.Dispose();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Icon?.Dispose();
            _tray.ContextMenuStrip?.Dispose();
            _tray.Dispose();
        }
        _iconStream?.Dispose();
        _stopping.Dispose();
        base.OnExit(e);
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip { Renderer = new TrayRenderer() };
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        var shortcuts = new Forms.ToolStripMenuItem("Keyboard shortcuts");
        _printItem = new Forms.ToolStripMenuItem(ShortcutLabel(CaptureShortcut.Print), null,
            (_, _) => ChooseShortcut(CaptureShortcut.Print));
        _alternateItem = new Forms.ToolStripMenuItem(ShortcutLabel(CaptureShortcut.Alternate), null,
            (_, _) => ChooseShortcut(CaptureShortcut.Alternate));
        shortcuts.DropDownItems.AddRange([
            _printItem, _alternateItem, new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("Windows keyboard settings", null, (_, _) => OpenKeyboardSettings())
        ]);
        shortcuts.DropDown.Renderer = menu.Renderer;
        menu.Items.Add(shortcuts);

        var startup = new Forms.ToolStripMenuItem("Start with Windows")
        {
            Enabled = _updates.IsInstalled,
            Checked = _updates.IsInstalled && UserSettings.StartsAtLogon()
        };
        startup.Click += (_, _) =>
        {
            var enabled = !startup.Checked;
            if (UserSettings.SetLogonStartup(enabled))
                startup.Checked = enabled;
            else
                ShowTrayStatus("Could not change the startup setting.");
        };
        menu.Items.Add(startup);
        menu.Items.Add(new Forms.ToolStripSeparator());
        _restartUpdateItem = new Forms.ToolStripMenuItem("Restart to update", null,
            async (_, _) => await ExitAsync(restartForUpdate: true)) { Available = false };
        menu.Items.Add(_restartUpdateItem);
        menu.Items.Add("Exit", null, async (_, _) => await ExitAsync());

        _iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/SnipNation.ico")).Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(_iconStream),
            Text = "SnipNation",
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.MouseDown += (_, args) =>
        {
            if (args.Button != Forms.MouseButtons.Left || _exiting || _dialogOpen ||
                _captureTask is { IsCompleted: false })
                return;
            if (_gallery.IsVisible)
                _gallery.Hide();
            else
            {
                SelectCaptureFolder(UserSettings.CaptureFolder, refresh: true);
                _gallery.Present(activate: true, NativeMethods.GetForegroundWindow(), fromTrayClick: true);
            }
        };
    }

    private void ShowSettings()
    {
        if (_exiting || _dialogOpen || _captureTask is { IsCompleted: false })
            return;

        SelectCaptureFolder(UserSettings.CaptureFolder);
        var settings = new SettingsWindow(_store.DirectoryPath, UserSettings.DefaultCaptureFolder, _updates.Channel,
            _updates.AutomaticUpdates, Brand.Theme, RegisterPrintScreen);
        var returnToGallery = _gallery.IsVisible;
        _gallery.Hide();
        _dialogOpen = true;
        try
        {
            if (settings.ShowDialog() != true)
                return;

            var folder = settings.ScreenshotFolder;
            var channel = settings.SelectedChannel;
            if (!UserSettings.SavePreferences(new AppPreferences(folder, channel, settings.AutomaticUpdates, settings.SelectedTheme)))
            {
                ShowTrayStatus("Could not save the settings.");
                return;
            }

            SelectCaptureFolder(folder);
            _updates.AutomaticUpdates = settings.AutomaticUpdates;
            Brand.ApplyTheme(settings.SelectedTheme);

            if (channel != _updates.Channel)
            {
                ClearReadyUpdate();
                _updates.SelectChannel(channel);
                if (_updates.CanInstallUpdates)
                    _gallery.SetUpdateState(UpdateState.Checking);
            }
        }
        finally
        {
            _dialogOpen = false;
            if (returnToGallery && !_exiting)
                _gallery.Present(activate: true, _gallery.PreviousForeground);
            ApplyUpdateIfIdle();
        }
    }

    private void CheckForUpdates()
    {
        if (!_updates.CanInstallUpdates || _exiting)
            return;

        _gallery.SetUpdateState(UpdateState.Checking);
        _updates.RequestCheck();
    }

    private void UpdateStatusChanged(UpdateChannel channel, UpdateState state, VelopackAsset? package)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_stopping.IsCancellationRequested)
                return;
            if (_updates.IsUpdaterBlocked)
            {
                ShowUpdateBlocked();
                return;
            }
            if (channel != _updates.Channel)
                return;

            if (state == UpdateState.UpToDate)
                ClearReadyUpdate();
            if (state == UpdateState.Available && package is not null && _readyUpdate?.Version != package.Version)
            {
                _readyUpdate = package;
                _restartUpdateItem.Available = true;
                if (!_updates.AutomaticUpdates)
                {
                    var releaseChannel = package.Version.IsPrerelease ? UpdateChannel.Beta : UpdateChannel.Stable;
                    ShowTrayStatus($"{releaseChannel} {package.Version} is ready. Choose Restart to update.");
                }
            }
            _gallery.SetUpdateState(_readyUpdate is null ? state : UpdateState.Available,
                (_readyUpdate ?? package)?.Version.ToString());
            ApplyUpdateIfIdle();
        });
    }

    private void ShowUpdateBlocked()
    {
        ClearReadyUpdate();
        _gallery.SetUpdateState(UpdateState.Blocked);
        if (_updates.AutomaticUpdates && _updates.ShouldNotifyAutomaticUpdateFailure())
            ShowTrayStatus("Automatic updates are unavailable.");
    }

    private bool ReadyForAutomaticUpdate => _updates.AutomaticUpdates && _readyUpdate is not null && !_exiting && !_dialogOpen &&
        _captureTask is not { IsCompleted: false } && !_gallery.IsDragging && _editors.Count == 0 && _opening.Count == 0;

    private async void ApplyUpdateIfIdle()
    {
        if (_applyingWhenIdle || !ReadyForAutomaticUpdate)
            return;

        _applyingWhenIdle = true;
        try
        {
            while (ReadyForAutomaticUpdate)
            {
                using var updateLock = UserSettings.TryLockForUpdate();
                if (updateLock is not null)
                {
                    await ExitAsync(restartForUpdate: true, automaticUpdate: true);
                    return;
                }

                // An editor or capture in the MCP process still holds the shared lock.
                await Task.Delay(1000);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Automatic update: {0}", error.Message);
        }
        finally
        {
            _applyingWhenIdle = false;
        }
    }

    private void ClearReadyUpdate()
    {
        _readyUpdate = null;
        _restartUpdateItem.Available = false;
    }

    private void RegisterPreferredShortcut()
    {
        var preferred = UserSettings.PreferredShortcut();
        if (!_hotkey.TryRegister(preferred))
        {
            var fallback = preferred == CaptureShortcut.Print ? CaptureShortcut.Alternate : CaptureShortcut.Print;
            if (_hotkey.TryRegister(fallback))
                ShowTrayStatus($"{ShortcutLabel(preferred)} is already in use. {ShortcutLabel(fallback)} is active.");
            else
                ShowTrayStatus("Keyboard shortcuts are in use. Start a capture from the gallery.");
        }
        UpdateShortcutMenu();
    }

    private void ChooseShortcut(CaptureShortcut shortcut)
    {
        if (!_hotkey.TryRegister(shortcut))
            ShowTrayStatus($"{ShortcutLabel(shortcut)} is already in use.");
        else if (!UserSettings.SaveShortcut(shortcut))
            ShowTrayStatus("Could not save the keyboard shortcut.");
        UpdateShortcutMenu();
    }

    private string RegisterPrintScreen()
    {
        if (!_hotkey.TryRegister(CaptureShortcut.Print, renew: true))
            return "Could not register Print Screen.";

        UpdateShortcutMenu();
        var saved = UserSettings.SaveShortcut(CaptureShortcut.Print);
        var assigned = UserSettings.TakePrintScreen();
        return saved && assigned ? "Print Screen is ready." : "Print Screen is active. Could not save the shortcut.";
    }

    private void UpdateShortcutMenu()
    {
        _printItem.Checked = _hotkey.Registered == CaptureShortcut.Print;
        _alternateItem.Checked = _hotkey.Registered == CaptureShortcut.Alternate;
    }

    private static string ShortcutLabel(CaptureShortcut shortcut) =>
        shortcut == CaptureShortcut.Print ? "Print Screen" : "Ctrl+Shift+Print Screen";

    private void OpenCaptureFolder()
    {
        try
        {
            var folder = Directory.CreateDirectory(UserSettings.CaptureFolder);
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(new ProcessStartInfo(explorer) { ArgumentList = { folder.FullName } });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _gallery.ShowStatus("Could not open the screenshot folder.");
        }
    }

    private void OpenKeyboardSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:easeofaccess-keyboard") { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            ShowTrayStatus("Could not open Windows keyboard settings.");
        }
    }

    private void ShowTrayStatus(string message) =>
        _tray.ShowBalloonTip(4500, "SnipNation", message, Forms.ToolTipIcon.Info);

    private async void StartCapture()
    {
        if (!_exiting && !_dialogOpen && _captureTask is not { IsCompleted: false })
        {
            var elapsed = Stopwatch.StartNew();
            SelectCaptureFolder(UserSettings.CaptureFolder);
            _captureTask = CaptureAsync(elapsed);
            await _captureTask;
            ApplyUpdateIfIdle();
        }
    }

    private void SelectCaptureFolder(string folder, bool refresh = false)
    {
        if (!string.Equals(folder, _store.DirectoryPath, StringComparison.OrdinalIgnoreCase))
        {
            _store = new CaptureStore(folder);
            _gallery.ClearPreviews();
        }
        else if (!refresh)
            return;

        _ = LoadHistoryAsync(replace: refresh);
    }

    private async Task CaptureAsync(Stopwatch elapsed)
    {
        var store = _store;
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == _gallery.Handle)
            foreground = _gallery.PreviousForeground;
        var galleryWasVisible = _gallery.IsVisible;
        _gallery.Hide();

        try
        {
            var snapshot = await DesktopSnapshot.TakeForSelectionAsync(galleryWasVisible);
            if (_exiting || _stopping.IsCancellationRequested)
                return;

            var snapshotTime = elapsed.Elapsed.TotalMilliseconds;
            PixelRect? selection;
            using (var session = new CaptureSession(snapshot, Dispatcher))
            {
                _session = session;
                var result = session.Show();
                await Dispatcher.Yield(DispatcherPriority.Input);
                Trace.TraceInformation("Capture overlay ready in {0:F0} ms (desktop snapshot: {1:F0} ms).",
                    elapsed.Elapsed.TotalMilliseconds, snapshotTime);
                selection = await result;
            }
            _session = null;
            if (selection is not { } bounds)
            {
                NativeMethods.RestoreFocus(foreground);
                return;
            }

            var image = snapshot.Crop(bounds);
            var copy = Images.CopyAsync(image);
            NativeMethods.RestoreFocus(foreground);

            string? status = null;
            try
            {
                await Task.Run(() => store.SaveCapture(stream => Images.SavePng(image, stream)));
                await LoadHistoryAsync();
            }
            catch (Exception error) when (Images.IsFileError(error))
            {
                status = "Could not save the screenshot.";
                Trace.TraceWarning("Save screenshot: {0}", error.Message);
            }

            if (!await copy)
                status = status is null ? "Clipboard is busy. Try copying from the gallery." :
                    "Could not save or copy the screenshot.";
            ShowCaptureResult(foreground, status);
        }
        catch (Exception error) when (Images.IsFileError(error) ||
                                       error is Win32Exception or InvalidOperationException or OverflowException or OutOfMemoryException)
        {
            NativeMethods.RestoreFocus(foreground);
            ShowCaptureResult(foreground, "Could not capture the screen.");
            Trace.TraceWarning("Capture: {0}", error.Message);
        }
        finally
        {
            _session = null;
        }
    }

    private void ShowCaptureResult(nint foreground, string? status)
    {
        if (!_exiting)
        {
            _gallery.ShowStatus(status);
            _gallery.Present(activate: false, foreground);
            if (NativeMethods.GetForegroundWindow() == _gallery.Handle)
                NativeMethods.RestoreFocus(foreground);
        }
    }

    private async Task LoadHistoryAsync(bool replace = false)
    {
        var store = _store;
        var request = ++_historyRequest;
        try
        {
            var (total, captures) = await Task.Run(() => store.ReadHistory(GalleryWindow.HistoryLimit));
            if (!IsCurrent())
                return;

            _gallery.SetHistory(total, captures);
            foreach (var capture in captures)
            {
                if (!replace && _gallery.HasCapture(capture))
                    continue;
                var preview = await Task.Run(() => ReadPreview(capture));
                if (!IsCurrent())
                    return;
                _gallery.AddOrUpdate(capture, preview, replace);
            }
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            if (IsCurrent())
                _gallery.ShowStatus("Could not load the screenshots.");
            Trace.TraceWarning("Gallery: {0}", error.Message);
        }

        bool IsCurrent() => !_exiting && store == _store && request == _historyRequest;
    }

    private static ImageSource? ReadPreview(CaptureFile capture)
    {
        try
        {
            return Images.ReadPreview(capture);
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            Trace.TraceWarning("Thumbnail: {0}", error.Message);
            return null;
        }
    }

    private async Task OpenImageAsync(Window owner)
    {
        if (_exiting || _dialogOpen || _captureTask is { IsCompleted: false })
            return;

        _dialogOpen = true;
        try
        {
            if (Images.PickFile(owner) is { } path)
                await EditAsync(path, _store.FindByOriginalPath(path), owner);
        }
        finally
        {
            _dialogOpen = false;
            ApplyUpdateIfIdle();
        }
    }

    private bool ImportImages(string[] files)
    {
        if (_exiting || _dialogOpen || _captureTask is { IsCompleted: false })
            return false;

        SelectCaptureFolder(UserSettings.CaptureFolder);
        var imported = 0;
        foreach (var file in files)
        {
            try
            {
                Images.Import(file, _store);
                imported++;
            }
            catch (Exception error) when (Images.IsFileError(error) || error is ArgumentException or InvalidOperationException)
            {
                Trace.TraceWarning("Import image: {0}", error.Message);
            }
        }

        _gallery.ShowStatus(imported == files.Length ? null : "Could not import some images.");
        if (imported > 0)
            _ = LoadHistoryAsync();
        return imported > 0;
    }

    private Task EditAsync(CaptureFile capture) => EditAsync(capture.OriginalPath, capture);

    private async Task EditAsync(string path, CaptureFile? capture = null, Window? owner = null)
    {
        if (_exiting)
            return;

        if (_editors.TryGetValue(path, out var existing))
        {
            _gallery.Hide();
            if (existing.WindowState == WindowState.Minimized)
                existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        if (!_opening.Add(path))
            return;

        try
        {
            EditorWindow editor;
            if (capture is null)
            {
                var image = await Images.OpenExternalAsync(owner ?? _gallery, path);
                if (_exiting || image is null)
                    return;
                editor = new EditorWindow(image, _presets);
            }
            else
            {
                var document = await Task.Run(() => (Image: Images.Read(path), Saved: CaptureStore.ReadEdits(capture)));
                if (_exiting)
                    return;
                editor = new EditorWindow(capture, document.Image, document.Saved, _presets);
                var captureFolder = Path.GetDirectoryName(capture.DirectoryPath);
                editor.Saved += () =>
                {
                    if (string.Equals(captureFolder, _store.DirectoryPath, StringComparison.OrdinalIgnoreCase))
                        _gallery.AddOrUpdate(capture, ReadPreview(capture));
                };
            }
            UserSettings.RememberWindowSize(editor, UserSettings.EditorSize, constrainToPrimary: false);
            editor.OpenImageRequested += () => _ = OpenImageAsync(editor);
            editor.Closed += (_, _) =>
            {
                _editors.Remove(path);
                _ = Dispatcher.InvokeAsync(ApplyUpdateIfIdle);
            };
            _editors.Add(path, editor);
            _gallery.Hide();
            editor.Show();
            editor.Activate();
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            _gallery.ShowStatus("Could not open the screenshot.");
            Trace.TraceWarning("Editor: {0}", error.Message);
        }
        finally
        {
            _opening.Remove(path);
            ApplyUpdateIfIdle();
        }
    }

    private async Task CopyAsync(CaptureFile capture)
    {
        try
        {
            var image = await Task.Run(() => Images.ReadRendered(capture));
            if (_exiting || _captureTask is { IsCompleted: false })
                return;
            var copied = await Images.CopyAsync(image);
            _gallery.ShowStatus(copied ? null : "Clipboard is busy.");
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            _gallery.ShowStatus("Could not copy the screenshot.");
            Trace.TraceWarning("Copy screenshot: {0}", error.Message);
        }
    }

    private async Task<bool> ScheduleUpdateAsync(bool automaticUpdate)
    {
        try
        {
            if (_readyUpdate is { } package && await _updates.ScheduleRestartAsync(package, _stopping.Token))
                return true;
        }
        catch (Exception error) when (Images.IsFileError(error) || error is InvalidOperationException or Win32Exception)
        {
            Trace.TraceWarning("Restart to update: {0}", error.Message);
        }
        if (_updates.IsUpdaterBlocked)
        {
            ShowUpdateBlocked();
            return false;
        }
        ClearReadyUpdate();
        _gallery.SetUpdateState(_updates.CanInstallUpdates ? UpdateState.Failed : UpdateState.Unavailable);
        if (!automaticUpdate)
            ShowTrayStatus("Could not restart to update.");
        else if (_updates.ShouldNotifyAutomaticUpdateFailure())
            ShowTrayStatus("Automatic updates are unavailable.");
        return false;
    }

    private async Task ExitAsync(bool restartForUpdate = false, bool automaticUpdate = false)
    {
        if (_exiting || _dialogOpen || (restartForUpdate && _readyUpdate is null))
            return;

        _exiting = true;
        _session?.Cancel();
        if (_captureTask is not null)
            await _captureTask;
        foreach (var editor in _editors.Values.ToArray())
        {
            editor.Close();
            if (editor.IsVisible)
            {
                _exiting = false;
                return;
            }
        }
        if (restartForUpdate && !await ScheduleUpdateAsync(automaticUpdate))
        {
            _exiting = false;
            return;
        }
        _gallery.CloseForExit();
        Shutdown();
    }
}
