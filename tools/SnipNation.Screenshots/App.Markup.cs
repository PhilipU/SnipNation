using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Imaging;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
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

        textTool.IsChecked = true;
        await DragLeftMouse(surface, new Point(84, 358), new Point(288, 390));
        if (!text.IsKeyboardFocused || text.TextWrapping != TextWrapping.Wrap ||
            Math.Abs(text.Width - 204) > 2 || Math.Abs(text.FontSize - 32) > 2)
            throw new InvalidOperationException("Dragging a text box did not focus it with the drawn width and font size.");
        text.Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit.";
        editor.FinishInlineText(apply: true);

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
        if (marks.Length != 5 || marks[2].TextWidth is not (> 202 and < 206) ||
            !marks[0].Points.Take(2).SequenceEqual(bubble.Points.Take(2)) || Math.Abs(marks[0].Points[2].X - 355) > 2 ||
            marks[1].Points is not [var marker, var target] || marker != number.Points[0] || Math.Abs(target.X - 150) > 2 ||
            marks[3].Kind != AnnotationKind.Eraser || marks[3].Argb != eraser.Argb ||
            marks[4] is not { Kind: AnnotationKind.SpeechBubble, Text: "Dolor sit amet." })
            throw new InvalidOperationException("The editor did not save the added markup and the moved connector tips.");
    }
}
