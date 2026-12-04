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
