using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Gallery;
using SnipNation.Imaging;
using SnipNation.Windows;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp : Application
{
    private const int PageWidth = 760;
    private const int PageHeight = 448;
    private static readonly Brush Paper = new SolidColorBrush(Color.FromRgb(255, 248, 234));

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            if (e.Args.Length is < 1 or > 2 || (e.Args.Length == 2 && e.Args[1] != "--desktop"))
                throw new ArgumentException("Pass the output directory and optionally --desktop.");

            var output = Directory.CreateDirectory(e.Args[0]);
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            var examples = Directory.CreateTempSubdirectory("snipnation-screenshots-");
            try
            {
                var store = new CaptureStore(Path.Combine(examples.FullName, "Captures"));
                var presets = new ToolPresets(Path.Combine(examples.FullName, "AnnotationPresets"));
                await Generate(output.FullName, store, presets, e.Args.Length == 2);
            }
            finally
            {
                examples.Delete(recursive: true);
            }
            Shutdown();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Shutdown(1);
        }
    }

    private static async Task Generate(string output, CaptureStore store, ToolPresets presets, bool desktop)
    {
        var ci = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        var firstPage = DocumentPage("Lorem ipsum");
        var secondPage = DocumentPage("Dolor sit amet");
        var thirdPage = DocumentPage("Consectetur adipiscing");
        SaveExcerpt(store, firstPage, new PixelRect(48, 40, 665, 149));
        SaveExcerpt(store, secondPage, new PixelRect(48, 207, 665, 159));
        SaveExcerpt(store, thirdPage, new PixelRect(48, 105, 665, 166));

        var guides = store.SaveCapture(stream => Images.SavePng(thirdPage, stream));
        CaptureStore.SaveEdits(guides, new CaptureEdits(
        [
            presets.Get(AnnotationKind.Frame, 1).CreateAnnotation(AnnotationKind.Frame,
                [new(52, 35), new(514, 93)], 1),
            presets.Get(AnnotationKind.Number, 0).CreateAnnotation(AnnotationKind.Number,
                [new(28, 170), new(52, 133)], 0, number: 1),
            presets.Get(AnnotationKind.Number, 2).CreateAnnotation(AnnotationKind.Number,
                [new(724, 243), new(686, 230)], 2, number: 2)
        ]));

        var drawing = store.SaveCapture(stream => Images.SavePng(firstPage, stream));
        CaptureStore.SaveEdits(drawing, new CaptureEdits(
        [
            presets.Get(AnnotationKind.Arrow, 2).CreateAnnotation(AnnotationKind.Arrow, [new(718, 161), new(674, 136)], 2),
            presets.Get(AnnotationKind.Line, 1).CreateAnnotation(AnnotationKind.Line, [new(62, 244), new(290, 244)], 1),
            presets.Get(AnnotationKind.Freehand, 0).CreateAnnotation(AnnotationKind.Freehand,
                [new(51, 321), new(49, 312), new(62, 305), new(94, 301), new(144, 299),
                 new(194, 299), new(229, 302), new(243, 308), new(247, 316), new(237, 326),
                 new(214, 331), new(169, 334), new(114, 333), new(76, 330), new(51, 321)], 0)
        ]));

        var text = store.SaveCapture(stream => Images.SavePng(secondPage, stream));
        var textEdits = new CaptureEdits(
        [
            presets.Get(AnnotationKind.Highlight, AnnotationPresetStore.IndexAt(2))
                .CreateAnnotation(AnnotationKind.Highlight, [new(61, 122), new(305, 146)], AnnotationPresetStore.IndexAt(2)),
            presets.Get(AnnotationKind.Text, 4).CreateAnnotation(AnnotationKind.Text, [new(62, 382)], 4, "Summarize this section.")
        ]).CropTo(new PixelRect(18, 16, 724, 416));
        CaptureStore.SaveEdits(text, textEdits);
        VerifyJpeg(text);

        const string runningVersion = "1.0.2";
        const string availableVersion = "1.0.3";
        var lastUpdate = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        var gallery = new GalleryWindow(runningVersion, lastUpdate);
        var (total, recent) = store.ReadHistory(GalleryWindow.HistoryLimit);
        foreach (var capture in recent)
            gallery.AddOrUpdate(capture, Images.ReadPreview(capture));
        gallery.SetUpdateState(UpdateState.UpToDate);
        gallery.Present(activate: false, previousForeground: 0);
        VerifyGallery(gallery, recent, runningVersion, availableVersion, lastUpdate.ToLocalTime().ToString("d", CultureInfo.CurrentCulture));
        gallery.SetHistory(total, recent);
        gallery.SetUpdateState(UpdateState.Available, availableVersion);
        SaveView(gallery, output, "gallery.png");
        gallery.SetUpdateState(UpdateState.UpToDate);
        if (desktop)
        {
            var document = ShowDocument(firstPage);
            await SaveDesktop(gallery, output, "desktop-gallery.png");
            document.Close();
        }
        gallery.CloseForExit();

        var settings = new SettingsWindow(@"C:\Users\Alex\Pictures\SnipNation",
            @"C:\Users\Alex\AppData\Local\SnipNationData\Captures", UpdateChannel.Stable, automaticUpdates: true,
            theme: AppTheme.Dark);
        ShowForScreenshot(settings);
        SaveView(settings, output, "settings.png");
        settings.Close();

        await SaveEditor(drawing, presets, AnnotationKind.Freehand, output, "editor-drawing.png", desktop);
        await SaveEditor(text, presets, AnnotationKind.Text, output, "editor-text.png", desktop: false);
        SavePresetPickers(drawing, presets, output, ToolPresets.Kinds
            .Where(kind => kind is not (AnnotationKind.Frame or AnnotationKind.Number or AnnotationKind.Obscure or AnnotationKind.Control
                or AnnotationKind.Shape)));
        SavePresetPickers(guides, presets, output, [AnnotationKind.Frame, AnnotationKind.Number]);
        SaveCaptureOverlay(firstPage, output);
        await SaveEditorTools(firstPage, store, presets, output, ci);
        await SaveStyleOptions(drawing, presets, output);
        await SavePastedImageScreenshots(firstPage, store, presets, output, ci);
        await SaveWindowsControls(firstPage, store, presets, output, ci);
        await SaveMarkup(firstPage, store, presets, output, ci);
        await SaveFilledShapes(firstPage, store, presets, output, ci);
        if (ci)
        {
            await VerifyDrawingGestures(firstPage, store, presets);
            VerifyWindowSizes(text, presets);
            await VerifyAnnotationClipboard(firstPage, store, presets);
            await VerifyWindowSnap();
            await VerifyComponentSnap();
            await VerifyMonitorClicks();
            await VerifyCaptureCancellation();
            VerifyLastInstalledUpdate();
            await VerifyPrintScreen();
            await VerifyEditorApply(text, presets, new Int32Rect(50, 115, 1, 1));
            VerifyEditorSaveOnClose(firstPage, store, presets);
            VerifyEditorEditHistory(firstPage, store, presets);
            await VerifyUpdateChannels(Directory.CreateDirectory(Path.Combine(store.DirectoryPath, "Update test")).FullName);
            await VerifyGalleryDrop(text, store.DirectoryPath);
            await VerifyImageFileDrops(firstPage, store, presets);
            VerifyExternalImageSaving(firstPage,
                Directory.CreateDirectory(Path.Combine(store.DirectoryPath, "External files")).FullName, presets);
            await VerifyLiveElementStyle(firstPage, store, presets);
            await VerifyGalleryDismissal(drawing);
        }
        SaveLightEditor(guides, presets, output);
        SaveImage(Images.Compose(thirdPage, CaptureStore.LoadEdits(guides).Annotations), output, "guide-result.png");
    }

    private static async Task SaveEditor(CaptureFile capture, ToolPresets presets, AnnotationKind tool, string output,
        string file, bool desktop)
    {
        var editor = new EditorWindow(capture, Images.Read(capture.OriginalPath), CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor, desktop);
        var toolButton = (RadioButton)editor.FindName($"{tool}Tool");
        toolButton.IsChecked = true;
        toolButton.BringIntoView();
        SaveView(editor, output, file);
        if (desktop)
        {
            var workArea = SystemParameters.WorkArea;
            editor.Width = Math.Min(editor.Width, Math.Floor(workArea.Width * 0.84));
            editor.Height = Math.Min(editor.Height, Math.Floor(workArea.Height * 0.84));
            editor.Left = workArea.Left + (workArea.Width - editor.Width) / 2;
            editor.Top = workArea.Top + (workArea.Height - editor.Height) / 2;
            editor.Activate();
            await SaveDesktop(editor, output, "desktop-editor.png");
        }
        editor.Close();
    }

    private static void SaveLightEditor(CaptureFile capture, ToolPresets presets, string output)
    {
        var editor = new EditorWindow(capture, Images.Read(capture.OriginalPath), CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor);
        try
        {
            Brand.ApplyTheme(AppTheme.Light);
            SaveView(editor, output, "editor-light.png");
            if (editor.Background is not SolidColorBrush background || background.Color != Brand.ColorFor("LightBackground") ||
                editor.Foreground is not SolidColorBrush foreground || foreground.Color != Brand.ColorFor("Background"))
                throw new InvalidOperationException("The open editor did not switch to the light brand colors.");
        }
        finally
        {
            Brand.ApplyTheme(AppTheme.Dark);
            editor.Close();
        }
    }

    private static async Task VerifyWindowSnap()
    {
        const int visiblePopup = unchecked((int)0x90000000);
        const int topmostToolWindow = 0x88;
        const int transparentStyle = 0x20;
        var display = DesktopSnapshot.Displays().Single(item => item.Primary).Bounds;
        var mainSettings = new HwndSourceParameters("Window snap test", 360, 240)
        {
            WindowStyle = visiblePopup,
            ExtendedWindowStyle = topmostToolWindow,
            PositionX = display.X + 40,
            PositionY = display.Y + 40
        };
        using var main = new HwndSource(mainSettings) { RootVisual = new Border { Background = Brushes.CornflowerBlue } };
        var popupSettings = new HwndSourceParameters("", 160, 100)
        {
            WindowStyle = visiblePopup,
            ExtendedWindowStyle = topmostToolWindow | transparentStyle,
            ParentWindow = main.Handle,
            PositionX = mainSettings.PositionX + 100,
            PositionY = mainSettings.PositionY + 70
        };
        using var popup = new HwndSource(popupSettings) { RootVisual = new Border { Background = Brushes.Gold } };
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(450);

        var snapshot = DesktopSnapshot.Take();
        var mainBounds = snapshot.Windows.FirstOrDefault(window => window.Handle == main.Handle)?.Bounds
            ?? throw new InvalidOperationException("The main window is missing from the capture targets.");
        var popupBounds = snapshot.Windows.FirstOrDefault(window => window.Handle == popup.Handle)?.Bounds
            ?? throw new InvalidOperationException("The visible owned pop-up is missing from the capture targets.");
        var selection = new CaptureSelection(snapshot.Bounds, snapshot.Windows.Select(window => window.Bounds).ToArray());
        var mainPoint = new PixelPoint(mainSettings.PositionX + 30, mainSettings.PositionY + 30);
        var popupPoint = new PixelPoint(popupSettings.PositionX + 80, popupSettings.PositionY + 50);

        selection.Move(popupPoint);
        if (selection.Highlight != popupBounds)
            throw new InvalidOperationException("Hovering over the pop-up did not outline the pop-up.");
        if (selection.Confirm() is not { } popupArea || popupArea != popupBounds)
            throw new InvalidOperationException("Confirming over the pop-up did not capture its bounds.");

        selection.Move(mainPoint);
        if (selection.Confirm() is not { } mainArea || mainArea != mainBounds)
            throw new InvalidOperationException("Confirming over the exposed main window did not capture its full bounds.");

        var mainImage = snapshot.Crop(mainArea);
        var popupImage = snapshot.Crop(popupArea);
        if (!HasColor(mainImage, mainArea, mainPoint, Colors.CornflowerBlue) ||
            !HasColor(mainImage, mainArea, popupPoint, Colors.Gold) ||
            !HasColor(popupImage, popupArea, popupPoint, Colors.Gold))
            throw new InvalidOperationException("The crops did not preserve the visible main window and pop-up pixels.");

        var hadCursor = NativeMethods.GetCursorPos(out var cursor);
        try
        {
            SetCursorPos(popupPoint.X, popupPoint.Y);
            var interactiveSnapshot = await DesktopSnapshot.TakeForSelectionAsync(galleryWasVisible: false);
            if (await CaptureClick(interactiveSnapshot, expectedOutline: popupBounds) != popupBounds)
                throw new InvalidOperationException("A single click did not capture the outlined pop-up.");
            SetCursorPos(mainPoint.X, mainPoint.Y);
            if (await CaptureClick(snapshot, expectedOutline: mainBounds) != mainBounds)
                throw new InvalidOperationException("A single click did not capture the outlined main window.");
        }
        finally
        {
            if (hadCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }
        Console.WriteLine("Verified single-click window snapping and crop pixels for an overlapping main window and owned pop-up.");

        static bool HasColor(BitmapSource image, PixelRect area, PixelPoint point, Color color)
        {
            var pixel = ReadPixel(image, new Int32Rect(point.X - area.X, point.Y - area.Y, 1, 1));
            return pixel[0] == color.B && pixel[1] == color.G && pixel[2] == color.R;
        }
    }

    private static async Task VerifyComponentSnap()
    {
        var button = new Button { Content = "Apply", Width = 120, Height = 38 };
        var host = new Window { Content = button, Width = 320, Height = 210, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var hadCursor = NativeMethods.GetCursorPos(out var cursor);
        ShowForScreenshot(host, activate: true);
        try
        {
            var start = button.PointToScreen(new Point());
            var end = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
            var component = PixelRect.FromEdges((int)Math.Floor(start.X), (int)Math.Floor(start.Y),
                (int)Math.Ceiling(end.X), (int)Math.Ceiling(end.Y));
            var snapshot = DesktopSnapshot.Take();
            var hostHandle = new WindowInteropHelper(host).Handle;
            var window = snapshot.Windows.Single(item => item.Handle == hostHandle).Bounds;
            SetCursorPos(component.X + component.Width / 2, component.Y + component.Height / 2);
            if (await CaptureClick(snapshot, expectedOutline: component) != component)
                throw new InvalidOperationException("Clicking an outlined Windows control did not capture the control.");
            try
            {
                keybd_event(0x10, 0, 0, 0);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (await CaptureClick(snapshot, expectedOutline: window) != window)
                    throw new InvalidOperationException("Holding Shift did not capture the entire window.");
            }
            finally
            {
                keybd_event(0x10, 0, 2, 0);
            }
        }
        finally
        {
            host.Close();
            if (hadCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }
        Console.WriteLine("Verified UI Automation control snapping and the Shift window override.");
    }

    private static async Task VerifyEditorApply(CaptureFile capture, ToolPresets presets, Int32Rect sample)
    {
        var document = CaptureStore.ReadEdits(capture);
        var edits = document.Edits;
        var original = Images.Read(capture.OriginalPath);
        var expected = Images.Compose(Images.Crop(original, edits.Crop), edits.Annotations);
        var editor = new EditorWindow(capture, original, document, presets);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.Closed += (_, _) => closed.SetResult();
        ShowForScreenshot(editor);
        ((Button)editor.FindName("ApplyEditsButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var copied = Clipboard.GetImage();
        if (copied is null || copied.PixelWidth != expected.PixelWidth || copied.PixelHeight != expected.PixelHeight ||
            !ReadPixel(copied, sample).SequenceEqual(ReadPixel(expected, sample)))
            throw new InvalidOperationException("Apply did not copy the edited image.");

        Console.WriteLine("Verified that Apply copies the edited image and closes the editor.");
    }

    private static void VerifyEditorSaveOnClose(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var annotation = presets.Get(AnnotationKind.Text, 0).CreateAnnotation(AnnotationKind.Text, [new(60, 110)], 0);
        var editor = OpenEditor();
        ((TextBox)editor.FindName("InlineText")).Text = "Saved on close";
        editor.Close();
        if (editor.IsVisible || CaptureStore.LoadEdits(capture).Annotations.Single().Text != "Saved on close")
            throw new InvalidOperationException("Closing the editor did not save its active inline text.");

        editor = OpenEditor();
        ((TextBox)editor.FindName("InlineText")).Text = "Local edit";
        var external = new CaptureEdits([annotation with { Text = "Saved elsewhere" }]);
        var revision = CaptureStore.SaveEdits(capture, external);
        editor.Close();
        if (!editor.IsVisible || ((TextBlock)editor.FindName("StatusText")).Visibility != Visibility.Visible ||
            CaptureStore.ReadEdits(capture).Revision != revision)
            throw new InvalidOperationException("A conflicting edit was overwritten or the editor closed without reporting the conflict.");
        Click(editor, "UndoButton");
        editor.Close();
        if (editor.IsVisible || CaptureStore.ReadEdits(capture).Revision != revision)
            throw new InvalidOperationException("The editor could not close after undoing the conflicting edit.");
        Console.WriteLine("Verified saving inline text on close and keeping the editor open on a save conflict.");

        EditorWindow OpenEditor()
        {
            var window = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
            ShowForScreenshot(window);
            window.StartInlineText(annotation);
            return window;
        }
    }

    private static void VerifyEditorEditHistory(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var mark = presets.Get(AnnotationKind.Text, 0).CreateAnnotation(AnnotationKind.Text, [new(60, 110)], 0);
        var editor = OpenEditor();
        editor.InsertAnnotation(mark with { Text = "First edit" });
        Click(editor, "SaveButton");
        editor.InsertAnnotation(mark with { Text = "Second edit" });
        Click(editor, "UndoButton");
        if (!((Button)editor.FindName("SaveButton")).IsEnabled)
            throw new InvalidOperationException("A change to the redo history alone did not enable saving.");
        editor.Close();

        editor = OpenEditor();
        if (!((Button)editor.FindName("UndoButton")).IsEnabled || !((Button)editor.FindName("RedoButton")).IsEnabled)
            throw new InvalidOperationException("Reopening the image did not restore both editing histories.");
        Click(editor, "UndoButton");
        Click(editor, "SaveButton");
        if (CaptureStore.LoadEdits(capture).Annotations.Length != 0)
            throw new InvalidOperationException("Undo did not restore the image before the first edit.");
        Click(editor, "RedoButton");
        Click(editor, "RedoButton");
        editor.Close();
        if (!CaptureStore.LoadEdits(capture).Annotations.Select(annotation => annotation.Text)
                .SequenceEqual(["First edit", "Second edit"]))
            throw new InvalidOperationException("Redo did not restore the saved edits in order.");

        Console.WriteLine("Verified undo and redo across editor sessions, including a saved history-only change.");

        EditorWindow OpenEditor()
        {
            var window = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
            ShowForScreenshot(window);
            return window;
        }
    }

    private static byte[] ReadPixel(BitmapSource image, Int32Rect pixel)
    {
        var colors = new byte[4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixel, colors, 4, 0);
        return colors;
    }

    private static async Task VerifyUpdateChannels(string folder)
    {
        const string currentStable = "1.2.3";
        const string nextStable = "1.2.4";
        const string nextBeta = "1.2.5-beta.42";
        const string newerStable = "1.2.5";
        var previous = JsonSerializer.Deserialize<AppPreferences>("{}")!;
        var disabled = JsonSerializer.Deserialize<AppPreferences>(
            JsonSerializer.Serialize(previous with { AutomaticUpdates = false, Theme = AppTheme.Dark }))!;
        if (!previous.AutomaticUpdates || disabled.AutomaticUpdates || previous.Theme != AppTheme.Light ||
            disabled.Theme != AppTheme.Dark)
            throw new InvalidOperationException("Update and theme preferences did not migrate or round-trip.");
        WriteFeed("win", nextStable);
        WriteFeed("beta", nextBeta);

        var beta = new VelopackAsset
        {
            PackageId = "SnipNation",
            Version = SemanticVersion.Parse(nextBeta),
            Type = VelopackAssetType.Full,
            FileName = $"SnipNation-{nextBeta}-beta-full.nupkg"
        };
        var stableInstall = new TestVelopackLocator("SnipNation", currentStable, folder,
            appDir: null, rootDir: null, updateExe: null, channel: "win");
        VerifyAutomaticUpdateNotice(stableInstall);
        var updates = new UpdateService(stableInstall, preferred: null);
        var feeds = new SimpleFileSource(new DirectoryInfo(folder));
        var (_, stable) = await updates.FindUpdateAsync(updates.Channel, feeds);
        if (updates.Channel != UpdateChannel.Stable || updates.RunningVersion != currentStable ||
            stable?.TargetFullRelease.Version.ToString() != nextStable)
            throw new InvalidOperationException("Stable did not select the release from its feed.");

        updates.SelectChannel(UpdateChannel.Beta);
        var (_, preview) = await updates.FindUpdateAsync(updates.Channel, feeds);
        if (preview?.TargetFullRelease.Version.ToString() != nextBeta)
            throw new InvalidOperationException("Beta did not select the prerelease from its feed.");

        var betaInstall = new TestVelopackLocator("SnipNation", nextBeta, folder,
            appDir: null, rootDir: null, updateExe: null, channel: "beta");
        updates = new UpdateService(betaInstall, preferred: null);
        if (updates.Channel != UpdateChannel.Beta || updates.RunningVersion != nextBeta)
            throw new InvalidOperationException("The beta installer did not select its update channel.");
        if ((await updates.FindUpdateAsync(updates.Channel, feeds)).Update is not null)
            throw new InvalidOperationException("Beta offered an older stable release.");

        WriteFeed("win", newerStable);
        var (_, stableUpgrade) = await updates.FindUpdateAsync(updates.Channel, feeds);
        if (stableUpgrade is not { IsDowngrade: false } || stableUpgrade.TargetFullRelease.Version.ToString() != newerStable)
            throw new InvalidOperationException("Beta did not offer the final release of the installed beta version.");
        WriteFeed("win", nextStable);

        updates.SelectChannel(UpdateChannel.Stable);
        var (_, rollback) = await updates.FindUpdateAsync(updates.Channel, feeds);
        if (rollback is not { IsDowngrade: true } || rollback.TargetFullRelease.Version.ToString() != nextStable)
            throw new InvalidOperationException("Switching to Stable did not offer the latest stable package.");

        var installed = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            $"SnipNation Update Test {Guid.NewGuid():N}"));
        try
        {
            File.WriteAllBytes(Path.Combine(installed.FullName, "Update.exe"), []);
            File.WriteAllBytes(Path.Combine(folder, beta.FileName), []);
            var betaReady = new RecordingUpdateLocator(currentStable, folder, installed.FullName, "win", beta);
            updates = new UpdateService(betaReady, preferred: null);
            if (updates.ApplyPreparedUpdateOnLaunch() || await updates.ScheduleRestartAsync(beta, CancellationToken.None) ||
                betaReady.Started)
                throw new InvalidOperationException("Stable attempted to apply a cached beta.");

            updates.SelectChannel(UpdateChannel.Beta);
            using (UserSettings.OpenUpdateLock(FileShare.ReadWrite))
            {
                if (updates.ApplyPreparedUpdateOnLaunch() || betaReady.Started)
                    throw new InvalidOperationException("An automatic update started during MCP activity.");
            }
            if (!updates.ApplyPreparedUpdateOnLaunch() || !await updates.ScheduleRestartAsync(beta, CancellationToken.None) ||
                betaReady.Starts != 2 || betaReady.Probes != 1)
                throw new InvalidOperationException("The prepared beta did not launch the installed updater from both entry points.");

            var stablePackage = rollback.TargetFullRelease;
            File.WriteAllBytes(Path.Combine(folder, stablePackage.FileName), []);
            var oldStableInBeta = new RecordingUpdateLocator(nextBeta, folder, installed.FullName, "beta", stablePackage);
            updates = new UpdateService(oldStableInBeta, preferred: UpdateChannel.Beta);
            if (updates.ApplyPreparedUpdateOnLaunch() || await updates.ScheduleRestartAsync(stablePackage, CancellationToken.None) ||
                oldStableInBeta.Started)
                throw new InvalidOperationException("Beta applied an older stable release from disk.");

            await VerifyStableUpdateInBeta(folder, installed.FullName, stableUpgrade.TargetFullRelease, beta);
            var stableReady = new RecordingUpdateLocator(nextBeta, folder, installed.FullName, "beta", stablePackage, beta);
            updates = new UpdateService(stableReady, UpdateChannel.Stable, disabled.AutomaticUpdates);
            if (updates.ApplyPreparedUpdateOnLaunch() || stableReady.Started ||
                !await updates.ScheduleRestartAsync(stablePackage, CancellationToken.None) ||
                File.Exists(Path.Combine(folder, beta.FileName)))
                throw new InvalidOperationException("Disabling automatic updates did not preserve manual updates.");
            updates.AutomaticUpdates = true;
            if (!updates.ApplyPreparedUpdateOnLaunch() || stableReady.Starts != 2)
                throw new InvalidOperationException("The prepared stable release was not selected on the next launch.");

            var restricted = new RecordingUpdateLocator(currentStable, folder, installed.FullName, "win")
            {
                ProbeDenied = true
            };
            updates = new UpdateService(restricted, preferred: null);
            var states = new List<UpdateState>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await updates.RunAsync((_, state, _) => states.Add(state), timeout.Token);
            if (!states.SequenceEqual(new[] { UpdateState.Blocked }) || updates.CanInstallUpdates ||
                !updates.IsUpdaterBlocked || await updates.ScheduleRestartAsync(stablePackage, CancellationToken.None) ||
                restricted.Probes != 1 || restricted.Started)
                throw new InvalidOperationException("The update check did not stop after Windows denied the installed updater.");

            var restrictedAtApply = new RecordingUpdateLocator(currentStable, folder, installed.FullName, "win", stablePackage)
            {
                ApplyDenied = true
            };
            updates = new UpdateService(restrictedAtApply, preferred: null);
            if (updates.ApplyPreparedUpdateOnLaunch() || !updates.IsUpdaterBlocked || restrictedAtApply.Probes != 1 ||
                await updates.ScheduleRestartAsync(stablePackage, CancellationToken.None) || restrictedAtApply.Starts != 1)
                throw new InvalidOperationException("Windows denied the prepared update but a restart was scheduled or retried.");

            var temporary = Directory.CreateDirectory(Path.Combine(folder, "Temporary updater"));
            File.WriteAllBytes(Path.Combine(temporary.FullName, "Update.exe"), []);
            var tempUpdater = new RecordingUpdateLocator(currentStable, folder, temporary.FullName, "win", stablePackage);
            updates = new UpdateService(tempUpdater, preferred: null);
            if (updates.CanInstallUpdates || updates.ApplyPreparedUpdateOnLaunch() ||
                await updates.ScheduleRestartAsync(stablePackage, CancellationToken.None) || tempUpdater.Started || tempUpdater.Probes != 0)
                throw new InvalidOperationException("SnipNation tried to start an updater in the Windows temporary directory.");
        }
        finally
        {
            installed.Delete(recursive: true);
        }

        Console.WriteLine("Verified update channels, installed updater paths, and Windows execution denials.");

        void WriteFeed(string channel, string version)
        {
            var suffix = channel == "win" ? "" : $"-{channel}";
            var entry = new
            {
                PackageId = "SnipNation", Version = version, Type = "Full",
                FileName = $"SnipNation-{version}{suffix}-full.nupkg"
            };
            File.WriteAllText(Path.Combine(folder, $"releases.{channel}.json"), JsonSerializer.Serialize(new { Assets = new[] { entry } }));
        }
    }

    private static async Task VerifyStableUpdateInBeta(string folder, string installed, VelopackAsset stable, VelopackAsset beta)
    {
        const string preferencesName = "Preferences";
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\SnipNation");
        var saved = key.GetValue(preferencesName);
        var savedKind = saved is null ? RegistryValueKind.None : key.GetValueKind(preferencesName);
        try
        {
            var preferences = new AppPreferences(folder, null, Theme: AppTheme.Dark);
            if (!UserSettings.SavePreferences(preferences))
                throw new InvalidOperationException("Could not set the test update preferences.");

            File.WriteAllBytes(Path.Combine(folder, stable.FileName), []);
            var locator = new RecordingUpdateLocator("1.2.4-beta.1", folder, installed, "beta", stable, beta);
            var updates = new UpdateService(locator, preferred: null);
            if (!updates.ApplyPreparedUpdateOnLaunch() || !await updates.ScheduleRestartAsync(stable, CancellationToken.None) ||
                locator.Starts != 2 || !File.Exists(Path.Combine(folder, beta.FileName)))
                throw new InvalidOperationException("Beta did not apply the newer stable package from both entry points.");
            if (UserSettings.LoadPreferences() != (preferences with { UpdateChannel = UpdateChannel.Beta }))
                throw new InvalidOperationException("Moving from Beta to a stable version did not preserve the Beta preference and other settings.");
        }
        finally
        {
            if (saved is null)
                key.DeleteValue(preferencesName, throwOnMissingValue: false);
            else
                key.SetValue(preferencesName, saved, savedKind);
        }
    }

    private static void VerifyAutomaticUpdateNotice(IVelopackLocator locator)
    {
        const string notice = UserSettings.AutomaticUpdateFailureReported;
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\SnipNation");
        var saved = key.GetValue(notice);
        var savedKind = saved is null ? RegistryValueKind.None : key.GetValueKind(notice);
        try
        {
            key.DeleteValue(notice, throwOnMissingValue: false);
            var firstRun = new UpdateService(locator, preferred: null);
            var nextRun = new UpdateService(locator, preferred: null);
            if (!firstRun.ShouldNotifyAutomaticUpdateFailure() || firstRun.ShouldNotifyAutomaticUpdateFailure() ||
                nextRun.ShouldNotifyAutomaticUpdateFailure())
                throw new InvalidOperationException("The automatic update failure notice was missing or repeated.");
        }
        finally
        {
            if (saved is null)
                key.DeleteValue(notice, throwOnMissingValue: false);
            else
                key.SetValue(notice, saved, savedKind);
        }
        Console.WriteLine("Verified that automatic update failures are reported once across launches.");
    }

    private static void VerifyWindowSizes(CaptureFile capture, ToolPresets presets)
    {
        var name = $"WindowSizeTest-{Guid.NewGuid():N}";
        var editorName = $"{name}-Editor";
        try
        {
            var gallery = new GalleryWindow();
            UserSettings.RememberWindowSize(gallery, name);
            ShowForScreenshot(gallery);
            gallery.Width = 430;
            gallery.Height = 310;
            gallery.UpdateLayout();
            gallery.CloseForExit();

            var reopened = new GalleryWindow();
            UserSettings.RememberWindowSize(reopened, name);
            if (Math.Abs(reopened.Width - 430) > 2 || Math.Abs(reopened.Height - 310) > 2)
                throw new InvalidOperationException("The resized gallery dimensions were not restored.");
            reopened.CloseForExit();

            var original = Images.Read(capture.OriginalPath);
            var edits = CaptureStore.ReadEdits(capture);
            var editor = new EditorWindow(capture, original, edits, presets);
            UserSettings.RememberWindowSize(editor, editorName, constrainToPrimary: false);
            if (editor.Width <= 960 || editor.Height <= 660)
                throw new InvalidOperationException("The default editor window was not enlarged.");
            ShowForScreenshot(editor);
            var handle = new WindowInteropHelper(editor).Handle;
            var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
            if (!NativeMethods.GetWindowRect(handle, out var bounds) || bounds.Left < area.Left - 1 ||
                bounds.Top < area.Top - 1 || bounds.Right > area.Right + 1 || bounds.Bottom > area.Bottom + 1)
                throw new InvalidOperationException("The default editor window did not fit the screen work area.");
            editor.Width = 750;
            editor.Height = 470;
            editor.UpdateLayout();
            editor.Close();

            var reopenedEditor = new EditorWindow(capture, original, edits, presets);
            UserSettings.RememberWindowSize(reopenedEditor, editorName, constrainToPrimary: false);
            ShowForScreenshot(reopenedEditor);
            if (Math.Abs(reopenedEditor.ActualWidth - 750) > 2 || Math.Abs(reopenedEditor.ActualHeight - 470) > 2)
                throw new InvalidOperationException("The previously saved editor size was not restored.");
            reopenedEditor.Close();
        }
        finally
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\SnipNation", writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
            key?.DeleteValue(editorName, throwOnMissingValue: false);
        }
        Console.WriteLine("Verified default editor bounds and saved gallery and editor sizes.");
    }

    private sealed class RecordingUpdateLocator(string version, string folder, string root, string channel,
        params VelopackAsset[] packages) : TestVelopackLocator("SnipNation", version, folder,
        appDir: root, rootDir: root, updateExe: Path.Combine(root, "Update.exe"), channel), IProcessImpl
    {
        internal int Starts { get; private set; }
        internal int Probes { get; private set; }
        internal bool Started => Starts > 0;
        internal bool ProbeDenied { get; init; }
        internal bool ApplyDenied { get; init; }
        public override List<VelopackAsset> GetLocalPackages() => [.. packages];

        void IProcessImpl.StartProcess(string exePath, IEnumerable<string> args, string? workDir, bool showWindow)
        {
            var command = args.ToArray();
            if (exePath != UpdateExePath || workDir != RootAppDir)
                throw new InvalidOperationException("The updater did not start from its installed path.");
            if (command is ["--version"] && !showWindow)
            {
                Probes++;
                if (ProbeDenied)
                    throw new Win32Exception(1260);
                return;
            }
            if (!command.Contains("apply") || packages.Length == 0 ||
                !command.Contains(Path.Combine(PackagesDir!, packages[0].FileName)))
                throw new InvalidOperationException("The updater did not start with the expected package.");
            Starts++;
            if (ApplyDenied)
                throw new Win32Exception(577);
        }
    }

    private static void SavePresetPickers(CaptureFile capture, ToolPresets presets, string output,
        IEnumerable<AnnotationKind> kinds)
    {
        var edits = CaptureStore.ReadEdits(capture);
        var editor = new EditorWindow(capture, Images.Read(capture.OriginalPath), edits, presets);
        ShowForScreenshot(editor);
        var panel = (Border)editor.FindName("PresetPanel");
        var buttons = (UniformGrid)editor.FindName("PresetButtons");
        var viewport = (ScrollViewer)editor.FindName("Viewport");
        uint[] colors = [0xFFDE3749, 0xFF278747, 0xFFFFCF22, 0xFF2D70E8];
        foreach (var kind in kinds)
        {
            var tool = (RadioButton)editor.FindName($"{kind}Tool");
            tool.BringIntoView();
            editor.UpdateLayout();
            tool.IsChecked = true;
            tool.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (!panel.IsVisible || buttons.Children.Count != AnnotationPresetStore.SlotCount ||
                buttons.Children.Cast<Button>().Any(button => button.Content is not Image { Source: not null }))
                throw new InvalidOperationException($"The {kind} tool did not show twelve preset previews.");
            var firstIcon = (tool.Content as Image)?.Source
                ?? throw new InvalidOperationException($"The active {kind} tool did not show its preset icon.");

            if (kind == AnnotationKind.Control)
            {
                var styles = buttons.Children.Cast<Button>().Select(button => presets.Get(kind, (int)button.Tag)).ToArray();
                if (!styles.Select(style => style.Control!.Shape).SequenceEqual(Enum.GetValues<ControlShape>()) ||
                    styles.Any(style => style.Argb != 0xFF242424))
                    throw new InvalidOperationException("Windows controls should offer twelve different shapes in gray.");
            }
            else if (kind == AnnotationKind.Obscure)
            {
                var styles = buttons.Children.Cast<Button>().Select(button => presets.Get(kind, (int)button.Tag)).ToArray();
                if (styles.Distinct().Count() != styles.Length || styles.Select(style => style.Filter).Distinct().Count() != 6 ||
                    styles.Any(style => style.Filter == ObscureFilter.Cover) ||
                    !styles.Any(style => style is { Filter: ObscureFilter.Pixelate, Size: 2 }) ||
                    !styles.Any(style => style is { Filter: ObscureFilter.Pixelate, Size: 3 }))
                    throw new InvalidOperationException("The Obscure presets did not offer all six filters and small pixel blocks.");
            }
            else if (kind == AnnotationKind.Eraser)
            {
                var widths = buttons.Children.Cast<Button>().Select(button => presets.Get(kind, (int)button.Tag).Size);
                if (widths.Distinct().Count() != AnnotationPresetStore.SlotCount)
                    throw new InvalidOperationException("The Eraser presets did not offer twelve stroke widths.");
            }
            else
            {
                for (var position = 0; position < colors.Length; position++)
                {
                    var size = kind switch
                    {
                        AnnotationKind.Text or AnnotationKind.Number => 28,
                        AnnotationKind.SpeechBubble => 20,
                        AnnotationKind.Shape => 0,
                        _ => 4
                    };
                    var color = kind == AnnotationKind.Highlight ? (colors[position] & 0x00FFFFFF) | 0x73000000 : colors[position];
                    var index = (int)((Button)buttons.Children[position]).Tag;
                    if (presets.Get(kind, index) != new AnnotationStyle(color, size) || AnnotationPresetStore.IsEditable(index))
                        throw new InvalidOperationException($"The {kind} tool is missing its basic style in position {position + 1}.");
                }
            }
            CheckPickerBounds();

            var file = kind switch
            {
                AnnotationKind.Arrow => "presets-arrow.png",
                AnnotationKind.Highlight => "presets-highlight.png",
                AnnotationKind.Text => "presets-text.png",
                AnnotationKind.Frame => "presets-frame.png",
                AnnotationKind.Shape => "presets-shapes.png",
                AnnotationKind.Number => "presets-number.png",
                AnnotationKind.Obscure => "presets-obscure.png",
                AnnotationKind.Control => "presets-controls.png",
                AnnotationKind.SpeechBubble => "presets-speech-bubble.png",
                AnnotationKind.Eraser => "presets-eraser.png",
                _ => null
            };
            if (file is not null)
                SaveView(editor, output, file);

            ((Button)buttons.Children[buttons.Children.Count - 1]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (panel.IsVisible)
                throw new InvalidOperationException($"The {kind} preset picker stayed open after selection.");
            if (tool.Content is not Image { Source: not null } active || ReferenceEquals(firstIcon, active.Source))
                throw new InvalidOperationException($"Changing the {kind} preset did not update its toolbar icon.");
            if (kind == AnnotationKind.Highlight && (active.Source is not DrawingImage { Drawing: DrawingGroup highlight } ||
                highlight.Children.OfType<DrawingGroup>().Single().Children.OfType<GeometryDrawing>().Single().Geometry !=
                    SvgIconExtension.GetIcon("highlight")))
                throw new InvalidOperationException("The active Highlighter preset did not keep its tool icon.");
            ((RadioButton)editor.FindName("SelectTool")).IsChecked = true;
            if (tool.Content is not Geometry)
                throw new InvalidOperationException($"The inactive {kind} tool did not restore its default icon.");

            if (kind is AnnotationKind.Frame or AnnotationKind.Number or AnnotationKind.Shape)
            {
                var mark = edits.Edits.Annotations.First(annotation => annotation.Kind == kind);
                var settings = new AnnotationStyleDialog(editor, mark);
                if (settings.SelectedStyle != mark.Style || settings.Number != mark.Number)
                    throw new InvalidOperationException($"The {kind} settings did not load the saved annotation.");
                settings.Close();
            }
        }

        editor.Width = editor.MinWidth;
        editor.Height = editor.MinHeight;
        editor.UpdateLayout();
        var arrow = (RadioButton)editor.FindName("ArrowTool");
        arrow.BringIntoView();
        editor.UpdateLayout();
        arrow.IsChecked = true;
        arrow.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        CheckPickerBounds();
        editor.Close();

        void CheckPickerBounds()
        {
            editor.UpdateLayout();
            var origin = panel.TranslatePoint(new Point(), viewport);
            if (!panel.IsVisible || origin.X < 0 || origin.Y < 0 || origin.X + panel.ActualWidth > viewport.ActualWidth ||
                origin.Y + panel.ActualHeight > viewport.ActualHeight)
                throw new InvalidOperationException("The preset picker overlaps the editor controls.");
        }
    }

    private static Window ShowDocument(BitmapSource page)
    {
        var workArea = SystemParameters.WorkArea;
        var width = Math.Min(page.PixelWidth, workArea.Width * 0.66);
        var document = new Window
        {
            Title = "Lorem ipsum",
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = workArea.Left + workArea.Width * 0.055,
            Top = workArea.Top + workArea.Height * 0.075,
            Width = Math.Round(width),
            Height = Math.Round(width * page.PixelHeight / page.PixelWidth) + 32,
            ResizeMode = ResizeMode.NoResize,
            Background = Paper,
            Content = new Image { Source = page }
        };
        document.ShowInTaskbar = false;
        document.Show();
        return document;
    }

    private static async Task SaveDesktop(Window window, string output, string file)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var handle = new WindowInteropHelper(window).Handle;
        var name = window is GalleryWindow ? "SnipNation gallery" : "SnipNation editor";
        const int attempts = 12;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            await Task.Delay(450);
            var problem = VisibilityProblem(FindWindow("Shell_TrayWnd", null), "Windows taskbar", out var taskbar)
                ?? VisibilityProblem(handle, name, out _);
            if (problem is null)
            {
                var primary = DesktopSnapshot.Take().Frames.Single(frame => frame.Bounds.Contains(taskbar));
                SaveImage(primary.Image, output, file);
                return;
            }
            if (attempt == attempts)
                throw new InvalidOperationException(problem);
        }
    }

    private static string? VisibilityProblem(nint handle, string name, out PixelPoint center)
    {
        center = default;
        if (handle == 0 || !NativeMethods.IsWindowVisible(handle) || !NativeMethods.GetWindowRect(handle, out var bounds))
            return $"The {name} is unavailable.";

        center = new PixelPoint(bounds.Left + (bounds.Right - bounds.Left) / 2,
            bounds.Top + (bounds.Bottom - bounds.Top) / 2);
        var screenPoint = new NativeMethods.NativePoint { X = center.X, Y = center.Y };
        var topWindow = NativeMethods.TopLevelWindowAt(screenPoint);
        if (topWindow == handle)
            return null;

        var windowClass = new StringBuilder(256);
        NativeMethods.GetClassName(topWindow, windowClass, windowClass.Capacity);
        return $"The {name} is covered by another window ({windowClass}).";
    }

    private static void SaveExcerpt(CaptureStore store, BitmapSource page, PixelRect bounds) =>
        store.SaveCapture(stream => Images.SavePng(Images.Crop(page, bounds), stream));

    private static void VerifyJpeg(CaptureFile capture)
    {
        var edits = CaptureStore.LoadEdits(capture);
        var image = Images.Compose(Images.Crop(Images.Read(capture.OriginalPath), edits.Crop), edits.Annotations);
        using var stream = new MemoryStream();
        Images.SaveJpeg(image, stream);
        stream.Position = 0;
        var jpeg = new JpegBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Single();
        if (jpeg.PixelWidth != image.PixelWidth || jpeg.PixelHeight != image.PixelHeight)
            throw new InvalidOperationException("The JPEG export dimensions do not match the edited screenshot.");
        Console.WriteLine($"Verified JPEG export of the cropped and annotated screenshot ({jpeg.PixelWidth} x {jpeg.PixelHeight}).");
    }

    private static void SaveCaptureOverlay(BitmapSource example, string output)
    {
        var bounds = new PixelRect(0, 0, 884, 536);
        var window = new PixelRect(62, 44, PageWidth, PageHeight);
        var background = new DrawingVisual();
        using (var drawing = background.RenderOpen())
        {
            drawing.DrawRectangle(Brand.BrushFor("MutedInkBrush"), null, new Rect(0, 0, bounds.Width, bounds.Height));
            drawing.DrawImage(example, new Rect(window.X, window.Y, window.Width, window.Height));
        }

        var selection = new CaptureSelection(bounds, [window]);
        var cursor = new PixelPoint(window.X + 370, window.Y + 204);
        selection.Move(cursor);
        var overlay = new CaptureOverlay(new MonitorFrame(bounds, Render(background, bounds.Width, bounds.Height)));
        overlay.DrawSelection(selection.Highlight, cursor);
        ShowForScreenshot(overlay);
        SaveView(overlay, output, "capture.png");

        selection.Press(new PixelPoint(window.X + 58, window.Y + 105), 4);
        cursor = new PixelPoint(window.X + 704, window.Y + 280);
        selection.Move(cursor);
        overlay.DrawSelection(selection.Highlight, cursor);
        SaveView(overlay, output, "capture-region.png");
        overlay.Close();
    }

    private static BitmapSource DocumentPage(string heading, Brush? paper = null)
    {
        var image = new DrawingVisual();
        using (var drawing = image.RenderOpen())
        {
            var ink = new SolidColorBrush(Color.FromRgb(43, 55, 75));
            var title = new SolidColorBrush(Color.FromRgb(107, 58, 70));
            var rule = new SolidColorBrush(Color.FromRgb(199, 182, 167));
            drawing.DrawRectangle(paper ?? Paper, null, new Rect(0, 0, PageWidth, PageHeight));
            WriteText(drawing, heading, 35, title, 44, FontWeights.Bold);
            drawing.DrawLine(new Pen(rule, 1), new Point(62, 100), new Point(698, 100));
            WriteText(drawing, "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.",
                19, ink, 120, FontWeights.Normal);
            WriteText(drawing, "Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat.",
                19, ink, 216, FontWeights.Normal);
            WriteText(drawing, "Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur.",
                19, ink, 304, FontWeights.Normal);
        }

        return Render(image, PageWidth, PageHeight);
    }

    private static void WriteText(DrawingContext drawing, string text, int size, Brush brush, double y, FontWeight weight)
    {
        var font = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, weight, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, size, brush, 1)
        {
            MaxTextWidth = 636,
            LineHeight = 27
        };
        drawing.DrawText(formatted, new Point(62, y));
    }

    private static void ShowForScreenshot(Window window, bool activate = false)
    {
        window.ShowActivated = activate;
        window.ShowInTaskbar = activate;
        window.Show();
        window.Dispatcher.Invoke(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
    }

    private static void SaveView(Window window, string output, string file)
    {
        window.Dispatcher.Invoke(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        var view = (FrameworkElement)window.Content;
        var bitmap = Render(view, (int)Math.Ceiling(view.ActualWidth), (int)Math.Ceiling(view.ActualHeight));
        SaveImage(bitmap, output, file);
    }

    private static void SaveImage(BitmapSource bitmap, string output, string file)
    {
        using var stream = File.Create(Path.Combine(output, file));
        Images.SavePng(bitmap, stream);
        Console.WriteLine($"Created {file} ({bitmap.PixelWidth} x {bitmap.PixelHeight}).");
    }

    private static RenderTargetBitmap Render(Visual view, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        return bitmap;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string? windowName);
}
