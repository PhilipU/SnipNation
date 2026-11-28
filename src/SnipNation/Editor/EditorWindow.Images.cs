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

    internal void InsertImage(BitmapSource source)
    {
        using var png = new MemoryStream();
        Images.SavePng(source, png);
        var scale = Math.Min(1, Math.Min(_image.PixelWidth / (2.0 * source.PixelWidth),
            _image.PixelHeight / (2.0 * source.PixelHeight)));
        var image = new PastedImage(png.ToArray(), Math.Max(1, scale * source.PixelWidth), Math.Max(1, scale * source.PixelHeight));
        var center = ImageCenterInViewport();
        InsertAnnotation(new Annotation(AnnotationKind.Image, [new(center.X, center.Y)], Brand.Argb("Background"), 3,
            Image: image));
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
