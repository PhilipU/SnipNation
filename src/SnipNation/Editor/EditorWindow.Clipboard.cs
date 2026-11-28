using System.Diagnostics;
using System.Windows;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

public partial class EditorWindow
{
    private const string AnnotationClipboardFormat = "SnipNation.Annotation";

    internal async Task CopySelectionAsync()
    {
        if (_selected < 0)
        {
            await CopyAsync();
            return;
        }

        var annotation = Annotations[_selected];
        try
        {
            var copied = await Images.SetClipboardAsync(() => Clipboard.SetDataAsJson(AnnotationClipboardFormat, annotation));
            SetStatus(copied ? null : "Clipboard is busy.");
        }
        catch (Exception error) when (Images.IsFileError(error) || error is ArgumentException or InvalidOperationException)
        {
            SetStatus("Could not copy the element.");
            Trace.TraceWarning("Copy element: {0}", error.Message);
        }
    }

    private void PasteClicked(object sender, RoutedEventArgs e) => Paste();

    private void Paste()
    {
        if (IsCropping || _anchor is not null)
            return;

        try
        {
            if (Clipboard.TryGetData<Annotation>(AnnotationClipboardFormat, out var annotation))
                PasteAnnotation(annotation);
            else if (Images.ReadClipboardImage() is { } source)
                InsertImage(source);
            else
                SetStatus("The clipboard has no image or editor element.");
        }
        catch (Exception error) when (Images.IsFileError(error) || error is ArgumentException or InvalidOperationException)
        {
            SetStatus("Could not paste the clipboard contents.");
            Trace.TraceWarning("Paste: {0}", error.Message);
        }
    }

    private void PasteAnnotation(Annotation annotation)
    {
        if (!CaptureStore.IsValidAnnotation(annotation))
            throw new InvalidDataException("Invalid clipboard element.");

        var bounds = AnnotationGraphics.Create(annotation).Bounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Right) || !double.IsFinite(bounds.Bottom))
            throw new InvalidDataException("Invalid clipboard element bounds.");

        var visible = new Rect(Viewport.TranslatePoint(new Point(), _surface),
            Viewport.TranslatePoint(new Point(Viewport.ViewportWidth, Viewport.ViewportHeight), _surface));
        visible.Intersect(new Rect(0, 0, _image.PixelWidth, _image.PixelHeight));
        var step = 16 / _scale.ScaleX;
        var offset = new Vector(step, step);
        var shifted = bounds;
        shifted.Offset(offset);
        if (!visible.Contains(shifted))
            offset = ImageCenterInViewport() - new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);

        InsertAnnotation(annotation.Offset(offset.X, offset.Y));
    }

    private Point ImageCenterInViewport()
    {
        var center = Viewport.TranslatePoint(new Point(Viewport.ViewportWidth / 2, Viewport.ViewportHeight / 2), _surface);
        return new Point(Math.Clamp(center.X, 0, _image.PixelWidth), Math.Clamp(center.Y, 0, _image.PixelHeight));
    }

    internal void InsertAnnotation(Annotation annotation)
    {
        ClosePresets();
        SelectTool.IsChecked = true;
        Add(annotation);
        _selected = Annotations.Length - 1;
        _surface.Focus();
        SetStatus(null);
        UpdateView();
    }
}
