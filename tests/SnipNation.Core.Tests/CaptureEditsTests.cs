using SnipNation.Core;
using Xunit;

namespace SnipNation.Core.Tests;

public sealed class CaptureEditsTests
{
    [Fact]
    public void AnnotationChangesPreserveEarlierSnapshotsAndTheCrop()
    {
        var first = new Annotation(AnnotationKind.Text, [new(4, 8)], 0xFFFFFFFF, 20, "First");
        var second = first with { Text = "Second" };
        var updated = first with { Text = "Updated" };
        var crop = new PixelRect(10, 12, 100, 80);
        var original = new CaptureEdits([first], crop);

        var added = original.Add(second);
        var replaced = added.ReplaceAt(0, updated);
        var removed = replaced.RemoveAt(1);

        Assert.Equal(first, Assert.Single(original.Annotations));
        Assert.Equal(new[] { first, second }, added.Annotations);
        Assert.Equal(new[] { updated, second }, replaced.Annotations);
        Assert.Equal(updated, Assert.Single(removed.Annotations));
        Assert.Equal(crop, removed.Crop);
    }

    [Theory]
    [InlineData(90, 70, 10, 10, true)]
    [InlineData(90, 70, 11, 10, false)]
    [InlineData(90, 70, 10, 11, false)]
    [InlineData(-1, 0, 5, 5, false)]
    [InlineData(0, -1, 5, 5, false)]
    [InlineData(0, 0, 0, 10, false)]
    [InlineData(int.MaxValue, 0, 2, 1, false)]
    [InlineData(0, int.MaxValue, 1, 2, false)]
    public void CropMustBeNonEmptyAndFitWithinTheImage(int x, int y, int width, int height, bool fits)
    {
        Assert.Equal(fits, new PixelRect(x, y, width, height).FitsWithin(100, 80));
    }
}
