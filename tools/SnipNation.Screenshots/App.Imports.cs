using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Gallery;
using SnipNation.Imaging;
using SnipNation.Windows;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
    private static void VerifyExternalImageSaving(BitmapSource page, string folder, ToolPresets presets)
    {
        var path = Path.Combine(folder, "External document.jpeg");
        CaptureStore.WriteFile(path, stream => Images.SaveJpeg(page, stream));
        var original = File.ReadAllBytes(path);
        var source = Images.ReadExternal(path);
        var editor = new EditorWindow(source, presets);
        ShowForScreenshot(editor);
        var first = new Annotation(AnnotationKind.Obscure, [new(60, 48), new(112, 90)], 0xFF5C2ECE, 1);
        var second = first with { Points = [new(150, 48), new(202, 90)], Argb = 0xFF0BA550 };
        editor.InsertAnnotation(first);

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Click(editor, "SaveButton");
            editor.Close();
            if (!editor.IsVisible || !((Button)editor.FindName("SaveButton")).IsEnabled ||
                ((TextBlock)editor.FindName("StatusText")).Visibility != Visibility.Visible ||
                !original.SequenceEqual(File.ReadAllBytes(path)))
                throw new InvalidOperationException("A failed external save lost the file or the pending edit.");
        }

        Click(editor, "SaveButton");
        var saved = Images.ReadExternal(path);
        if (saved.Format != source.Format || original.SequenceEqual(File.ReadAllBytes(path)) ||
            !Matches(saved.Bitmap, 86, 0xFF5C2ECE))
            throw new InvalidOperationException("Save did not replace the original JPEG with the edited image.");

        editor.InsertAnnotation(second);
        editor.Close();
        saved = Images.ReadExternal(path);
        if (editor.IsVisible || saved.Format != source.Format || !Matches(saved.Bitmap, 86, 0xFF5C2ECE) ||
            !Matches(saved.Bitmap, 176, 0xFF0BA550) || Directory.GetFiles(folder, "External document*").Length != 1)
            throw new InvalidOperationException("Closing did not save both edits to the same external file.");

        var tiff = Path.Combine(folder, "Multipage.tiff");
        CaptureStore.WriteFile(tiff, stream =>
        {
            var encoder = new TiffBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(page));
            encoder.Frames.Add(BitmapFrame.Create(page));
            encoder.Save(stream);
        });
        AssertOpenBlocked(tiff);

        var apng = Path.Combine(folder, "Animated.png");
        // A generated one-pixel image with two frames.
        File.WriteAllBytes(apng, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAACGFjVEwAAAACAAAAAPONk3AAAAAaZmNUTAAAAAAAAAABAAAAAQAAAAAAAAAAAAEABAAAUOEd2gAAAAxJREFUeJxj+M/AAAADAQEAyf6S7wAAABpmY1RMAAAAAQAAAAEAAAABAAAAAAAAAAAAAQAEAADLkvcOAAAAEGZkQVQAAAACeJxjYGD4DwABAwEAaL/t9AAAAABJRU5ErkJggg=="));
        AssertOpenBlocked(apng);
        Console.WriteLine("Verified in-place JPEG saves, safe retry after a file lock, and protection for multi-frame images.");

        static void AssertOpenBlocked(string file)
        {
            var bytes = File.ReadAllBytes(file);
            try
            {
                Images.ReadExternal(file);
                throw new InvalidOperationException("A multi-frame image was opened for single-frame replacement.");
            }
            catch (NotSupportedException)
            {
                if (!File.ReadAllBytes(file).SequenceEqual(bytes))
                    throw new InvalidOperationException("Opening an unsupported file modified the file.");
            }
        }

        static bool Matches(BitmapSource image, int x, uint argb)
        {
            var pixel = ReadPixel(image, new Int32Rect(x, 69, 1, 1));
            return Math.Abs(pixel[0] - (int)(argb & 255)) <= 8 &&
                Math.Abs(pixel[1] - (int)((argb >> 8) & 255)) <= 8 &&
                Math.Abs(pixel[2] - (int)((argb >> 16) & 255)) <= 8;
        }
    }

    private static async Task VerifyImageFileDrops(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var image = store.SaveCapture(stream => Images.SavePng(page, stream));
        var workArea = SystemParameters.WorkArea;
        var source = new Window
        {
            Content = new Border { Background = Brushes.White }, Width = 160, Height = 90, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = workArea.Left + 12, Top = workArea.Top + 12
        };
        var hadCursor = NativeMethods.GetCursorPos(out var cursor);
        ShowForScreenshot(source, activate: true);
        var gallery = new GalleryWindow();
        var editor = new EditorWindow(image, page, CaptureStore.ReadEdits(image), presets);
        try
        {
            CaptureFile? imported = null;
            gallery.ImportImagesRequested += files =>
            {
                imported = Images.Import(files.Single(), store);
                gallery.AddOrUpdate(imported, Images.ReadPreview(imported));
                return true;
            };
            gallery.Present(activate: true, new WindowInteropHelper(source).Handle);
            await DragFile(gallery, new Point(90, 120));
            if (imported is null || imported == image || !gallery.HasCapture(imported) || !File.Exists(image.OriginalPath))
                throw new InvalidOperationException("Dropping a file did not add an independent gallery image.");
            gallery.Hide();

            ShowForScreenshot(editor, activate: true);
            var surface = (EditorSurface)((Decorator)editor.FindName("CanvasHost")).Child;
            var position = new Point(260, 210);
            await DragFile(surface, position);
            Click(editor, "SaveButton");
            if (CaptureStore.LoadEdits(image).Annotations is not [{ Kind: AnnotationKind.Image, Image: not null } overlay] ||
                Math.Abs(overlay.Points[0].X - position.X) > 2 || Math.Abs(overlay.Points[0].Y - position.Y) > 2 ||
                !File.Exists(image.OriginalPath))
                throw new InvalidOperationException("Dropping a file did not insert an editable overlay at the pointer.");
        }
        finally
        {
            gallery.CloseForExit();
            editor.Close();
            source.Close();
            if (hadCursor)
                SetCursorPos(cursor.X, cursor.Y);
        }
        Console.WriteLine("Verified native file drops into the gallery and onto the editor canvas.");

        async Task DragFile(FrameworkElement target, Point position)
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var finished = new TaskCompletionSource<DragDropEffects>(TaskCreationOptions.RunContinuationsAsynchronously);
            DragEventHandler enter = (_, _) => entered.TrySetResult();
            MouseButtonEventHandler begin = (_, e) =>
            {
                e.Handled = true;
                started.TrySetResult();
                var data = new DataObject(DataFormats.FileDrop, new[] { image.OriginalPath });
                finished.TrySetResult(DragDrop.DoDragDrop(source, data, DragDropEffects.Copy));
            };
            target.AddHandler(DragDrop.PreviewDragEnterEvent, enter, handledEventsToo: true);
            source.PreviewMouseLeftButtonDown += begin;
            try
            {
                var end = target.PointToScreen(position);
                await MoveMouse((FrameworkElement)source.Content, new Point(35, 18));
                var driver = Task.Run(async () =>
                {
                    mouse_event(0x0002, 0, 0, 0, 0);
                    try
                    {
                        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                        SetCursorPos((int)Math.Round(end.X), (int)Math.Round(end.Y));
                        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    }
                    finally
                    {
                        mouse_event(0x0004, 0, 0, 0, 0);
                    }
                });
                await driver;
                if (await finished.Task.WaitAsync(TimeSpan.FromSeconds(5)) != DragDropEffects.Copy)
                    throw new InvalidOperationException("The image did not reach its drop target.");
            }
            finally
            {
                target.RemoveHandler(DragDrop.PreviewDragEnterEvent, enter);
                source.PreviewMouseLeftButtonDown -= begin;
            }
        }
    }
}
