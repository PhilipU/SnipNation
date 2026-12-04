using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static class Images
{
    private static readonly SemaphoreSlim ClipboardGate = new(1, 1);
    private static readonly ConditionalWeakTable<byte[], BitmapSource?> PastedBitmaps = new();

    internal static BitmapSource Read(string path, int decodeWidth = 0)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = decodeWidth;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    internal static CaptureFile Import(string path, CaptureStore store)
    {
        var image = Read(path);
        return store.SaveCapture(stream => SavePng(image, stream));
    }

    internal static bool CanDropFiles(DragEventArgs e) =>
        e.AllowedEffects.HasFlag(DragDropEffects.Copy) && e.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false);

    internal static string[] DroppedFiles(DragEventArgs e) => CanDropFiles(e) &&
        e.Data.GetData(DataFormats.FileDrop, autoConvert: false) is string[] files
        ? files.Where(Path.IsPathFullyQualified).ToArray() : [];

    internal static BitmapSource ReadRendered(CaptureFile capture)
    {
        var edits = CaptureStore.LoadEdits(capture);
        return Compose(Crop(Read(capture.OriginalPath), edits.Crop), edits.Annotations);
    }

    internal static uint DominantBackground(BitmapSource image)
    {
        var scale = Math.Min(1, 64.0 / Math.Max(image.PixelWidth, image.PixelHeight));
        var sample = scale < 1 ? new TransformedBitmap(image, new ScaleTransform(
            Math.Max(scale, 1.0 / image.PixelWidth), Math.Max(scale, 1.0 / image.PixelHeight))) : image;
        var converted = new FormatConvertedBitmap(sample, PixelFormats.Bgra32, null, 0);
        var pixels = new uint[converted.PixelWidth * converted.PixelHeight];
        converted.CopyPixels(pixels, converted.PixelWidth * sizeof(uint), 0);
        var dominant = pixels.Where(pixel => pixel >= 0x80000000u)
            .GroupBy(pixel => pixel & 0x00F0F0F0u)
            .MaxBy(group => group.Count());
        return (dominant?.First() ?? 0xFFFFFFFFu) | 0xFF000000u;
    }

    internal static string? PickFile(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open image",
            Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.webp;*.heic;*.avif|All files|*.*"
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    internal static async Task<ExternalImage?> OpenExternalAsync(Window owner, string path)
    {
        try
        {
            return await Task.Run(() => ReadExternal(path));
        }
        catch (Exception error) when (IsFileError(error) || error is ArgumentException)
        {
            Trace.TraceWarning("Open image: {0}", error.Message);
            var message = error is NotSupportedException
                ? "This image cannot be edited in place. Drag it into the gallery to edit a copy."
                : "Could not open the image.";
            if (owner.IsVisible)
                MessageBox.Show(owner, message, "SnipNation", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                MessageBox.Show(message, "SnipNation", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    internal static ExternalImage ReadExternal(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count != 1 || (decoder is PngBitmapDecoder && IsAnimatedPng(stream)))
            throw new NotSupportedException("In-place editing requires a single-frame image.");

        var format = decoder.CodecInfo.ContainerFormat;
        try
        {
            _ = BitmapEncoder.Create(format).CodecInfo;
        }
        catch (Exception error) when (IsFileError(error) || error is ArgumentException or InvalidOperationException)
        {
            throw new NotSupportedException("This format does not have an available encoder.", error);
        }
        var bitmap = decoder.Frames[0];
        bitmap.Freeze();
        return new ExternalImage(path, bitmap, format);
    }

    private static bool IsAnimatedPng(Stream stream)
    {
        // The Windows PNG decoder can expose only the first frame of an animated PNG.
        stream.Position = 8;
        Span<byte> header = stackalloc byte[8];
        while (stream.Position <= stream.Length - header.Length)
        {
            stream.ReadExactly(header);
            if (header[4..].SequenceEqual("acTL"u8))
                return true;
            if (header[4..].SequenceEqual("IDAT"u8))
                break;
            stream.Seek(BinaryPrimitives.ReadUInt32BigEndian(header) + 4L, SeekOrigin.Current);
        }
        return false;
    }

    internal static void SaveExternal(ExternalImage image, BitmapSource rendered) =>
        CaptureStore.WriteFile(image.Path, stream =>
        {
            var encoder = BitmapEncoder.Create(image.Format);
            if (encoder is JpegBitmapEncoder jpeg)
                jpeg.QualityLevel = 92;
            Encode(rendered, stream, encoder);
        });

    internal static BitmapSource? ReadClipboardImage()
    {
        if (Clipboard.TryGetData<MemoryStream>("PNG", out var stream))
        {
            using (stream)
                return DecodePng(stream);
        }
        return Clipboard.GetImage();
    }

    internal static BitmapSource? ReadPastedImage(PastedImage image) => PastedBitmaps.GetValue(image.Png, static png =>
    {
        try
        {
            using var stream = new MemoryStream(png, writable: false);
            return DecodePng(stream);
        }
        catch (Exception error) when (IsFileError(error) || error is ArgumentException or InvalidOperationException)
        {
            Trace.TraceWarning("Read pasted image: {0}", error.Message);
            return null;
        }
    });

    private static BitmapSource DecodePng(Stream stream)
    {
        var image = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        image.Freeze();
        return image;
    }

    internal static ImageSource ReadPreview(CaptureFile capture)
    {
        const int thumbnailSize = 240;
        try
        {
            var edits = CaptureStore.LoadEdits(capture);
            if (edits.Crop is not null || edits.Annotations.Any(UsesImageFilter))
            {
                var cropped = Crop(Read(capture.OriginalPath), edits.Crop);
                var scale = Math.Min(1, (double)thumbnailSize / Math.Max(cropped.PixelWidth, cropped.PixelHeight));
                return Render(cropped, edits.Annotations, scale);
            }

            var preview = Read(capture.OriginalPath, thumbnailSize);
            if (edits.Annotations.Length == 0)
                return preview;

            using var stream = File.OpenRead(capture.OriginalPath);
            var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
            var original = decoder.Frames[0];
            var group = new DrawingGroup();
            using (var context = group.Open())
                Draw(context, preview, new Size(original.PixelWidth, original.PixelHeight), edits.Annotations);

            var thumbnail = new DrawingImage(group);
            thumbnail.Freeze();
            return thumbnail;
        }
        catch (Exception error) when (IsFileError(error))
        {
            return Read(capture.OriginalPath, thumbnailSize);
        }
    }

    internal static BitmapSource Crop(BitmapSource original, PixelRect? selection)
    {
        if (selection is not { } crop)
            return original;

        if (!crop.FitsWithin(original.PixelWidth, original.PixelHeight))
            throw new InvalidDataException("The crop is outside the original screenshot.");

        var image = new CroppedBitmap(original, new Int32Rect(crop.X, crop.Y, crop.Width, crop.Height));
        image.Freeze();
        return image;
    }

    internal static void SavePng(BitmapSource image, Stream stream) =>
        Encode(image, stream, new PngBitmapEncoder());

    internal static void SaveJpeg(BitmapSource image, Stream stream) =>
        Encode(image, stream, new JpegBitmapEncoder { QualityLevel = 92 });

    internal static Action<BitmapSource, Stream>? EncoderFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => SavePng,
        ".jpg" or ".jpeg" => SaveJpeg,
        _ => null
    };

    private static void Encode(BitmapSource image, Stream stream, BitmapEncoder encoder)
    {
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(stream);
    }

    internal static void Draw(DrawingContext context, BitmapSource image, Size size, IEnumerable<Annotation> annotations)
    {
        var bounds = new Rect(size);
        context.PushClip(new RectangleGeometry(bounds));
        context.DrawImage(image, bounds);
        // Filters sample the screenshot. Draw them below covers and other annotations.
        foreach (var annotation in annotations)
            if (UsesImageFilter(annotation))
                DrawFilteredRegion(context, image, bounds, annotation);
        foreach (var annotation in annotations)
            if (!UsesImageFilter(annotation))
                context.DrawDrawing(AnnotationGraphics.Create(annotation));
        context.Pop();
    }

    private static bool UsesImageFilter(Annotation annotation) =>
        annotation is { Kind: AnnotationKind.Obscure, Filter: not ObscureFilter.Cover };

    private static void DrawFilteredRegion(DrawingContext context, BitmapSource image, Rect bounds, Annotation annotation)
    {
        var first = annotation.Points[0];
        var last = annotation.Points[1];
        var mask = new RectangleGeometry(new Rect(new Point(first.X, first.Y), new Point(last.X, last.Y)))
        {
            Transform = new MatrixTransform(AnnotationGraphics.Placement(annotation))
        };
        var sampled = ObscureEffects.Apply(image, annotation.Filter, ObscureEffects.Strength(annotation.Size));
        var effect = new DrawingGroup { ClipGeometry = mask };
        RenderOptions.SetBitmapScalingMode(effect, BitmapScalingMode.Linear);
        using (var drawing = effect.Open())
            drawing.DrawImage(sampled, bounds);
        context.DrawDrawing(effect);
    }

    internal static BitmapSource Compose(BitmapSource image, IReadOnlyList<Annotation> annotations) =>
        annotations.Count == 0 ? image : Render(image, annotations, 1);

    internal static BitmapSource Preview(BitmapSource image, IReadOnlyList<Annotation> annotations, int maxDimension)
    {
        var scale = (double)maxDimension / Math.Max(image.PixelWidth, image.PixelHeight);
        return scale >= 1 ? Compose(image, annotations) : Render(image, annotations, scale);
    }

    private static BitmapSource Render(BitmapSource image, IReadOnlyList<Annotation> annotations, double scale)
    {
        var width = Math.Max(1, (int)Math.Round(image.PixelWidth * scale));
        var height = Math.Max(1, (int)Math.Round(image.PixelHeight * scale));
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform((double)width / image.PixelWidth, (double)height / image.PixelHeight));
            Draw(context, image, new Size(image.PixelWidth, image.PixelHeight), annotations);
            context.Pop();
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    internal static Task<bool> CopyAsync(BitmapSource image) => SetClipboardAsync(() => Clipboard.SetImage(image));

    internal static async Task<bool> SetClipboardAsync(Action write)
    {
        await ClipboardGate.WaitAsync();
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    write();
                    return true;
                }
                catch (ExternalException)
                {
                    if (attempt < 2)
                        await Task.Delay(50);
                }
            }
            return false;
        }
        finally
        {
            ClipboardGate.Release();
        }
    }

    internal static bool IsFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or FormatException or NotSupportedException or ExternalException;
}

internal sealed record ExternalImage(string Path, BitmapSource Bitmap, Guid Format);
