using System.ComponentModel;
using System.Globalization;
using System.Windows.Media.Imaging;
using ModelContextProtocol;
using SnipNation.Core;
using SnipNation.Editor;
using SnipNation.Imaging;

namespace SnipNation.Mcp;

internal enum EditAction
{
    Add,
    Update,
    Remove,
    Crop,
    Reset
}

internal enum ObscureEffect
{
    Blur = (int)ObscureFilter.Blur,
    Pixelate = (int)ObscureFilter.Pixelate,
    GaussianBlur = (int)ObscureFilter.GaussianBlur,
    BoxBlur = (int)ObscureFilter.BoxBlur,
    HorizontalBlur = (int)ObscureFilter.HorizontalBlur,
    VerticalBlur = (int)ObscureFilter.VerticalBlur
}

internal sealed record ControlStylePatch(ControlShape? Shape = null,
    [property: Description("Selected state for check boxes, radio buttons, and toggle switches.")] bool? Checked = null,
    [property: Description("Slider or progress bar value from 0 through 100.")] int? Percent = null);

internal sealed record StylePatch(
    [property: Description("Color as #RRGGBB or #AARRGGBB. Alpha is optional.")] string? Color = null,
    [property: Description("Stroke width, text size, marker diameter, or obscure strength from 0 through 1,000 image pixels. Obscure uses whole pixels.")] double? Size = null,
    StrokePattern? Pattern = null,
    ArrowheadStyle? Arrowhead = null,
    bool? Bold = null,
    AnnotationFont? Font = null,
    bool? Outline = null,
    [property: Description("Geometry for an outlined frame or a filled shape. Set the alpha in color to change fill opacity.")]
    FrameShape? Frame = null,
    NumberShape? Marker = null,
    ConnectorStyle? Connector = null,
    [property: Description("Blur or pixelation method for an obscure region.")] ObscureEffect? Filter = null,
    [property: Description("Shape and state for a Windows control annotation.")] ControlStylePatch? Control = null,
    [property: Description("Body shape for a speech bubble.")] SpeechBubbleShape? Bubble = null)
{
    internal AnnotationStyle Apply(AnnotationStyle style, AnnotationKind kind)
    {
        var filter = Filter is { } effect ? (ObscureFilter)effect : style.Filter;
        var size = Size ?? style.Size;
        if (kind == AnnotationKind.Obscure)
        {
            if (Color is not null || (Filter.HasValue && !Enum.IsDefined(Filter.Value)))
                throw new McpException("Choose a blur or pixelation filter for the obscure region.");
            if (Size.HasValue && (filter == ObscureFilter.Cover || size != ObscureEffects.Strength(size)))
                throw new McpException($"Choose a filter and a whole-pixel strength from 0 to {ObscureEffects.MaxStrength}.");
            if (filter != ObscureFilter.Cover)
                size = ObscureEffects.Strength(size);
        }
        else if (Size.HasValue && !(size is >= 0 and <= AnnotationStyle.MaximumSize))
            throw new McpException($"Style size must be between 0 and {AnnotationStyle.MaximumSize} pixels.");

        var control = style.Control;
        if (Control is { } patch)
        {
            if (control is null || kind != AnnotationKind.Control)
                throw new McpException("Control settings require a Windows control annotation.");
            if (patch.Percent is < 0 or > 100)
                throw new McpException("The control value must be between 0 and 100.");
            control = new ControlStyle(patch.Shape ?? control.Shape, patch.Checked ?? control.Checked, patch.Percent ?? control.Percent);
        }

        return style with
        {
            Argb = Color is null ? style.Argb : ReadColor(Color, style.Argb),
            Size = size,
            Pattern = Pattern ?? style.Pattern,
            Arrowhead = Arrowhead ?? style.Arrowhead,
            Bold = Bold ?? style.Bold,
            Font = Font ?? style.Font,
            Outline = Outline ?? style.Outline,
            Frame = Frame ?? style.Frame,
            Marker = Marker ?? style.Marker,
            Connector = Connector ?? style.Connector,
            Filter = filter,
            Control = control,
            Bubble = Bubble ?? style.Bubble
        };
    }

    private static uint ReadColor(string color, uint previous)
    {
        if (color.Length is not (7 or 9) || color[0] != '#' ||
            !uint.TryParse(color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var argb))
            throw new McpException("Use #RRGGBB or #AARRGGBB for the annotation color.");

        return color.Length == 7 ? (previous & 0xFF000000) | argb : argb;
    }

    internal static object Describe(AnnotationStyle style) => new
    {
        Color = $"#{style.Argb:X8}", style.Size, style.Pattern, style.Arrowhead, style.Bold,
        style.Font, style.Outline, style.Frame, style.Marker, style.Connector, style.Filter, style.Control, style.Bubble, style.ReferenceScale
    };
}

internal sealed record AnnotationPatch(
    [property: Description("Required for add. Keep the existing kind for update.")] AnnotationKind? Kind = null,
    [property: Description("Image pixels before any transform. Use two points for arrows, lines, highlights, frames, filled shapes, controls, and obscure regions, two or more for freehand and eraser, one for text, a marker plus an optional target for numbering, and two body corners plus a tail tip for speech bubbles.")]
    ImagePoint[]? Points = null,
    [property: Description("Preset number from 1 to 12. Defaults to 1 for an added annotation.")] int? Preset = null,
    StylePatch? Style = null,
    [property: Description("Text, speech bubble, or control label. Use separate lines for list items, tab labels, or a dialog title and body.")] string? Text = null,
    [property: Description("Optional positive step number. The next number is automatic on add.")] int? Number = null,
    [property: Description("Optional affine transform. x' = m11*x + m21*y + x offset; y' = m12*x + m22*y + y offset.")]
    AnnotationTransform? Transform = null,
    [property: Description("Wrapping width for text in image pixels. Use zero for unwrapped text.")] double? TextWidth = null,
    [property: Description("Minimum height for boxed text in image pixels. Use zero for automatic height.")] double? TextHeight = null);

