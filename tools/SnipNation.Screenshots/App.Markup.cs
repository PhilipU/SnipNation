using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Imaging;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
    private static async Task VerifyLiveElementStyle(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor);
        var number = new Annotation(AnnotationKind.Number, [new(100, 100)], 0xFFE52C40, 42, Number: 1);
        editor.InsertAnnotation(number);
        Click(editor, "SaveButton");
        var initial = CaptureStore.ReadEdits(capture);
        var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
        var settings = (MenuItem)surface.ContextMenu.Items[0];
        var original = Preview();

        await EditStyle(apply: false);
        if (!original.SequenceEqual(Preview()) || ((Button)editor.FindName("SaveButton")).IsEnabled)
            throw new InvalidOperationException("Cancelling settings did not restore the appearance and clean document.");

        await EditStyle(apply: true);
        Click(editor, "SaveButton");
        var saved = CaptureStore.ReadEdits(capture);
        if (saved.Edits.Annotations.Single() is not { Number: 8, Size: 56 } || saved.Undo.Length != initial.Undo.Length + 1)
            throw new InvalidOperationException("Applying the preview did not save both changes as one undo step.");
        Click(editor, "UndoButton");
        editor.Close();
        if (CaptureStore.LoadEdits(capture).Annotations.Single() is not { Number: 1, Size: 42 })
            throw new InvalidOperationException("Undo did not restore the element from before the live preview.");
        Console.WriteLine("Verified live canvas previews for number and size, cancellation, and a single undo step.");

        async Task EditStyle(bool apply)
        {
            var change = editor.Dispatcher.InvokeAsync(() =>
            {
                var dialog = Current.Windows.OfType<AnnotationStyleDialog>().Single();
                try
                {
                    ((TextBox)dialog.FindName("NumberBox")).Text = "8";
                    var changed = Preview();
                    if (changed.SequenceEqual(original))
                        throw new InvalidOperationException("The selected number did not change on the canvas while typing.");
                    var size = (TextBox)dialog.FindName("SizeBox");
                    size.Text = "1000";
                    StepSize(size, Key.Up, "1000");
                    size.Text = "0";
                    StepSize(size, Key.Down, "0");
                    StepSize(size, Key.Up, "1");
                    size.Text = "56";
                    StepSize(size, Key.Down, "55");
                    var beforeStep = Preview();
                    StepSize(size, Key.Up, "56");
                    if (beforeStep.SequenceEqual(Preview()) || CaptureStore.ReadEdits(capture).Revision != initial.Revision)
                        throw new InvalidOperationException("The style did not preview on the canvas without saving.");
                    if (apply)
                        Click(dialog, "ApplyStyleButton");
                }
                finally
                {
                    if (dialog.IsVisible)
                        dialog.Close();
                }
            }, DispatcherPriority.ApplicationIdle);
            settings.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await change.Task;
        }

        static void StepSize(TextBox size, Key key, string expected)
        {
            var input = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(size), Environment.TickCount, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            size.RaiseEvent(input);
            if (!input.Handled || size.Text != expected)
                throw new InvalidOperationException($"Pressing {key} did not step the pixel field to {expected}.");
        }

        byte[] Preview()
        {
            editor.Dispatcher.Invoke(editor.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var bitmap = Render(surface, page.PixelWidth, page.PixelHeight);
            var pixels = new byte[90 * 90 * 4];
            bitmap.CopyPixels(new Int32Rect(55, 55, 90, 90), pixels, 90 * 4, 0);
            return pixels;
        }
    }

    private static async Task SaveFilledShapes(BitmapSource page, CaptureStore store, ToolPresets presets, string output, bool ci)
    {
        var sample = store.SaveCapture(stream => Images.SavePng(page, stream));
        CaptureStore.SaveEdits(sample, new CaptureEdits(
        [
            new(AnnotationKind.Shape, [new(552, 47), new(671, 115)], 0xFFDE3749, 0, Frame: FrameShape.Triangle),
            new(AnnotationKind.Shape, [new(520, 132), new(650, 262)], 0xB3278747, 0, Frame: FrameShape.Circle),
            new(AnnotationKind.Shape, [new(365, 295), new(656, 375)], 0x802D70E8, 0, Frame: FrameShape.RoundedRectangle),
            new(AnnotationKind.Shape, [new(246, 297), new(330, 377)], 0xFFFFCF22, 0, Frame: FrameShape.Diamond)
        ]));
        await SaveEditor(sample, presets, AnnotationKind.Shape, output, "editor-shapes.png", desktop: false);
        SavePresetPickers(sample, presets, output, [AnnotationKind.Shape]);
        if (!ci)
            return;

        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor, activate: true);
        var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
        var tool = (RadioButton)editor.FindName("ShapeTool");
        tool.IsChecked = true;
        await DragLeftMouse(surface, new Point(40, 270), new Point(156, 354));
        var center = new Point(98, 312);
        await DragLeftMouse(surface, center, center);
        if (((RadioButton)editor.FindName("SelectTool")).IsChecked != true)
            throw new InvalidOperationException("Clicking a filled shape did not select it.");

        var styleChange = editor.Dispatcher.InvokeAsync(() =>
        {
            var dialog = Current.Windows.OfType<AnnotationStyleDialog>().Single();
            try
            {
                var forms = (ComboBox)dialog.FindName("FrameShapeBox");
                forms.SelectedItem = forms.Items.OfType<ComboBoxItem>().Single(item => item.Tag is FrameShape.Diamond);
                var colors = (ComboBox)dialog.FindName("ColorBox");
                colors.SelectedItem = colors.Items.OfType<ToolPresets.StyleColor>().Single(color => color.Argb == 0xFF2D70E8);
                var opacity = (ComboBox)dialog.FindName("OpacityBox");
                opacity.SelectedItem = opacity.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Tag, (byte)128));
                Click(dialog, "ApplyStyleButton");
            }
            finally
            {
                if (dialog.IsVisible)
                    dialog.Close();
            }
        }, DispatcherPriority.ApplicationIdle);
        ((MenuItem)surface.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await styleChange.Task;
        await DragLeftMouse(surface, center, new Point(134, 330));
        editor.Close();

        var mark = CaptureStore.LoadEdits(capture).Annotations.Single();
        if (mark is not { Kind: AnnotationKind.Shape, Frame: FrameShape.Diamond, Argb: 0x802D70E8 } ||
            Math.Abs(mark.Points[0].X - 76) > 3 || Math.Abs(mark.Points[0].Y - 288) > 3)
            throw new InvalidOperationException("The filled shape did not retain its position, shape, color, or opacity.");

        var centerPixel = new Int32Rect(134, 330, 1, 1);
        var cornerPixel = new Int32Rect(81, 293, 1, 1);
        var rendered = Images.ReadRendered(capture);
        if (ReadPixel(page, centerPixel).SequenceEqual(ReadPixel(rendered, centerPixel)) ||
            !ReadPixel(page, cornerPixel).SequenceEqual(ReadPixel(rendered, cornerPixel)))
            throw new InvalidOperationException("The saved diamond did not render as a filled polygon.");
        Console.WriteLine("Verified drawing, selecting, restyling, moving, and saving filled shapes.");
    }

    private static async Task SaveMarkup(BitmapSource page, CaptureStore store, ToolPresets presets, string output, bool ci)
    {
        var bubble = presets.Get(AnnotationKind.SpeechBubble, 0).CreateAnnotation(AnnotationKind.SpeechBubble,
            [new(400, 180), new(650, 239), new(390, 263)], 0, "Lorem ipsum dolor sit amet.");
        var speech = store.SaveCapture(stream => Images.SavePng(page, stream));
        CaptureStore.SaveEdits(speech, new CaptureEdits([bubble]));
        await SaveEditor(speech, presets, AnnotationKind.SpeechBubble, output, "editor-speech-bubble.png", desktop: false);

        var eraser = presets.Get(AnnotationKind.Eraser, 3).CreateAnnotation(AnnotationKind.Eraser,
            [new(65, 130), new(252, 130)], 3) with { Argb = Images.DominantBackground(page) };
        var erased = store.SaveCapture(stream => Images.SavePng(page, stream));
        CaptureStore.SaveEdits(erased, new CaptureEdits([eraser]));
        await SaveEditor(erased, presets, AnnotationKind.Eraser, output, "editor-eraser.png", desktop: false);
        var erasedPage = Images.Compose(page, [eraser]);
        if (!ReadPixel(erasedPage, new Int32Rect(100, 130, 1, 1)).SequenceEqual(ReadPixel(page, new Int32Rect(0, 0, 1, 1))))
            throw new InvalidOperationException("The Eraser did not use the screenshot background in the final image.");

        if (!ci)
            return;

        var number = presets.Get(AnnotationKind.Number, 0).CreateAnnotation(AnnotationKind.Number, [new(80, 175)], 0, number: 1);
        CaptureStore.SaveEdits(speech, new CaptureEdits([bubble, number]));
        var editor = new EditorWindow(speech, page, CaptureStore.ReadEdits(speech), presets);
        ShowForScreenshot(editor, activate: true);
        var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
        var select = (RadioButton)editor.FindName("SelectTool");
        var textTool = (RadioButton)editor.FindName("TextTool");
        var text = (TextBox)editor.FindName("InlineText");
        VerifyBubbleShapes(editor, bubble, presets);
        VerifyNumberGrip(number);

        await VerifyTextBoxResize(editor, surface, select, textTool, text, presets);

        await DragLeftMouse(surface, new Point(80, 175), new Point(80, 175));
        var numberGrip = ElementTransform.ConnectorHandle(number, 1)!.Value;
        await DragLeftMouse(surface, numberGrip, new Point(150, 195));
        await DragLeftMouse(surface, new Point(450, 212), new Point(450, 212));
        await DragLeftMouse(surface, new Point(390, 263), new Point(355, 277));

        ((RadioButton)editor.FindName("EraserTool")).IsChecked = true;
        await DragLeftMouse(surface, new Point(65, 130), new Point(252, 130));

        var bubbleTool = (RadioButton)editor.FindName("SpeechBubbleTool");
        bubbleTool.IsChecked = true;
        await DragLeftMouse(surface, new Point(425, 344), new Point(650, 400));
        if (!text.IsKeyboardFocused)
            throw new InvalidOperationException("Placing a Speech Bubble did not focus its inline text editor.");
        await DragLeftMouse(surface, new Point(390, 320), new Point(390, 320));
        Click(editor, "SaveButton");
        if (select.IsChecked != true || CaptureStore.LoadEdits(speech).Annotations.LastOrDefault() is not
            { Kind: AnnotationKind.SpeechBubble, Text: "" })
            throw new InvalidOperationException("Clicking away did not preserve the empty speech bubble.");

        var bubbleCenter = new Point(480, 370);
        await ClickCanvas(surface, bubbleCenter);
        await ClickCanvas(surface, bubbleCenter);
        if (!text.IsKeyboardFocused)
            throw new InvalidOperationException("Double-clicking the empty speech bubble did not reopen its text editor.");
        text.Text = "Dolor sit amet.";
        editor.FinishInlineText(apply: true);

        bubbleTool.IsChecked = true;
        bubbleTool.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        var picker = (FrameworkElement)editor.FindName("PresetPanel");
        if (!picker.IsVisible)
            throw new InvalidOperationException("The Speech Bubble preset picker did not open.");
        editor.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), Environment.TickCount, Key.Escape)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        if (select.IsChecked != true || picker.IsVisible)
            throw new InvalidOperationException("Escape did not close the preset picker and activate Select.");

        Click(editor, "SaveButton");
        editor.Close();
        var marks = CaptureStore.LoadEdits(speech).Annotations;
        if (marks.Length != 5 || marks[2] is not
            { Text: "Consecteturadipiscing elit.", TextWidth: > 310, TextHeight: > 115, Size: > 30 and < 34, Transform: null } ||
            !marks[0].Points.Take(2).SequenceEqual(bubble.Points.Take(2)) || Math.Abs(marks[0].Points[2].X - 355) > 2 ||
            marks[1].Points is not [var marker, var target] || marker != number.Points[0] || Math.Abs(target.X - 150) > 2 ||
            marks[3].Kind != AnnotationKind.Eraser || marks[3].Argb != eraser.Argb ||
            marks[4] is not { Kind: AnnotationKind.SpeechBubble, Text: "Dolor sit amet." })
            throw new InvalidOperationException("The editor did not save the added markup and the moved connector tips.");
        Console.WriteLine("Verified speech bubble shapes, numbering handle contrast, and text box resizing during and after editing.");
    }

    private static async Task VerifyTextBoxResize(EditorWindow editor, EditorSurface surface, RadioButton select,
        RadioButton tool, TextBox text, ToolPresets presets)
    {
        var topLeft = new Point(84, 310);
        var drawn = new Point(288, 342);
        tool.IsChecked = true;
        await DragLeftMouse(surface, topLeft, drawn);
        if (!text.IsKeyboardFocused || text.TextWrapping != TextWrapping.Wrap ||
            Math.Abs(text.Width - 204) > 2 || Math.Abs(text.FontSize - 32) > 2 || text.FontSize != Math.Round(text.FontSize))
            throw new InvalidOperationException("Dragging a text box did not focus it with the drawn width and font size.");

        const string typed = "Consecteturadipiscing";
        text.Text = typed;
        var index = AnnotationPresetStore.IndexAt(0);
        var template = (presets.Get(AnnotationKind.Text, index) with { Size = text.FontSize })
            .CreateAnnotation(AnnotationKind.Text, [new(Canvas.GetLeft(text), Canvas.GetTop(text))], index, typed);
        var box = template with { TextWidth = text.Width, TextHeight = text.MinHeight };
        var bounds = AnnotationGraphics.TextBoxBounds(box);
        var glyphs = AnnotationGraphics.CreateLocal(box).Bounds;
        if (glyphs.Height <= text.FontSize * 1.5 || glyphs.Right > bounds.Right + 2)
            throw new InvalidOperationException("A long word did not wrap inside the text box.");

        var layout = (FrameworkElement)editor.FindName("ImageLayout");
        var fontSize = text.FontSize;
        await DragLeftMouse(layout, bounds.BottomRight, new Point(375, 418), preview: true);
        if (!text.IsKeyboardFocused || text.Text != typed || text.FontSize != fontSize || text.Width < 280 || text.MinHeight < 100)
            throw new InvalidOperationException("The inline text box did not resize with its text, font, and focus intact.");

        text.AppendText(" elit.");
        box = box with { Text = text.Text, TextWidth = text.Width, TextHeight = text.MinHeight };
        editor.FinishInlineText(apply: true);
        select.IsChecked = true;
        await DragLeftMouse(surface, topLeft + new Vector(15, 15), topLeft + new Vector(15, 15));
        await DragLeftMouse(surface, AnnotationGraphics.TextBoxBounds(box).BottomRight, new Point(415, 435));
    }

    private static void VerifyBubbleShapes(EditorWindow owner, Annotation bubble, ToolPresets presets)
    {
        var styles = Enumerable.Range(0, AnnotationPresetStore.SlotCount)
            .Select(position => presets.Get(AnnotationKind.SpeechBubble, AnnotationPresetStore.IndexAt(position))).ToArray();
        if (!styles.Take(4).Select(style => style.Argb).SequenceEqual([0xFFDE3749u, 0xFF278747u, 0xFFFFCF22u, 0xFF2D70E8u]) ||
            styles.Take(4).Any(style => style.Bubble != SpeechBubbleShape.RoundedRectangle) ||
            !styles.Select(style => style.Bubble).ToHashSet().SetEquals(Enum.GetValues<SpeechBubbleShape>()))
            throw new InvalidOperationException("The speech bubble presets did not offer all shapes after the simple color presets.");

        var dialog = new AnnotationStyleDialog(owner, bubble);
        var choices = (ComboBox)dialog.FindName("FrameShapeBox");
        choices.SelectedItem = choices.Items.OfType<ComboBoxItem>().Single(item => item.Tag is SpeechBubbleShape.Star);
        if (dialog.EditedAnnotation.Bubble != SpeechBubbleShape.Star || dialog.EditedAnnotation.Text != bubble.Text)
            throw new InvalidOperationException("The speech bubble style dialog did not apply the selected shape.");
        dialog.Close();

        var areas = new HashSet<double>();
        foreach (var shape in Enum.GetValues<SpeechBubbleShape>())
        {
            var sample = bubble with { Bubble = shape, Text = "" };
            var outline = AnnotationGraphics.CreateLocal(sample).Children.OfType<GeometryDrawing>().First();
            if (!areas.Add(outline.Geometry.GetArea()) || !outline.Geometry.FillContains(new Point(525, 210)) ||
                !AnnotationGraphics.HitTest(sample, new Point(390, 263), 2))
                throw new InvalidOperationException($"The empty {shape} bubble did not render a distinct body and movable tail.");
        }
    }

    private static void VerifyNumberGrip(Annotation number)
    {
        var grip = ElementTransform.ConnectorHandle(number, 1);
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
            ElementTransform.DrawHandles(context, number, 1);
        var colors = drawing.Children.OfType<GeometryDrawing>()
            .Where(item => item.Geometry is EllipseGeometry ellipse && ellipse.Center == grip)
            .Select(item => (item.Pen?.Brush as SolidColorBrush)?.Color).ToHashSet();
        if (!colors.Contains(Brand.ColorFor("Background")) || !colors.Contains(Brand.ColorFor("Foreground")))
            throw new InvalidOperationException("The numbering connector handle did not have both light and dark outlines.");
    }
}
