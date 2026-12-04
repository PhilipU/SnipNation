using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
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
            Filter: ObscureFilter.GaussianBlur, PresetIndex: 2);
        var pixelate = blur with { Points = [new(112, 211), new(433, 276)], Filter = ObscureFilter.Pixelate, PresetIndex = 5 };
        var horizontal = blur with { Points = [new(488, 300), new(646, 342)], Filter = ObscureFilter.HorizontalBlur, PresetIndex = 6 };
        CaptureStore.SaveEdits(capture, new CaptureEdits([blur, pixelate, horizontal]));
        VerifyFilters(page, blur, horizontal with { Argb = 0xFF2D70E8, Filter = ObscureFilter.Cover });

        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor, activate: true);
        VerifyObscureOptions(editor, pixelate);
        VerifyPresetScaling(store.DirectoryPath);
        if (testInput)
            await VerifyZoomShortcuts(editor);
        const int textPosition = 8;
        var textPreset = AnnotationPresetStore.IndexAt(textPosition);
        var textTool = (RadioButton)editor.FindName("TextTool");
        textTool.IsChecked = true;
        textTool.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var buttons = (UniformGrid)editor.FindName("PresetButtons");
        ((Button)buttons.Children[textPosition]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        editor.StartInlineText(presets.Get(AnnotationKind.Text, textPreset)
            .CreateAnnotation(AnnotationKind.Text, [new(63, 364)], textPreset) with { TextWidth = 430, TextHeight = 60 });
        var text = (TextBox)editor.FindName("InlineText");
        text.Text = "Summarize this section.";
        text.CaretIndex = text.Text.Length;
        if (!text.IsKeyboardFocused)
            throw new InvalidOperationException("Inline text editing did not focus the image textbox.");
        SaveView(editor, output, "editor-inline-text.png");
        if (testInput)
        {
            var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
            await ClickCanvas(surface, new Point(380, 200));
            if (text.IsVisible || ((RadioButton)editor.FindName("SelectTool")).IsChecked != true)
                throw new InvalidOperationException("Clicking outside inline text did not activate the selection tool.");
        }
        else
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
        Console.WriteLine("Verified inline text, crop controls, zoom, element transforms, and obscuring filters.");
    }

    private static async Task VerifyZoomShortcuts(EditorWindow editor)
    {
        var openRequested = false;
        editor.OpenImageRequested += () => openRequested = true;
        Click(editor, "OpenImageButton");
        if (!openRequested)
            throw new InvalidOperationException("The editor did not route Open image.");

        var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
        var viewport = (ScrollViewer)editor.FindName("Viewport");
        var zoomCanvas = (FrameworkElement)editor.FindName("ZoomCanvas");
        var focusPoint = new Point(24, 24);
        await DragLeftMouse(surface, focusPoint, focusPoint);
        surface.Focus();
        if (!editor.IsKeyboardFocusWithin)
            throw new InvalidOperationException($"The editor did not receive keyboard focus after a click. " +
                $"Editor active: {editor.IsActive}. Focused element: {Keyboard.FocusedElement?.GetType().Name ?? "none"}.");
        var zoom = (TextBlock)editor.FindName("ZoomText");
        var original = zoom.Text;
        await PressZoom(0x6B);
        if (zoom.Text == original)
            throw new InvalidOperationException("Ctrl+Plus on the numeric keypad did not zoom in.");
        await PressZoom(0x6D);
        if (zoom.Text != original)
            throw new InvalidOperationException("Ctrl+Minus on the numeric keypad did not zoom out.");
        await PressZoom(0xBB, shift: true);
        if (zoom.Text == original)
            throw new InvalidOperationException("Ctrl+Plus on the main keyboard did not zoom in.");
        await PressZoom(0xBD);
        if (zoom.Text != original)
            throw new InvalidOperationException("Ctrl+Minus on the main keyboard did not zoom out.");
        await MoveMouse(surface, new Point(surface.Width / 2, surface.Height / 2));
        await TurnWheel(120);
        if (zoom.Text == original)
            throw new InvalidOperationException("The mouse wheel did not zoom over the editor image.");
        await TurnWheel(-120);
        if (zoom.Text != original)
            throw new InvalidOperationException("The mouse wheel did not restore the previous zoom.");

        var leftEdge = surface.TranslatePoint(new Point(0, surface.Height / 2), viewport);
        await MoveMouse(viewport, new Point(leftEdge.X / 2, leftEdge.Y));
        await TurnWheel(120);
        if (zoom.Text == original)
            throw new InvalidOperationException("The mouse wheel did not zoom over the empty editor canvas.");
        await TurnWheel(-120);
        if (zoom.Text != original)
            throw new InvalidOperationException("Zooming out from the empty editor canvas did not restore the previous zoom.");

        await MoveMouse(surface, new Point(surface.Width / 2, surface.Height / 2));
        await TurnWheel(480);
        viewport.ScrollToHorizontalOffset(viewport.ScrollableWidth / 2);
        viewport.ScrollToVerticalOffset(viewport.ScrollableHeight / 2);
        viewport.UpdateLayout();
        if (viewport.HorizontalOffset <= 0 || viewport.VerticalOffset <= 0)
            throw new InvalidOperationException("Could not scroll the editor image to test anchored zoom.");
        await MoveMouse(viewport, new Point(viewport.ViewportWidth * 0.65, viewport.ViewportHeight * 0.38));
        if (!NativeMethods.GetCursorPos(out var cursor))
            throw new InvalidOperationException("Could not read the pointer position for the zoom test.");
        var anchor = new Point(cursor.X, cursor.Y);
        var point = surface.PointFromScreen(anchor);
        var offset = new Point(viewport.HorizontalOffset, viewport.VerticalOffset);
        await TurnWheel(120);
        VerifyAnchor();
        await TurnWheel(-120);
        VerifyAnchor();
        await TurnWheel(-480);
        if (zoom.Text != original)
            throw new InvalidOperationException("The mouse wheel did not return to the initial zoom.");
        Console.WriteLine("Verified pointer-centered wheel zoom on the image and wheel zoom from the surrounding canvas.");

        void VerifyAnchor()
        {
            var actual = surface.PointToScreen(point);
            if ((actual - anchor).Length > 2)
                throw new InvalidOperationException(
                    $"Mouse wheel zoom moved the image point from {anchor} to {actual} at {zoom.Text}. " +
                    $"Scroll offsets changed from {offset} to {viewport.HorizontalOffset},{viewport.VerticalOffset}.");
        }

        async Task TurnWheel(int delta)
        {
            if (!NativeMethods.GetCursorPos(out var location))
                throw new InvalidOperationException("Could not read the pointer before sending wheel input.");
            var screen = new Point(location.X, location.Y);
            var deadline = Environment.TickCount64 + 3000;
            while (!zoomCanvas.IsMouseOver || (zoomCanvas.PointToScreen(Mouse.GetPosition(zoomCanvas)) - screen).Length > 1)
            {
                if (Environment.TickCount64 >= deadline)
                    throw new InvalidOperationException("The editor did not receive the mouse move before wheel input.");
                await Task.Delay(15);
            }

            var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            MouseWheelEventHandler onWheel = (_, args) =>
            {
                if (args.Delta == delta && args.Handled)
                    received.TrySetResult();
            };
            zoomCanvas.AddHandler(Mouse.PreviewMouseWheelEvent, onWheel, handledEventsToo: true);
            try
            {
                mouse_event(0x0800, 0, 0, unchecked((uint)delta), 0);
                await received.Task.WaitAsync(TimeSpan.FromSeconds(3));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
            catch (TimeoutException error)
            {
                throw new InvalidOperationException($"The editor did not handle wheel input with delta {delta}.", error);
            }
            finally
            {
                zoomCanvas.RemoveHandler(Mouse.PreviewMouseWheelEvent, onWheel);
            }
        }

        async Task PressZoom(byte key, bool shift = false)
        {
            var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var expected = KeyInterop.KeyFromVirtualKey(key);
            var lastKey = Key.None;
            var modifiers = ModifierKeys.None;
            KeyEventHandler onKey = (_, args) =>
            {
                lastKey = args.Key;
                modifiers = Keyboard.Modifiers;
                if (args.Key == expected && args.Handled)
                    received.TrySetResult();
            };
            editor.AddHandler(Keyboard.PreviewKeyDownEvent, onKey, handledEventsToo: true);
            try
            {
                keybd_event(0x11, 0, 0, 0);
                if (shift)
                    keybd_event(0x10, 0, 0, 0);
                keybd_event(key, 0, 0, 0);
                await received.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (TimeoutException error)
            {
                throw new InvalidOperationException($"The editor did not handle {expected} for zoom. " +
                    $"Last key was {lastKey} with {modifiers}. Editor active: {editor.IsActive}. " +
                    $"Image focused: {surface.IsKeyboardFocused}.", error);
            }
            finally
            {
                keybd_event(key, 0, 2, 0);
                if (shift)
                    keybd_event(0x10, 0, 2, 0);
                keybd_event(0x11, 0, 2, 0);
                editor.RemoveHandler(Keyboard.PreviewKeyDownEvent, onKey);
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    private static async Task VerifyDrawingGestures(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var line = presets.Get(AnnotationKind.Line, 0).CreateAnnotation(AnnotationKind.Line,
            [new(80, 100), new(220, 100)], 0);
        CaptureStore.SaveEdits(capture, new CaptureEdits([line]));
        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor, activate: true);
        var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
        var highlight = (RadioButton)editor.FindName("HighlightTool");
        var select = (RadioButton)editor.FindName("SelectTool");
        var lineMiddle = new Point(150, 100);
        var lineOnly = new Point(110, 100);
        highlight.IsChecked = true;

        await ClickCanvas(surface, lineMiddle);
        if (select.IsChecked != true)
            throw new InvalidOperationException("Clicking an existing element did not activate Select.");
        await PressDelete();
        if (SaveAnnotations().Length != 0)
            throw new InvalidOperationException("Clicking an existing element with Highlight active did not select it.");
        Click(editor, "UndoButton");

        highlight.IsChecked = true;
        await DragCanvas(lineMiddle, new Point(240, 150));
        if (SaveAnnotations() is not [{ Kind: AnnotationKind.Line }, { Kind: AnnotationKind.Highlight }])
            throw new InvalidOperationException("Dragging from an existing element did not draw a highlight.");

        var menu = surface.ContextMenu;
        await ClickCanvas(surface, lineOnly, right: true);
        if (!menu.IsOpen || select.IsChecked != true ||
            menu.Items[2] is not MenuItem { Header: "Remove", Icon: not null } remove)
            throw new InvalidOperationException("The element context menu did not offer Remove after switching to Select.");
        await PressDelete();
        if (menu.IsOpen || SaveAnnotations() is not [{ Kind: AnnotationKind.Highlight }])
            throw new InvalidOperationException("Delete did not remove the selection while the context menu was open.");

        Click(editor, "UndoButton");
        await ClickCanvas(surface, lineOnly, right: true);
        remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (SaveAnnotations() is not [{ Kind: AnnotationKind.Highlight }])
            throw new InvalidOperationException("Remove did not delete the selected element.");

        ((RadioButton)editor.FindName("ArrowTool")).IsChecked = true;
        await DragCanvas(new Point(330, 215), new Point(475, 311), modifier: 0x10);
        var arrow = SaveAnnotations()[^1];
        var dx = arrow.Points[1].X - arrow.Points[0].X;
        var dy = arrow.Points[1].Y - arrow.Points[0].Y;
        if (arrow.Kind != AnnotationKind.Arrow || Math.Abs(dx - dy) > 0.01 || dx <= 0)
            throw new InvalidOperationException("Holding Shift did not snap the arrow to 45 degrees.");

        ((RadioButton)editor.FindName("SelectTool")).IsChecked = true;
        await ClickCanvas(surface, new Point(arrow.Points[0].X, arrow.Points[0].Y));
        var end = new Point(arrow.Points[1].X, arrow.Points[1].Y);
        await DragCanvas(end, end + new Vector(35, -56));
        var changed = SaveAnnotations()[^1];
        if (changed.Points[0] != arrow.Points[0] || changed.Style != arrow.Style ||
            Math.Abs(changed.Points[1].X - end.X - 35) > 2 || Math.Abs(changed.Points[1].Y - end.Y + 56) > 2)
            throw new InvalidOperationException("Dragging an arrow endpoint did not keep the other end and the style fixed.");

        var box = AnnotationGraphics.CreateLocal(SaveAnnotations()[0]).Bounds;
        await ClickCanvas(surface, new Point(box.X + box.Width / 2, box.Y + box.Height / 2));
        await DragCanvas(box.BottomRight, box.BottomRight + new Vector(40, 5));
        var proportional = AnnotationGraphics.Placement(SaveAnnotations()[0]);
        if (proportional.M11 <= 1 || Math.Abs(proportional.M11 - proportional.M22) > 0.01)
            throw new InvalidOperationException("Resizing without a modifier did not preserve proportions.");
        var corner = proportional.Transform(box.BottomRight);
        await DragCanvas(corner, corner + new Vector(40, 5), modifier: 0x11);
        var free = AnnotationGraphics.Placement(SaveAnnotations()[0]);
        if (free.M11 <= proportional.M11 || Math.Abs(free.M11 - free.M22) < 0.05)
            throw new InvalidOperationException("Holding Ctrl did not unlock proportional resizing.");
        editor.Close();
        Console.WriteLine("Verified click selection, both removal actions, angle snapping, and endpoint dragging.");

        Annotation[] SaveAnnotations()
        {
            Click(editor, "SaveButton");
            return CaptureStore.LoadEdits(capture).Annotations;
        }

        async Task DragCanvas(Point start, Point end, byte modifier = 0)
        {
            await MoveMouse(surface, start);
            if (modifier != 0)
                keybd_event(modifier, 0, 0, 0);
            mouse_event(0x0002, 0, 0, 0, 0);
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await MoveMouse(surface, end);
            }
            finally
            {
                mouse_event(0x0004, 0, 0, 0, 0);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (modifier != 0)
                {
                    keybd_event(modifier, 0, 2, 0);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
            }
        }

        static async Task PressDelete()
        {
            keybd_event(0x2E, 0, 1, 0);
            keybd_event(0x2E, 0, 3, 0);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    private static async Task ClickCanvas(FrameworkElement surface, Point point, bool right = false)
    {
        await MoveMouse(surface, point);
        mouse_event(right ? 0x0008u : 0x0002u, 0, 0, 0, 0);
        mouse_event(right ? 0x0010u : 0x0004u, 0, 0, 0, 0);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static async Task DragLeftMouse(FrameworkElement target, Point start, Point end,
        Action? beforeRelease = null, bool preview = false)
    {
        await MoveMouse(target, start);
        try
        {
            await SendButton(preview ? Mouse.PreviewMouseDownEvent : Mouse.MouseDownEvent, 0x0002);
            if (end != start)
                await MoveMouse(target, end);
            beforeRelease?.Invoke();
        }
        finally
        {
            await SendButton(preview ? Mouse.PreviewMouseUpEvent : Mouse.MouseUpEvent, 0x0004);
        }

        async Task SendButton(RoutedEvent input, uint flags)
        {
            var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            MouseButtonEventHandler handler = (_, _) => received.TrySetResult();
            target.AddHandler(input, handler, handledEventsToo: true);
            try
            {
                mouse_event(flags, 0, 0, 0, 0);
                await received.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (TimeoutException error)
            {
                throw new InvalidOperationException($"{input.Name} did not reach the {target.GetType().Name}.", error);
            }
            finally
            {
                target.RemoveHandler(input, handler);
            }
        }
    }

    private static async Task MoveMouse(FrameworkElement surface, Point point)
    {
        var screen = surface.PointToScreen(point);
        if (!SetCursorPos((int)Math.Round(screen.X), (int)Math.Round(screen.Y)))
            throw new InvalidOperationException("Could not position the mouse for the input test.");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static void VerifyObscureOptions(Window owner, Annotation pixelate)
    {
        var dialog = new AnnotationStyleDialog(owner, pixelate);
        var filter = (ComboBox)dialog.FindName("FilterBox");
        var strength = (TextBox)dialog.FindName("SizeBox");
        if (((FrameworkElement)dialog.FindName("ColorRow")).Visibility != Visibility.Collapsed ||
            !filter.Items.OfType<ComboBoxItem>().Select(item => (ObscureFilter)item.Tag).SequenceEqual(ToolPresets.FilterChoices))
            throw new InvalidOperationException("Obscure settings did not offer filter previews.");
        foreach (var size in new[] { 0, 1, 719, 1000 })
        {
            strength.Text = size.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (dialog.EditedAnnotation is not { Filter: ObscureFilter.Pixelate } edited || edited.Size != size)
                throw new InvalidOperationException("A custom obscure strength could not be applied.");
        }
        strength.Text = "1001";
        Click(dialog, "ApplyStyleButton");
        if (((FrameworkElement)dialog.FindName("SizeError")).Visibility != Visibility.Visible)
            throw new InvalidOperationException("An out-of-range pixel size was accepted.");
        dialog.Close();
    }

    private static void VerifyPresetScaling(string folder)
    {
        var presets = new ToolPresets(Path.Combine(folder, "Scaling presets"));
        const int index = 0;
        var preset = presets.Get(AnnotationKind.Arrow, index);
        var small = presets.ForImage(AnnotationKind.Arrow, index, 960, 540);
        var hd = presets.ForImage(AnnotationKind.Arrow, index, 1920, 1080);
        var uhd = presets.ForImage(AnnotationKind.Arrow, index, 3840, 2160);
        if (!(small.Size < hd.Size && hd.Size == preset.Size && uhd.Size == 2 * hd.Size) || uhd.Argb != hd.Argb)
            throw new InvalidOperationException("The image sizes did not scale the preset width without changing its style.");

        presets.Save(AnnotationKind.Arrow, index, preset with { Size = 24, ReferenceScale = ToolPresets.ImageScale(3840, 2160) });
        if (presets.ForImage(AnnotationKind.Arrow, index, 3840, 2160).Size != 24 ||
            presets.ForImage(AnnotationKind.Arrow, index, 1920, 1080).Size != 12)
            throw new InvalidOperationException("A customized size was not kept at its original resolution and scaled elsewhere.");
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

        const int width = 12;
        const int height = 12;
        const int stride = width * 4;
        var pixels = new byte[stride * height];
        for (int i = 3; i < pixels.Length; i += 4)
            pixels[i] = 255;
        Array.Fill(pixels, (byte)255, (6 * width + 6) * 4, 3);
        var impulse = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        var horizontal = ObscureEffects.Apply(impulse, ObscureFilter.HorizontalBlur, 2);
        var vertical = ObscureEffects.Apply(impulse, ObscureFilter.VerticalBlur, 2);
        var box = ObscureEffects.Apply(impulse, ObscureFilter.BoxBlur, 2);
        var gaussian = ObscureEffects.Apply(impulse, ObscureFilter.GaussianBlur, 2);
        if (Sample(horizontal, 7, 6) == 0 || Sample(horizontal, 6, 7) != 0 ||
            Sample(vertical, 6, 7) == 0 || Sample(vertical, 7, 6) != 0 ||
            Sample(box, 8, 8) == 0 || Sample(gaussian, 6, 6) <= Sample(box, 6, 6) ||
            Sample(ObscureEffects.Apply(impulse, ObscureFilter.Pixelate, 1), 6, 6) != 255 ||
            Sample(ObscureEffects.Apply(impulse, ObscureFilter.Pixelate, 2), 8, 8) != 0 ||
            Sample(ObscureEffects.Apply(impulse, ObscureFilter.Pixelate, 3), 8, 8) == 0)
            throw new InvalidOperationException("Directional, box, Gaussian, or small-block filters returned unexpected pixels.");

        static byte Sample(BitmapSource image, int x, int y) => ReadPixel(image, new Int32Rect(x, y, 1, 1))[0];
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

    private static void VerifyGallery(GalleryWindow gallery, IReadOnlyList<CaptureFile> recent, string running, string available,
        string updated)
    {
        var list = (ListBox)gallery.FindName("PreviewList");
        var settingsOpened = false;
        var checkRequested = false;
        var restartRequested = false;
        var imageRequested = false;
        var captureRequested = false;
        CaptureFile? selected = null;
        gallery.SettingsRequested += () => settingsOpened = true;
        gallery.UpdateCheckRequested += () => checkRequested = true;
        gallery.UpdateRestartRequested += () => restartRequested = true;
        gallery.OpenImageRequested += () => imageRequested = true;
        gallery.CaptureRequested += () => captureRequested = true;
        gallery.EditRequested += capture => selected = capture;
        list.SelectedIndex = list.Items.Count - 1;
        ((MenuItem)((ContextMenu)gallery.FindResource("ScreenshotMenu")).Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Click(gallery, "SettingsButton");
        Click(gallery, "OpenImageButton");
        Click(gallery, "CheckUpdatesButton");
        Click(gallery, "CaptureButton");
        if (list.Items.Count != recent.Count || selected != recent[0] || !settingsOpened || !checkRequested || !imageRequested)
            throw new InvalidOperationException("The gallery did not show the newest screenshot last or route its footer actions.");
        var total = (TextBlock)gallery.FindName("CaptureTotal");
        if (!captureRequested || ((Button)gallery.FindName("CaptureButton")).Content as string != "New Screenshot" ||
            total.Text != "0 screenshots")
            throw new InvalidOperationException("The gallery did not show the capture action and the empty screenshot count.");
        gallery.SetHistory(42, recent);
        if (total.Text != "42 screenshots")
            throw new InvalidOperationException("The gallery count did not show the complete history.");
        var status = (TextBlock)gallery.FindName("UpdateStatus");
        var date = $"\nUpdated {updated}";
        if (status.Text != $"{running}\nUp to date{date}")
            throw new InvalidOperationException("The gallery did not show the running version and local update date.");

        gallery.SetUpdateState(UpdateState.Downloading, available);
        var update = (Button)gallery.FindName("CheckUpdatesButton");
        if (update.IsEnabled || status.Text != $"{running} → {available}\nDownloading update…{date}")
            throw new InvalidOperationException("The gallery did not show both versions while downloading an update.");

        gallery.SetUpdateState(UpdateState.Available, available);
        Click(gallery, "CheckUpdatesButton");
        if (!restartRequested || AutomationProperties.GetName(update) != "Restart to update" ||
            !ReferenceEquals(update.Content, SvgIconExtension.GetIcon("apply")) || status.Text != $"{running} → {available}\nUpdate ready{date}")
            throw new InvalidOperationException("The gallery did not show or route the restart checkmark.");
        gallery.SetUpdateState(UpdateState.Blocked);
        if (update.IsEnabled || status.Text != $"{running}\nAutomatic updates blocked{date}" ||
            !ReferenceEquals(update.Content, SvgIconExtension.GetIcon("warning")))
            throw new InvalidOperationException("The gallery did not warn that Windows blocked automatic updates.");
        gallery.SetUpdateState(UpdateState.UpToDate);
        if (status.Text != $"{running}\nUp to date{date}")
            throw new InvalidOperationException("The gallery kept showing an unavailable update.");
        list.SelectedIndex = -1;

        list.UpdateLayout();
        var tile = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
        var initialWidth = tile.ActualWidth;
        var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        };
        tile.RaiseEvent(wheel);
        if (initialWidth <= 115 || wheel.Handled || tile.ActualWidth != initialWidth)
            throw new InvalidOperationException("The gallery intercepted the mouse wheel without Ctrl.");
        list.ScrollIntoView(list.Items[^1]);
    }

    private static async Task VerifyGalleryDrop(CaptureFile capture, string folder)
    {
        var gallery = new GalleryWindow();
        gallery.AddOrUpdate(capture, Images.ReadPreview(capture));
        var dropTarget = new Border { Background = Brushes.White, AllowDrop = true };
        var workArea = SystemParameters.WorkArea;
        var target = new Window
        {
            Content = dropTarget, Width = 240, Height = 140, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = workArea.Left + 12, Top = workArea.Top + 12
        };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var destination = Path.Combine(folder, "Gallery drop.png");
        string? source = null;
        gallery.DragCompleted += () => finished.TrySetResult();
        dropTarget.DragEnter += SetDropEffect;
        dropTarget.DragOver += SetDropEffect;
        void SetDropEffect(object sender, DragEventArgs e)
        {
            var acceptsDrop = e.Data.GetDataPresent(DataFormats.FileDrop) && e.AllowedEffects == DragDropEffects.Copy;
            e.Effects = acceptsDrop ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            if (acceptsDrop)
                entered.TrySetResult();
        }
        dropTarget.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && Path.GetExtension(files[0]) == ".png")
            {
                source = files[0];
                File.Copy(source, destination);
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        };

        var hadCursor = NativeMethods.GetCursorPos(out var cursor);
        ShowForScreenshot(target, activate: true);
        try
        {
            gallery.Present(activate: true, new WindowInteropHelper(target).Handle);
            gallery.UpdateLayout();
            var list = (ListBox)gallery.FindName("PreviewList");
            var tile = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
            var pressed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            list.PreviewMouseLeftButtonDown += (_, _) => pressed.TrySetResult();
            await MoveMouse(tile, new Point(tile.ActualWidth / 2, tile.ActualHeight / 2));
            mouse_event(0x0002, 0, 0, 0, 0);
            await pressed.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var end = dropTarget.PointToScreen(new Point(dropTarget.ActualWidth / 2, dropTarget.ActualHeight / 2));
            await Task.Run(async () =>
            {
                try
                {
                    if (!SetCursorPos((int)Math.Round(end.X), (int)Math.Round(end.Y)))
                        throw new InvalidOperationException("Could not move the screenshot to the drop target.");
                    await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                }
                finally
                {
                    mouse_event(0x0004, 0, 0, 0, 0);
                }
            });
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (source is null || File.Exists(source) || gallery.IsVisible || !File.Exists(destination))
                throw new InvalidOperationException("The gallery did not copy a single PNG and clean up its temporary file.");

            var original = Images.Read(capture.OriginalPath);
            var edits = CaptureStore.LoadEdits(capture);
            var cropped = Images.Crop(original, edits.Crop);
            var png = Images.Read(destination);
            var sample = new Int32Rect(50, 115, 1, 1);
            if (png.PixelWidth != cropped.PixelWidth || png.PixelHeight != cropped.PixelHeight ||
                ReadPixel(png, sample).SequenceEqual(ReadPixel(cropped, sample)) ||
                !ReadPixel(png, sample).SequenceEqual(ReadPixel(Images.Compose(cropped, edits.Annotations), sample)))
                throw new InvalidOperationException("The dropped PNG did not include the saved crop and annotations.");
        }
        finally
        {
            if (NativeMethods.GetAsyncKeyState(0x01) < 0)
                mouse_event(0x0004, 0, 0, 0, 0);
            gallery.CloseForExit();
            target.Close();
            if (hadCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }
        Console.WriteLine("Verified Windows file drag-and-drop of one rendered PNG with the saved crop and annotations.");
    }

    private static async Task VerifyGalleryDismissal(CaptureFile capture)
    {
        var workArea = SystemParameters.WorkArea;
        var button = new Button { Content = "Outside the gallery" };
        var gallery = new GalleryWindow();
        gallery.SetUpdateState(UpdateState.UpToDate);
        gallery.AddOrUpdate(capture, null);
        var target = new Window
        {
            Content = button, Width = 240, Height = 100, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = workArea.Left + 12, Top = workArea.Top + 12
        };
        var hadCursor = NativeMethods.GetCursorPos(out var cursor);
        ShowForScreenshot(target, activate: true);
        var targetHandle = new WindowInteropHelper(target).Handle;
        try
        {
            gallery.Present(activate: true, targetHandle);
            var list = (ListBox)gallery.FindName("PreviewList");
            await VerifyGalleryControls(gallery, list, capture);
            list.SelectedIndex = 0;
            var menu = (ContextMenu)gallery.FindResource("ScreenshotMenu");
            menu.PlacementTarget = list;
            menu.Placement = PlacementMode.Center;
            menu.IsOpen = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var deactivated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            DependencyPropertyChangedEventHandler onDeactivated = (_, _) =>
            {
                if (!gallery.IsVisible)
                    deactivated.TrySetResult();
            };
            gallery.IsVisibleChanged += onDeactivated;
            try
            {
                if (!gallery.IsActive || !menu.IsOpen || !target.Activate())
                    throw new InvalidOperationException("Could not switch focus away from the gallery with its context menu open.");
                await deactivated.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            finally
            {
                gallery.IsVisibleChanged -= onDeactivated;
            }
            if (gallery.IsVisible || menu.IsOpen)
                throw new InvalidOperationException("Switching windows did not dismiss the gallery and its context menu.");

            foreach (var (activate, overlap) in new[] { (true, false), (false, false), (false, true) })
            {
                target.Activate();
                gallery.Present(activate, targetHandle);
                if (overlap)
                {
                    const int topmost = -1;
                    const uint noActivateOrSize = 0x0011;
                    if (!NativeMethods.GetWindowRect(gallery.Handle, out var bounds) ||
                        !NativeMethods.SetWindowPos(targetHandle, topmost, bounds.Left + 24, bounds.Top + 24, 0, 0, noActivateOrSize))
                        throw new InvalidOperationException("Could not place the target window over the gallery.");
                }
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (gallery.IsActive != activate)
                    throw new InvalidOperationException("Could not set gallery activation for the outside click test.");

                if (activate)
                {
                    var footer = (Button)gallery.FindName("CheckUpdatesButton");
                    var point = new Point(footer.ActualWidth / 2, footer.ActualHeight / 2);
                    await DragLeftMouse(footer, point, point);
                    if (!gallery.IsVisible)
                        throw new InvalidOperationException("An inside click hid the gallery.");
                }

                var clicked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var dismissed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                RoutedEventHandler onClick = (_, _) => clicked.TrySetResult();
                DependencyPropertyChangedEventHandler onVisibilityChanged = (_, _) =>
                {
                    if (!gallery.IsVisible)
                        dismissed.TrySetResult();
                };
                button.Click += onClick;
                gallery.IsVisibleChanged += onVisibilityChanged;
                try
                {
                    var point = new Point(button.ActualWidth / 2, button.ActualHeight / 2);
                    await DragLeftMouse(button, point, point + new Vector(1, 0), beforeRelease: () =>
                    {
                        if (!gallery.IsVisible)
                            throw new InvalidOperationException($"The gallery hid before the outside click was released " +
                                $"(initially active: {activate}, overlapping target: {overlap}).");
                    });
                    await Task.WhenAll(clicked.Task, dismissed.Task).WaitAsync(TimeSpan.FromSeconds(3));
                }
                catch (TimeoutException error)
                {
                    throw new InvalidOperationException($"The outside click did not dismiss the gallery and reach the target " +
                        $"(initially active: {activate}, overlapping target: {overlap}, " +
                        $"dismissed: {dismissed.Task.IsCompleted}, clicked: {clicked.Task.IsCompleted}).", error);
                }
                finally
                {
                    button.Click -= onClick;
                    gallery.IsVisibleChanged -= onVisibilityChanged;
                }
            }
        }
        finally
        {
            gallery.CloseForExit();
            target.Close();
            if (hadCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }
        Console.WriteLine("Verified gallery dismissal on focus loss and outside clicks, and that the context menu remains usable.");
    }

    private static async Task VerifyGalleryControls(GalleryWindow gallery, ListBox list, CaptureFile capture)
    {
        list.UpdateLayout();
        var tile = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
        var screenshotMenu = tile.ContextMenu;
        var settingsRequested = false;
        var folderRequested = false;
        gallery.SettingsRequested += () => settingsRequested = true;
        gallery.OpenFolderRequested += () => folderRequested = true;
        list.SelectedIndex = 0;
        await ClickCanvas(list, new Point(list.ActualWidth / 2, list.ActualHeight - 18), right: true);
        var settings = gallery.ContextMenu;
        await WaitFor(() => settings.IsOpen, "The gallery did not open a menu for an empty area.");
        if (settings.Items.Count != 2 || settings.Items[0] is not MenuItem { Header: "Open folder in File Explorer" } openFolder ||
            settings.Items[1] is not MenuItem { Header: "Settings" } openSettings)
            throw new InvalidOperationException("The empty gallery area did not show the folder and settings actions.");
        openFolder.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        openSettings.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (!folderRequested || !settingsRequested)
            throw new InvalidOperationException("The blank-area menu did not route both actions.");
        settings.IsOpen = false;

        await ClickCanvas(tile, new Point(tile.ActualWidth / 2, tile.ActualHeight / 2), right: true);
        var copy = (MenuItem)screenshotMenu.Items[1];
        await WaitFor(() => screenshotMenu.IsOpen && copy.IsVisible && copy.ActualWidth > 0 && copy.ActualHeight > 0,
            "The gallery did not show the screenshot menu on a thumbnail.");
        if (list.SelectedIndex != 0 || !gallery.IsActive)
            throw new InvalidOperationException("The screenshot menu did not select its thumbnail in the active gallery.");
        var copied = false;
        gallery.CopyRequested += selected => copied = selected == capture;
        var copyCenter = new Point(copy.ActualWidth / 2, copy.ActualHeight / 2);
        var copyScreen = copy.PointToScreen(copyCenter);
        await MoveMouse(copy, copyCenter);
        try
        {
            await WaitFor(() => copy.IsMouseOver && (Mouse.GetPosition(copy) - copyCenter).Length <= 2,
                "The mouse did not reach Copy in the screenshot menu.");
            await DragLeftMouse(copy, copyCenter, copyCenter);
            await WaitFor(() => copied && !screenshotMenu.IsOpen,
                "Clicking Copy in the screenshot menu did not copy the selected image.");
        }
        catch (InvalidOperationException error)
        {
            var popup = (PresentationSource.FromVisual(copy) as HwndSource)?.Handle;
            var target = NativeMethods.TopLevelWindowAt(new NativeMethods.NativePoint
                { X = (int)Math.Round(copyScreen.X), Y = (int)Math.Round(copyScreen.Y) });
            var windowClass = new System.Text.StringBuilder(256);
            NativeMethods.GetClassName(target, windowClass, windowClass.Capacity);
            throw new InvalidOperationException($"{error.Message} At {copyScreen}, window {target} ({windowClass}), " +
                $"menu window {popup}, menu open {screenshotMenu.IsOpen}, gallery active {gallery.IsActive}, " +
                $"pointer over {Mouse.DirectlyOver?.GetType().Name}, copied {copied}.", error);
        }
        if (!gallery.IsVisible)
            throw new InvalidOperationException("Clicking Copy in the screenshot menu dismissed the gallery.");
        tile.Focus();
        try
        {
            keybd_event(0x11, 0, 0, 0);
            await WaitFor(() => Keyboard.Modifiers.HasFlag(ModifierKeys.Control), "The gallery did not receive Ctrl.");
            var width = tile.ActualWidth;
            var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120)
                { RoutedEvent = Mouse.PreviewMouseWheelEvent };
            tile.RaiseEvent(wheel);
            list.UpdateLayout();
            if (!wheel.Handled || tile.ActualWidth <= width)
                throw new InvalidOperationException("Ctrl and mouse wheel did not enlarge the gallery thumbnails.");
        }
        finally
        {
            keybd_event(0x11, 0, 2, 0);
            await WaitFor(() => !Keyboard.Modifiers.HasFlag(ModifierKeys.Control), "The gallery did not release Ctrl.");
        }

        static async Task WaitFor(Func<bool> ready, string error)
        {
            var deadline = Environment.TickCount64 + 3000;
            while (!ready())
            {
                if (Environment.TickCount64 >= deadline)
                    throw new InvalidOperationException(error);
                await Task.Delay(20);
            }
        }
    }

    private static async Task<PixelRect?> CaptureClick(DesktopSnapshot snapshot, bool doubleClick = false, PixelRect? expectedOutline = null)
    {
        using var session = new CaptureSession(snapshot, Current.Dispatcher);
        var capture = session.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (expectedOutline is { } expected)
        {
            var deadline = Environment.TickCount64 + 5000;
            while (session.Highlight != expected)
            {
                if (Environment.TickCount64 >= deadline)
                    throw new InvalidOperationException($"The capture outline was {session.Highlight}, expected {expected}.");
                await Task.Delay(20);
            }
        }
        ClickMouse();
        if (doubleClick)
            ClickMouse();
        return await capture.WaitAsync(TimeSpan.FromSeconds(8));

        static void ClickMouse()
        {
            mouse_event(0x0002, 0, 0, 0, 0);
            mouse_event(0x0004, 0, 0, 0, 0);
        }
    }

    private static async Task VerifyMonitorClicks()
    {
        var desktop = DesktopSnapshot.Take().Frames[0];
        var bounds = desktop.Bounds;
        var left = bounds with { Width = bounds.Width / 2 };
        var right = new PixelRect(left.Right, bounds.Y, bounds.Width - left.Width, bounds.Height);
        var snapshot = new DesktopSnapshot([
            new MonitorFrame(left, Images.Crop(desktop.Image, left.RelativeTo(bounds))),
            new MonitorFrame(right, Images.Crop(desktop.Image, right.RelativeTo(bounds)))], []);
        var wasPositioned = NativeMethods.GetCursorPos(out var original);
        try
        {
            if (!SetCursorPos(right.X + right.Width / 2, right.Y + right.Height / 2))
                throw new InvalidOperationException("Could not move the cursor to test monitor capture.");

            if (await CaptureClick(snapshot) != right)
                throw new InvalidOperationException("A single click did not capture just the monitor under the pointer.");
            await Task.Delay(TimeSpan.FromMilliseconds(NativeMethods.GetDoubleClickTime()));
            if (await CaptureClick(snapshot, doubleClick: true) != bounds)
                throw new InvalidOperationException("A double-click did not capture both monitors in one rectangle.");
        }
        finally
        {
            if (wasPositioned)
                SetCursorPos(original.X, original.Y);
        }
        Console.WriteLine("Verified single-click monitor capture and double-click desktop capture.");

    }

    private static async Task VerifyCaptureCancellation()
    {
        var existingCursor = NativeMethods.GetCursorPos(out var cursor);
        var elapsed = Stopwatch.StartNew();
        var desktop = await DesktopSnapshot.TakeForSelectionAsync(galleryWasVisible: true);
        var lookup = new TaskCompletionSource<IReadOnlyList<DesktopWindow>>();
        var snapshot = new DesktopSnapshot(desktop.Frames.ToArray(), []) { PendingWindows = lookup.Task };
        var primary = DesktopSnapshot.Displays().Single(display => display.Primary).Bounds;
        var x = primary.X + primary.Width / 2;
        var y = primary.Y + primary.Height / 2;
        try
        {
            foreach (var escape in new[] { true, false })
            {
                foreach (var gesture in new[] { "hover", "drag", "click" })
                {
                    SetCursorPos(x, y);
                    using (var session = new CaptureSession(snapshot, Current.Dispatcher))
                    {
                        var result = session.Show();
                        await Dispatcher.Yield(DispatcherPriority.Input);
                        if (escape && gesture == "hover")
                            Console.WriteLine($"Capture overlay interactive in {elapsed.ElapsedMilliseconds} ms with window discovery pending.");

                        var active = Current.Windows.OfType<CaptureOverlay>().Single(overlay => overlay.MonitorBounds == primary);
                        if (gesture == "drag")
                        {
                            mouse_event(0x0002, 0, 0, 0, 0);
                            await WaitForInput(() => Mouse.Captured == active, "Could not press the capture overlay.");
                            SetCursorPos(x + 40, y + 40);
                            await WaitForInput(() => session.Highlight is { Width: > 0, Height: > 0 },
                                "Could not start a region drag with window discovery pending.");
                        }
                        if (gesture == "click")
                        {
                            var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                            active.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,
                                new MouseButtonEventHandler((_, _) => released.TrySetResult()), handledEventsToo: true);
                            mouse_event(0x0002, 0, 0, 0, 0);
                            mouse_event(0x0004, 0, 0, 0, 0);
                            await released.Task.WaitAsync(TimeSpan.FromSeconds(4));
                        }

                        if (escape)
                        {
                            keybd_event(0x1B, 0, 0, 0);
                            keybd_event(0x1B, 0, 2, 0);
                        }
                        else
                        {
                            mouse_event(0x0008, 0, 0, 0, 0);
                            mouse_event(0x0010, 0, 0, 0, 0);
                        }
                        if (await result.WaitAsync(TimeSpan.FromSeconds(4)) is not null)
                            throw new InvalidOperationException($"Capture returned an image after cancelling a {gesture}.");
                    }

                    mouse_event(0x0004, 0, 0, 0, 0);
                    if (Current.Windows.OfType<CaptureOverlay>().Any(overlay => overlay.IsVisible) || Mouse.Captured is CaptureOverlay)
                        throw new InvalidOperationException("Cancelling left a capture overlay or mouse grab active.");
                }
            }
        }
        finally
        {
            lookup.SetResult([]);
            mouse_event(0x0004, 0, 0, 0, 0);
            if (existingCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }
        Console.WriteLine("Verified Escape and right-click cancellation while hovering, dragging, and waiting on a click.");

        static async Task WaitForInput(Func<bool> ready, string error)
        {
            var deadline = Environment.TickCount64 + 4000;
            while (!ready())
            {
                if (Environment.TickCount64 >= deadline)
                    throw new InvalidOperationException(error);
                await Task.Delay(20);
            }
        }
    }

    private static void VerifyLastInstalledUpdate()
    {
        const string setting = "LastInstalledUpdate";
        using var settings = Registry.CurrentUser.CreateSubKey(@"Software\SnipNation");
        var original = settings.GetValue(setting);
        try
        {
            settings.DeleteValue(setting, throwOnMissingValue: false);
            if (UserSettings.LoadLastUpdate() is not null)
                throw new InvalidOperationException("A fresh installation showed a previously installed update date.");

            var before = DateTimeOffset.UtcNow;
            UserSettings.RecordInstalledUpdate();
            if (UserSettings.LoadLastUpdate() is not { } lastUpdate || lastUpdate < before || lastUpdate > DateTimeOffset.UtcNow)
                throw new InvalidOperationException("The installed update date was not retained.");
        }
        finally
        {
            if (original is null)
                settings.DeleteValue(setting, throwOnMissingValue: false);
            else
                settings.SetValue(setting, original);
        }
        Console.WriteLine("Verified persistent update timestamps and the unknown update date.");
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
