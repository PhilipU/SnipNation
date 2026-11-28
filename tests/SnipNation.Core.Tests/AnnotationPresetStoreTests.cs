using SnipNation.Core;
using Xunit;

namespace SnipNation.Core.Tests;

public sealed class AnnotationPresetStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("snipnation-presets-").FullName;

    [Fact]
    public void SavingADefaultReplacesOnlyItsToolAndSlot()
    {
        var directory = Path.Combine(_root, "Presets");
        var defaults = new AnnotationPresetStore(directory);
        var original = new AnnotationStyle(0xFFC6FA78, 4);
        var edited = new AnnotationStyle(0xFFA0A0A0, 8, StrokePattern.Dotted, ArrowheadStyle.DoubleEnded);
        var line = new AnnotationStyle(0xFFFFFFFF, 3, StrokePattern.Dashed);
        const int slot = 2;

        Assert.Null(defaults.Load(AnnotationKind.Arrow, slot));
        defaults.Save(AnnotationKind.Arrow, slot, original);
        defaults.Save(AnnotationKind.Line, slot, line);
        defaults.Save(AnnotationKind.Arrow, slot + 1, original);

        var placed = original.CreateAnnotation(AnnotationKind.Arrow, [new(0, 0), new(30, 20)], slot);
        defaults.Save(AnnotationKind.Arrow, slot, edited);

        var reopened = new AnnotationPresetStore(directory);
        var nextStyle = Assert.IsType<AnnotationStyle>(reopened.Load(AnnotationKind.Arrow, slot));
        var next = nextStyle.CreateAnnotation(AnnotationKind.Arrow, placed.Points, slot);
        Assert.Equal(edited, next.Style);
        Assert.Equal(slot, next.PresetIndex);
        Assert.Equal(original, placed.Style);
        Assert.Equal(line, reopened.Load(AnnotationKind.Line, slot));
        Assert.Equal(original, reopened.Load(AnnotationKind.Arrow, slot + 1));
        Assert.Null(reopened.Load(AnnotationKind.Arrow, 0));
    }

    [Fact]
    public void ATextPresetFromTheFirstReleaseCanBeOverwritten()
    {
        File.WriteAllText(Path.Combine(_root, "Text-3.json"), """
            {"argb":4294967295,"size":24,"pattern":"Solid","arrowhead":"Filled","bold":true}
            """);
        var defaults = new AnnotationPresetStore(_root);
        var legacy = Assert.IsType<AnnotationStyle>(defaults.Load(AnnotationKind.Text, 2));
        Assert.Equal(new AnnotationStyle(0xFFFFFFFF, 24, Bold: true), legacy);

        var replacement = legacy with { Font = AnnotationFont.Monospace, Outline = true };
        defaults.Save(AnnotationKind.Text, 2, replacement);
        Assert.Equal(replacement, new AnnotationPresetStore(_root).Load(AnnotationKind.Text, 2));
    }

    [Fact]
    public void ExpandedPresetsKeepExistingSlotsAfterFourFixedStyles()
    {
        var defaults = new AnnotationPresetStore(_root);
        var style = new AnnotationStyle(0xFFFF00FF, 6);
        defaults.Save(AnnotationKind.Frame, 0, style);

        Assert.Equal(style, defaults.Load(AnnotationKind.Frame, AnnotationPresetStore.IndexAt(4)));
        Assert.Equal(9, AnnotationPresetStore.PositionOf(5));
        Assert.Equal(12, AnnotationPresetStore.SlotCount);
        for (var position = 0; position < AnnotationPresetStore.SlotCount; position++)
        {
            var index = AnnotationPresetStore.IndexAt(position);
            Assert.Equal(position, AnnotationPresetStore.PositionOf(index));
            Assert.Equal(position >= 4, AnnotationPresetStore.IsEditable(index));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => defaults.Save(AnnotationKind.Frame, AnnotationPresetStore.IndexAt(0), style));
        var last = AnnotationPresetStore.IndexAt(11);
        defaults.Save(AnnotationKind.Frame, last, style);
        Assert.Equal(style, defaults.Load(AnnotationKind.Frame, last));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
