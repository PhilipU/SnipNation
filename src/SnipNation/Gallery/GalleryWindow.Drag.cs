using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using SnipNation.Imaging;

namespace SnipNation.Gallery;

public partial class GalleryWindow
{
    internal event Func<string[], bool>? ImportImagesRequested;

    private void ImageDragOver(object sender, DragEventArgs e)
    {
        e.Effects = !IsDragging && Images.CanDropFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropImages(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;
        if (IsDragging || Images.DroppedFiles(e) is not { Length: > 0 } files)
            return;

        Activate();
        CancelDismissal();
        if (ImportImagesRequested?.Invoke(files) == true)
            e.Effects = DragDropEffects.Copy;
    }

    private GalleryItem? _dragItem;
    private Point _dragStart;

    internal bool IsDragging { get; private set; }
    internal event Action? DragCompleted;

    private void BeginThumbnailDrag(object sender, MouseButtonEventArgs e)
    {
        _dragItem = e.ClickCount == 1 ? ItemFromEvent(e) : null;
        _dragStart = e.GetPosition(PreviewList);
    }

    private void MoveThumbnailDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !PreviewList.IsMouseCaptured)
            _dragItem = null;
        if (_dragItem is not { } item || IsDragging)
            return;

        var distance = e.GetPosition(PreviewList) - _dragStart;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragItem = null;
        e.Handled = true;
        IsDragging = true;
        PreviewList.ReleaseMouseCapture();
        CancelDismissal();
        DirectoryInfo? temporary = null;
        try
        {
            temporary = Directory.CreateTempSubdirectory("snipnation-export-");
            var file = Path.Combine(temporary.FullName, $"SnipNation-{item.Capture.Id}.png");
            using (var stream = File.Create(file))
                Images.SavePng(Images.ReadRendered(item.Capture), stream);

            var data = new DataObject(DataFormats.FileDrop, new[] { file });
            var result = DragDrop.DoDragDrop(PreviewList, data, DragDropEffects.Copy);
            if (result == DragDropEffects.Copy)
                Hide();
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            ShowStatus("Could not drag the screenshot.");
            Trace.TraceWarning("Drag screenshot: {0}", error.Message);
        }
        finally
        {
            // The drop target copies the file during the synchronous drop.
            try
            {
                temporary?.Delete(recursive: true);
            }
            catch (Exception error) when (Images.IsFileError(error))
            {
                Trace.TraceWarning("Clean up screenshot export: {0}", error.Message);
            }
            IsDragging = false;
            if (IsVisible && !IsActive)
                Hide();
            _ = Dispatcher.InvokeAsync(() => DragCompleted?.Invoke());
        }
    }
}
