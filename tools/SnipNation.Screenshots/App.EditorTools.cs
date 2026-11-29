using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Gallery;
using SnipNation.Imaging;
using SnipNation.Windows;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
    private static async Task SaveEditorTools(BitmapSource page, CaptureStore store, ToolPresets presets,
        string output, bool testInput)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var blur = new Annotation(AnnotationKind.Obscure, [new(312, 115), new(637, 175)], 0xFF000000, 12,
            Filter: ObscureFilter.Blur, PresetIndex: 1);
        var pixelate = blur with { Points = [new(112, 211), new(433, 276)], Filter = ObscureFilter.Pixelate, PresetIndex = 5 };
        var cover = blur with { Points = [new(488, 300), new(646, 342)], Argb = 0x662D70E8, Filter = ObscureFilter.Cover };
        CaptureStore.SaveEdits(capture, new CaptureEdits([blur, pixelate, cover]));
        VerifyFilters(page, blur, cover);

        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor, activate: true);
        const int textPosition = 8;
        var textPreset = AnnotationPresetStore.IndexAt(textPosition);
        var textTool = (RadioButton)editor.FindName("TextTool");
        textTool.IsChecked = true;
        textTool.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var buttons = (UniformGrid)editor.FindName("PresetButtons");
        ((Button)buttons.Children[textPosition]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        editor.StartInlineText(presets.Get(AnnotationKind.Text, textPreset)
            .CreateAnnotation(AnnotationKind.Text, [new(63, 384)], textPreset));
        var text = (TextBox)editor.FindName("InlineText");
        text.Text = "Summarize this section.";
        text.CaretIndex = text.Text.Length;
        if (!text.IsKeyboardFocused)
            throw new InvalidOperationException("Inline text editing did not focus the image textbox.");
        SaveView(editor, output, "editor-inline-text.png");
        editor.FinishInlineText(apply: true);
        Click(editor, "SaveButton");
        if (CaptureStore.LoadEdits(capture).Annotations[^1] is not
            { Text: "Summarize this section.", Outline: true, Font: AnnotationFont.Serif })
            throw new InvalidOperationException("Inline text did not save with its selected style.");

        ((ToggleButton)editor.FindName("CropButton")).IsChecked = true;
        if (testInput)
        {
            var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
            await DragCropCorner(surface);
        }
        SaveView(editor, output, "editor-crop.png");
        Click(editor, "ApplyCropButton");
        Click(editor, "SaveButton");
        editor.Close();
        if (testInput && (CaptureStore.LoadEdits(capture).Crop is not { } crop ||
            Math.Abs(crop.X - 24) > 2 || Math.Abs(crop.Y - 22) > 2 || crop.Right != PageWidth || crop.Bottom != PageHeight))
            throw new InvalidOperationException("Dragging a crop corner did not trim the screenshot from that corner.");

        SavePresetPickers(capture, presets, output, [AnnotationKind.Obscure]);
        VerifyElementTransforms(blur);
        Console.WriteLine("Verified inline text, crop controls, element transforms, and all three obscuring filters.");
    }

    private static async Task DragCropCorner(EditorSurface surface)
    {
        var original = NativeMethods.GetCursorPos(out var cursor);
        MoveTo(new Point(2, 2));
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            mouse_event(0x0002, 0, 0, 0, 0);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            MoveTo(new Point(26, 24));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        finally
        {
            mouse_event(0x0004, 0, 0, 0, 0);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (original)
                SetCursorPos(cursor.X, cursor.Y);
        }

        void MoveTo(Point point)
        {
            var screen = surface.PointToScreen(point);
            if (!SetCursorPos((int)Math.Round(screen.X), (int)Math.Round(screen.Y)))
                throw new InvalidOperationException("Could not move the cursor to test the crop handle.");
        }
    }

    private static void VerifyFilters(BitmapSource page, Annotation blur, Annotation cover)
    {
        var pixelate = blur with { Filter = ObscureFilter.Pixelate };
        var blurred = Images.Compose(page, [blur]);
        var pixelated = Images.Compose(page, [pixelate]);
        var covered = Images.Compose(page, [cover, blur with { Points = cover.Points }]);
        var outside = new Int32Rect(40, 40, 1, 1);
        var visibleDifference = Enumerable.Range(315, 80).Any(x =>
        {
            var sample = new Int32Rect(x, 134, 1, 1);
            var source = ReadPixel(page, sample);
            var smooth = ReadPixel(blurred, sample);
            var blocks = ReadPixel(pixelated, sample);
            return !smooth.SequenceEqual(source) && !blocks.SequenceEqual(source) && !smooth.SequenceEqual(blocks);
        });
        if (!visibleDifference || !ReadPixel(blurred, outside).SequenceEqual(ReadPixel(page, outside)) ||
            !ReadPixel(covered, new Int32Rect(500, 320, 1, 1)).SequenceEqual(new byte[] { 0xE8, 0x70, 0x2D, 0xFF }))
            throw new InvalidOperationException("The filtered image is missing a clipped blur, pixelation, or solid cover.");
    }

    private static void VerifyElementTransforms(Annotation annotation)
    {
        var local = AnnotationGraphics.CreateLocal(annotation).Bounds;
        var center = local.TopLeft + new Vector(local.Width / 2, local.Height / 2);
        var rotated = ElementTransform.Drag(annotation, ElementHandle.Rotate, center - new Vector(0, 30),
            center + new Vector(30, 0), keepAspect: false);
        var placement = AnnotationGraphics.Placement(rotated);
        var corner = placement.Transform(local.BottomRight);
        var resized = ElementTransform.Drag(rotated, ElementHandle.BottomRight, corner,
            corner + placement.Transform(new Vector(28, 10)), keepAspect: false);
        var resizedPlacement = AnnotationGraphics.Placement(resized);
        if (rotated.Transform is null || resized.Transform == rotated.Transform || resized.Style != annotation.Style ||
            ElementTransform.HitHandle(rotated, corner, 1) != ElementHandle.BottomRight ||
            (placement.Transform(local.TopLeft) - resizedPlacement.Transform(local.TopLeft)).Length > 0.01 ||
            !AnnotationGraphics.HitTest(resized.Offset(40, -20), resizedPlacement.Transform(center) + new Vector(40, -20), 0))
            throw new InvalidOperationException("An annotation's rotation, resize, or move lost its selection geometry.");
    }

    private static async Task SaveStyleOptions(CaptureFile capture, ToolPresets presets, string output)
    {
        var document = CaptureStore.ReadEdits(capture);
        var arrow = document.Edits.Annotations.First(mark => mark.Kind == AnnotationKind.Arrow);
        var owner = new EditorWindow(capture, Images.Read(capture.OriginalPath), document, presets);
        ShowForScreenshot(owner);
        var dialog = new AnnotationStyleDialog(owner, arrow);
        ShowForScreenshot(dialog, activate: true);
        var shapes = (ComboBox)dialog.FindName("ArrowShapeBox");
        if (shapes.Items.Count != Enum.GetValues<ArrowheadStyle>().Length ||
            shapes.Items.OfType<ComboBoxItem>().Any(item => item.ContentTemplate is null))
            throw new InvalidOperationException("The arrow shape options are missing their previews.");
        shapes.Focus();
        shapes.IsDropDownOpen = true;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(150);
        var popup = (Popup)shapes.Template.FindName("PART_Popup", shapes);
        if (popup.Child is not FrameworkElement options || !popup.IsOpen ||
            !NativeMethods.GetWindowRect(new WindowInteropHelper(dialog).Handle, out var window))
            throw new InvalidOperationException("The arrow shape picker could not be captured.");

        var origin = options.PointToScreen(new Point());
        var end = options.PointToScreen(new Point(options.ActualWidth, options.ActualHeight));
        var bounds = PixelRect.FromEdges(Math.Min(window.Left, (int)Math.Floor(origin.X)),
            Math.Min(window.Top, (int)Math.Floor(origin.Y)), Math.Max(window.Right, (int)Math.Ceiling(end.X)),
            Math.Max(window.Bottom, (int)Math.Ceiling(end.Y)));
        SaveImage(DesktopSnapshot.Take().Crop(bounds), output, "tool-settings.png");
        dialog.Close();
        owner.Close();
    }

    private static void VerifyGallery(GalleryWindow gallery, IReadOnlyList<CaptureFile> recent)
    {
        var list = (ListBox)gallery.FindName("PreviewList");
        var settingsOpened = false;
        var checkRequested = false;
        CaptureFile? selected = null;
        gallery.SettingsRequested += () => settingsOpened = true;
        gallery.UpdateCheckRequested += () => checkRequested = true;
        gallery.EditRequested += capture => selected = capture;
        list.SelectedIndex = list.Items.Count - 1;
        ((MenuItem)list.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Click(gallery, "SettingsButton");
        Click(gallery, "CheckUpdatesButton");
        if (list.Items.Count != recent.Count || selected != recent[0] || !settingsOpened || !checkRequested)
            throw new InvalidOperationException("The gallery did not show the newest screenshot last or route its footer actions.");
        list.SelectedIndex = -1;
    }

    private static async Task VerifyPrintScreen()
    {
        using var competing = new HwndSource(new HwndSourceParameters("Print Screen test") { ParentWindow = new nint(-3) });
        var competingPresses = 0;
        competing.AddHook((nint hwnd, int message, nint wParam, nint lParam, ref bool handled) =>
        {
            if (message == NativeMethods.HotkeyMessage)
                competingPresses++;
            return 0;
        });
        if (!NativeMethods.RegisterHotKey(competing.Handle, 1, 0, NativeMethods.PrintScreen))
            throw new InvalidOperationException("Could not assign Print Screen to the test window.");

        try
        {
            using var hotkey = new GlobalHotkey();
            var received = 0;
            hotkey.Pressed += () => received++;
            if (!hotkey.TryRegister(CaptureShortcut.Print) || !hotkey.TryRegister(CaptureShortcut.Print, renew: true))
                throw new InvalidOperationException("SnipNation could not claim or renew Print Screen.");

            const uint extendedKey = 0x0001;
            const uint keyUp = 0x0002;
            var sendKeys = Task.Run(() =>
            {
                keybd_event((byte)NativeMethods.PrintScreen, 0, extendedKey, 0);
                keybd_event((byte)NativeMethods.PrintScreen, 0, extendedKey, 0);
                keybd_event((byte)NativeMethods.PrintScreen, 0, extendedKey | keyUp, 0);
            });
            // Leave the editor dispatcher busy longer than the Windows keyboard hook timeout.
            Thread.Sleep(1200);
            await sendKeys;
            await Task.Delay(250);
            if (received != 1 || competingPresses != 0)
                throw new InvalidOperationException("Print Screen did not trigger exactly one capture ahead of the existing hotkey.");
        }
        finally
        {
            NativeMethods.UnregisterHotKey(competing.Handle, 1);
        }
        Console.WriteLine("Verified Print Screen registration and renewal ahead of a competing Windows shortcut.");
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int x, int y, uint data, nuint extraInfo);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scanCode, uint flags, nuint extraInfo);
}
