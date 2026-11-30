using System.Windows;
using System.Windows.Media.Imaging;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Imaging;

namespace SnipNation.Screenshots;

public partial class ScreenshotApp
{
    private static async Task VerifyAnnotationClipboard(BitmapSource page, CaptureStore store, ToolPresets presets)
    {
        var annotations = store.Recent(20).SelectMany(capture => CaptureStore.LoadEdits(capture).Annotations)
            .DistinctBy(annotation => annotation.Kind).ToArray();
        if (annotations.Length != Enum.GetValues<AnnotationKind>().Length)
            throw new InvalidOperationException("The clipboard test needs one example of each editor element.");

        var from = store.SaveCapture(stream => Images.SavePng(page, stream));
        var source = new EditorWindow(from, page, CaptureStore.ReadEdits(from), presets);
        ShowForScreenshot(source);
        var excerpt = Images.Crop(page, new PixelRect(45, 27, 320, 220));
        var to = store.SaveCapture(stream => Images.SavePng(excerpt, stream));
        var destination = new EditorWindow(to, excerpt, CaptureStore.ReadEdits(to), presets);
        ShowForScreenshot(destination);

        foreach (var annotation in annotations)
        {
            source.InsertAnnotation(annotation);
            await source.CopySelectionAsync();
            destination.Paste();
        }
        Click(source, "SaveButton");
        Click(destination, "SaveButton");
        source.Close();
        destination.Close();

        var pasted = CaptureStore.LoadEdits(to).Annotations;
        if (pasted.Length != annotations.Length)
            throw new InvalidOperationException("Pasting did not preserve each editor element as an editable annotation.");

        var canvas = new Rect(0, 0, excerpt.PixelWidth, excerpt.PixelHeight);
        foreach (var (original, copy) in annotations.Zip(pasted))
        {
            var transform = copy.Transform;
            if (transform is { } placed && original.Transform is { } before)
                transform = placed with { X = before.X, Y = before.Y };
            if ((copy with { Points = original.Points, Image = original.Image, Transform = transform }) != original ||
                copy.Points.Length != original.Points.Length ||
                original.Image is { } image && (copy.Image is not { } pastedImage ||
                    (pastedImage with { Png = image.Png }) != image || !pastedImage.Png.SequenceEqual(image.Png)))
                throw new InvalidOperationException($"Pasting changed the content or style of the {original.Kind} element.");

            var dx = copy.Points[0].X - original.Points[0].X;
            var dy = copy.Points[0].Y - original.Points[0].Y;
            if (original.Offset(dx, dy).Points.Zip(copy.Points).Any(pair =>
                Math.Abs(pair.First.X - pair.Second.X) > 0.001 || Math.Abs(pair.First.Y - pair.Second.Y) > 0.001))
                throw new InvalidOperationException($"Pasting distorted the {original.Kind} element.");

            var bounds = AnnotationGraphics.Create(copy).Bounds;
            if (!canvas.Contains(new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2)))
                throw new InvalidOperationException($"The pasted {original.Kind} element is outside the destination screenshot.");
        }

        Console.WriteLine("Verified editable clipboard copies of every element kind between screenshots.");
    }
}