internal sealed record ScreenshotEdit(
    EditAction Action,
    [property: Description("Zero-based annotation index for update or remove.")] int? Index = null,
    [property: Description("Annotation fields for add or update.")] AnnotationPatch? Annotation = null,
    [property: Description("Rectangle in current image pixels for crop.")] PixelRect? Region = null);

internal static class ScreenshotEdits
{
    internal static CaptureEdits Apply(CaptureEdits edits, ScreenshotEdit[] operations, BitmapSource original, ToolPresets presets)
    {
        if (operations is not { Length: > 0 })
            throw new McpException("Provide at least one edit.");

        foreach (var operation in operations)
        {
            if (operation is null)
                throw new McpException("Each edit must specify an action.");

            var currentWidth = edits.Crop?.Width ?? original.PixelWidth;
            var currentHeight = edits.Crop?.Height ?? original.PixelHeight;
            switch (operation)
            {
                case { Action: EditAction.Add, Index: null, Annotation: { } patch, Region: null }:
                    var background = patch.Kind == AnnotationKind.Eraser
                        ? Images.DominantBackground(Images.Crop(original, edits.Crop)) : (uint?)null;
                    edits = edits.Add(BuildAnnotation(patch, null, edits.NextNumber, currentWidth, currentHeight, presets, background));
                    break;
                case { Action: EditAction.Update, Index: { } index, Annotation: { } patch, Region: null }:
                    var position = CheckedIndex(index, edits.Annotations.Length);
                    edits = edits.ReplaceAt(position,
                        BuildAnnotation(patch, edits.Annotations[position], edits.NextNumber, currentWidth, currentHeight, presets));
                    break;
                case { Action: EditAction.Remove, Index: { } index, Annotation: null, Region: null }:
                    edits = edits.RemoveAt(CheckedIndex(index, edits.Annotations.Length));
                    break;
                case { Action: EditAction.Crop, Index: null, Annotation: null, Region: { } crop }:
                    if (!crop.FitsWithin(currentWidth, currentHeight))
                        throw new McpException("The crop must be inside the current image.");
                    edits = edits.CropTo(crop);
                    break;
                case { Action: EditAction.Reset, Index: null, Annotation: null, Region: null }:
                    edits = new CaptureEdits([]);
                    break;
                default:
                    throw new McpException("Use annotation for add, index and annotation for update, index for remove, or region for crop.");
            }
        }

        return edits;
    }

    internal static int PresetIndex(int preset)
    {
        if (preset is < 1 or > AnnotationPresetStore.SlotCount)
            throw new McpException($"Preset must be between 1 and {AnnotationPresetStore.SlotCount}.");
        return AnnotationPresetStore.IndexAt(preset - 1);
    }

    private static int CheckedIndex(int index, int count)
    {
        if (index < 0 || index >= count)
            throw new McpException("The annotation index is outside the current list.");
        return index;
    }

    private static Annotation BuildAnnotation(AnnotationPatch patch, Annotation? previous, int nextNumber,
        int width, int height, ToolPresets presets, uint? background = null)
    {
        var kind = patch.Kind ?? previous?.Kind ?? throw new McpException("Choose an annotation kind.");
        if (previous is not null && kind != previous.Kind)
            throw new McpException("To change an annotation kind, remove it and add a new one.");
        if (kind == AnnotationKind.Image && (previous?.Image is null || patch.Preset is not null))
            throw new McpException("Paste images in the editor. Pasted images do not use presets.");
        if ((patch.TextWidth.HasValue || patch.TextHeight.HasValue) && kind != AnnotationKind.Text)
            throw new McpException("Text box dimensions apply to text annotations.");

        if (patch.Points is { } supplied && supplied.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y) ||
            point.X < 0 || point.Y < 0 || point.X > width || point.Y > height))
            throw new McpException("Annotation points must be inside the current image.");

        var points = patch.Points ?? previous?.Points ?? throw new McpException("Provide annotation points.");
        var defaultPreset = AnnotationPresetStore.IndexAt(0);
        var preset = patch.Preset is { } slot ? PresetIndex(slot) : previous is null ? defaultPreset : previous.PresetIndex;
        var style = patch.Preset is null && previous is not null ? previous.Style :
            presets.ForImage(kind, preset ?? defaultPreset, width, height);
        style = patch.Style?.Apply(style, kind) ?? style;
        if (kind == AnnotationKind.Eraser)
            style = style with { Argb = background ?? previous!.Argb, Pattern = StrokePattern.Solid };
        var text = patch.Text ?? previous?.Text ?? (style.Control is { } control ? AnnotationGraphics.ControlDefaults(control.Shape).Text : "");
        var number = kind == AnnotationKind.Number ? patch.Number ?? previous?.Number ?? nextNumber : 0;
        if (kind == AnnotationKind.Text && string.IsNullOrWhiteSpace(text))
            throw new McpException("Provide text for the text annotation.");

        var result = style.CreateAnnotation(kind, points, preset, text, number) with
        {
            Image = previous?.Image,
            Transform = patch.Transform ?? previous?.Transform,
            TextWidth = patch.TextWidth == 0 ? null : patch.TextWidth ?? previous?.TextWidth,
            TextHeight = patch.TextWidth == 0 || patch.TextHeight == 0 ? null : patch.TextHeight ?? previous?.TextHeight
        };
        if (!CaptureStore.IsValidAnnotation(result))
            throw new McpException("Check the annotation points, style, step number, and transform for the chosen kind.");
        return result;
    }
}
