using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Imaging;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
    private static async Task SavePastedImageScreenshots(BitmapSource page, CaptureStore store, ToolPresets presets,
        string output, bool testClipboard)
    {
        var reference = DocumentPage("Aenean commodo", new SolidColorBrush(Color.FromRgb(223, 236, 248)));
        var excerpt = Images.Crop(reference, new PixelRect(42, 27, 680, 181));
        var capture = store.SaveCapture(stream => Images.SavePng(page, stream));
        var editor = new EditorWindow(capture, page, CaptureStore.ReadEdits(capture), presets);
        ShowForScreenshot(editor);

        if (testClipboard)
        {
            if (!await Images.CopyAsync(excerpt) || Images.ReadClipboardImage()?.PixelWidth != excerpt.PixelWidth)
                throw new InvalidOperationException("The editor could not read a bitmap from the clipboard.");

            using var png = new MemoryStream();
            Images.SavePng(excerpt, png);
            png.Position = 0;
            Clipboard.SetDataObject(new DataObject("PNG", png), copy: true);
            editor.Paste();
        }
        else
            editor.InsertImage(excerpt);

        var save = (Button)editor.FindName("SaveButton");
        if (!save.IsEnabled)
            throw new InvalidOperationException("Pasting did not add an editable image.");

        var surface = (FrameworkElement)((Decorator)editor.FindName("CanvasHost")).Child;
        var style = (MenuItem)surface.ContextMenu.Items[0];
        if (surface.ContextMenu.Items[1] is not MenuItem { Header: "Copy", Icon: not null } || style.Icon is null)
            throw new InvalidOperationException("The editor context menu is missing its icons or the Copy command.");
        var showSettings = editor.Dispatcher.InvokeAsync(() =>
        {
            var dialog = Current.Windows.OfType<AnnotationStyleDialog>().Single();
            try
            {
                ((CheckBox)dialog.FindName("ImageBorderBox")).IsChecked = true;
                ((CheckBox)dialog.FindName("ImageShadowBox")).IsChecked = true;
                SaveView(dialog, output, "image-settings.png");
                Click(dialog, "ApplyStyleButton");
            }
            finally
            {
                if (dialog.IsVisible)
                    dialog.Close();
            }
        }, DispatcherPriority.ApplicationIdle);
        style.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await showSettings.Task;

        SaveView(editor, output, "editor-pasted-image.png");
        if (testClipboard)
        {
            Click(editor, "UndoButton");
            Click(editor, "UndoButton");
            Click(editor, "SaveButton");
            var undone = CaptureStore.ReadEdits(capture);
            if (undone.Edits.Annotations.Length != 0 || undone.Redo.Length != 2)
                throw new InvalidOperationException("Undo did not restore the screenshot before pasting and retain both redo steps.");
            Click(editor, "RedoButton");
            Click(editor, "RedoButton");
        }
        Click(editor, "SaveButton");
        var annotation = CaptureStore.LoadEdits(capture).Annotations.Single();
        if (annotation is not { Kind: AnnotationKind.Image, Image: { Border: true, Shadow: true } image } ||
            Images.ReadPastedImage(image)?.PixelWidth != excerpt.PixelWidth)
            throw new InvalidOperationException("The saved screenshot did not retain the image, border, and shadow.");
        editor.Close();

        if (testClipboard)
        {
            VerifyImageTransforms(annotation);
            var bounds = AnnotationGraphics.ImageBounds(annotation);
            var y = (int)Math.Round(bounds.Top + bounds.Height / 2);
            var borderPixel = new Int32Rect((int)Math.Round(bounds.Right), y, 1, 1);
            var shadowPixel = new Int32Rect((int)Math.Ceiling(bounds.Right + 5), y, 1, 1);
            var plain = Images.Compose(page, [annotation with { Image = image with { Border = false, Shadow = false } }]);
            var styled = Images.Compose(page, [annotation]);
            if (ReadPixel(plain, borderPixel).SequenceEqual(ReadPixel(styled, borderPixel)) ||
                ReadPixel(plain, shadowPixel).SequenceEqual(ReadPixel(styled, shadowPixel)))
                throw new InvalidOperationException("The pasted image's border or shadow was missing in the rendered screenshot.");
            await VerifyEditorApply(capture, presets, shadowPixel);
            Console.WriteLine("Verified clipboard image paste, transforms, style, undo and redo, save, and copy.");
        }
    }

    private static void VerifyImageTransforms(Annotation annotation)
    {
        var center = new Point(annotation.Points[0].X, annotation.Points[0].Y);
        var rotated = ElementTransform.Drag(annotation, ElementHandle.Rotate, center - new Vector(0, 30),
            center + new Vector(30, 0), keepAspect: false);
        if (Math.Abs(rotated.Image!.Rotation - 90) > 0.01)
            throw new InvalidOperationException("Dragging the rotation handle did not turn the pasted image.");

        var bounds = AnnotationGraphics.ImageBounds(rotated);
        var rotation = AnnotationGraphics.ImageRotation(rotated);
        var fixedCorner = rotation.Transform(bounds.TopLeft);
        var grip = rotation.Transform(bounds.BottomRight);
        var pointer = grip + rotation.Transform(new Vector(26, -12));
        var resized = ElementTransform.Drag(rotated, ElementHandle.BottomRight, grip, pointer, keepAspect: false);
        var newFixedCorner = AnnotationGraphics.ImageRotation(resized).Transform(AnnotationGraphics.ImageBounds(resized).TopLeft);
        if (ElementTransform.HitHandle(rotated, grip, 1) != ElementHandle.BottomRight ||
            Math.Abs(resized.Image!.Width - bounds.Width - 26) > 0.01 ||
            Math.Abs(resized.Image.Height - bounds.Height + 12) > 0.01 || (newFixedCorner - fixedCorner).Length > 0.01)
            throw new InvalidOperationException("The resize handle did not preserve the opposite corner of the rotated image.");

        var proportional = ElementTransform.Drag(rotated, ElementHandle.BottomRight, grip, pointer, keepAspect: true).Image!;
        if (Math.Abs(proportional.Width / proportional.Height - bounds.Width / bounds.Height) > 0.01)
            throw new InvalidOperationException("Proportional resizing changed the image's aspect ratio.");

        var moved = rotated.Offset(31, -19);
        if (!AnnotationGraphics.HitTest(moved, center + new Vector(31, -19), 0) || moved.Image != rotated.Image)
            throw new InvalidOperationException("Moving a pasted image changed its transform or lost its selection bounds.");
    }

    private static void Click(Window window, string name) => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
}
