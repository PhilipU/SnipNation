using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

public partial class EditorWindow
{
    private ImageHandle? _imageHandle;

    private Annotation? SelectedImage => _selected >= 0 && Annotations[_selected] is { Image: not null } image ? image : null;

    private void PasteImageClicked(object sender, RoutedEventArgs e) => PasteImage();

    private void PasteImage()
    {
        if (IsCropping || _anchor is not null)
            return;

        try
        {
            if (Images.ReadClipboardImage() is not { } source)
            {
                SetStatus("The clipboard has no image.");
                return;
            }

            InsertImage(source);
        }
        catch (Exception error) when (Images.IsFileError(error) || error is ArgumentException or InvalidOperationException)
        {
            SetStatus("Could not paste the image.");
            Trace.TraceWarning("Paste image: {0}", error.Message);
        }
    }

    internal void InsertImage(BitmapSource source)
    {
        using var png = new MemoryStream();
        Images.SavePng(source, png);
        var scale = Math.Min(1, Math.Min(_image.PixelWidth / (2.0 * source.PixelWidth),
            _image.PixelHeight / (2.0 * source.PixelHeight)));
        var image = new PastedImage(png.ToArray(), Math.Max(1, scale * source.PixelWidth), Math.Max(1, scale * source.PixelHeight));
        var center = Viewport.TranslatePoint(new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2), _surface);
        var point = new ImagePoint(Math.Clamp(center.X, 0, _image.PixelWidth), Math.Clamp(center.Y, 0, _image.PixelHeight));
        ClosePresets();
        SelectTool.IsChecked = true;
        Add(new Annotation(AnnotationKind.Image, [point], Brand.Argb("Background"), 3, Image: image));
        _selected = Annotations.Length - 1;
        _surface.Focus();
        SetStatus(null);
        UpdateView();
    }

    private Cursor ImageCursor(Point point)
    {
        if (SelectedImage is not { } image)
            return Cursors.Arrow;

        return ImageTransform.HitHandle(image, point, _scale.ScaleX) switch
        {
            ImageHandle.Rotate => Cursors.Hand,
            ImageHandle.TopLeft or ImageHandle.BottomRight => Cursors.SizeNWSE,
            ImageHandle.TopRight or ImageHandle.BottomLeft => Cursors.SizeNESW,
            _ => AnnotationGraphics.HitTest(image, point, 0) ? Cursors.SizeAll : Cursors.Arrow
        };
    }
}
