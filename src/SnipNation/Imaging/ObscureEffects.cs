using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnipNation.Core;

namespace SnipNation.Imaging;

internal static class ObscureEffects
{
    internal const int MaxStrength = AnnotationStyle.MaximumSize;
    private const int Channels = 4;
    private static readonly ConditionalWeakTable<BitmapSource, EffectCache> Cache = new();

    internal static int Strength(double size) => (int)Math.Round(Math.Clamp(size, 0, MaxStrength));

    internal static BitmapSource Apply(BitmapSource image, ObscureFilter filter, int size) =>
        size == 0 ? image : Cache.GetOrCreateValue(image).Get(image, filter, size);

    private static BitmapSource Render(BitmapSource image, ObscureFilter filter, int size)
    {
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        if (filter == ObscureFilter.Blur)
        {
            var scaled = new TransformedBitmap(image, new ScaleTransform(
                Math.Ceiling((double)width / size) / width, Math.Ceiling((double)height / size) / height));
            scaled.Freeze();
            return scaled;
        }

        var stride = checked(width * Channels);
        var source = image.Format == PixelFormats.Pbgra32 ? image :
            new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var pixels = new byte[checked(stride * height)];
        source.CopyPixels(pixels, stride, 0);

        if (filter == ObscureFilter.Pixelate)
        {
            Pixelate(pixels, width, height, size);
        }
        else
        {
            var work = new byte[pixels.Length];
            var gaussian = filter == ObscureFilter.GaussianBlur;
            // Three smaller box passes approximate a Gaussian profile on both axes.
            var radius = gaussian ? Math.Max(1, (int)Math.Round(size / 2.0)) : size;
            for (var pass = 0; pass < (gaussian ? 3 : 1); pass++)
            {
                if (filter != ObscureFilter.VerticalBlur)
                {
                    BlurLines(pixels, work, height, width, stride, Channels, radius);
                    (pixels, work) = (work, pixels);
                }
                if (filter != ObscureFilter.HorizontalBlur)
                {
                    BlurLines(pixels, work, width, height, Channels, stride, radius);
                    (pixels, work) = (work, pixels);
                }
            }
        }

        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static void Pixelate(byte[] pixels, int width, int height, int size)
    {
        Span<int> sum = stackalloc int[Channels];
        for (var top = 0; top < height; top += size)
        for (var left = 0; left < width; left += size)
        {
            var bottom = Math.Min(top + size, height);
            var right = Math.Min(left + size, width);
            var area = (right - left) * (bottom - top);
            sum.Clear();
            for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var offset = (y * width + x) * Channels;
                for (var channel = 0; channel < Channels; channel++)
                    sum[channel] += pixels[offset + channel];
            }
            for (var channel = 0; channel < Channels; channel++)
                sum[channel] /= area;
            for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var offset = (y * width + x) * Channels;
                for (var channel = 0; channel < Channels; channel++)
                    pixels[offset + channel] = (byte)sum[channel];
            }
        }
    }

    private static void BlurLines(byte[] source, byte[] output, int lines, int length, int lineStep, int pixelStep, int radius)
    {
        var samples = radius * 2 + 1;
        Span<int> sum = stackalloc int[Channels];
        for (var line = 0; line < lines; line++)
        {
            var first = line * lineStep;
            sum.Clear();
            for (var sample = -radius; sample <= radius; sample++)
            {
                var from = first + Math.Clamp(sample, 0, length - 1) * pixelStep;
                for (var channel = 0; channel < Channels; channel++)
                    sum[channel] += source[from + channel];
            }
            for (var pixel = 0; pixel < length; pixel++)
            {
                var to = first + pixel * pixelStep;
                var leaving = first + Math.Max(0, pixel - radius) * pixelStep;
                var entering = first + Math.Min(length - 1, pixel + radius + 1) * pixelStep;
                for (var channel = 0; channel < Channels; channel++)
                {
                    output[to + channel] = (byte)((sum[channel] + samples / 2) / samples);
                    sum[channel] += source[entering + channel] - source[leaving + channel];
                }
            }
        }
    }

    private sealed class EffectCache
    {
        private const long SizeLimit = 128L * 1024 * 1024;
        private readonly Dictionary<(ObscureFilter Filter, int Size), BitmapSource> _images = [];
        private long _bytes;

        internal BitmapSource Get(BitmapSource image, ObscureFilter filter, int size)
        {
            if (size == 1 && filter is ObscureFilter.Pixelate or ObscureFilter.Blur)
                return image;

            lock (_images)
            {
                if (_images.TryGetValue((filter, size), out var cached))
                    return cached;

                var result = Render(image, filter, size);
                var bytes = (long)result.PixelWidth * result.PixelHeight * Channels;
                if (_bytes + bytes > SizeLimit)
                {
                    _images.Clear();
                    _bytes = 0;
                }
                _images[(filter, size)] = result;
                _bytes += bytes;
                return result;
            }
        }
    }
}
