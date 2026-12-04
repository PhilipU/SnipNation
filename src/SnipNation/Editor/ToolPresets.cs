using System.Diagnostics;
using System.Windows.Media;
using SnipNation.Branding;
using SnipNation.Core;
using SnipNation.Imaging;

namespace SnipNation.Editor;

internal sealed class ToolPresets(string directory)
{
    private const uint Green = 0xFF278747;
    private const uint Blue = 0xFF2D70E8;
    private const uint Red = 0xFFDE3749;
    private const uint Yellow = 0xFFFFCF22;
    private const uint Orange = 0xFFED8226;
    private const uint Purple = 0xFF9051D1;
    private const uint Cyan = 0xFF00A5C4;
    private const uint Pink = 0xFFDB468E;
    private const uint Gray = 0xFF747A86;
    private const uint Brown = 0xFF925F46;
    private const uint Olive = 0xFF819B1E;
    private const uint Black = 0xFF000000;

    private static readonly uint[] BasicColors = [Red, Green, Yellow, Blue];
    private static readonly AnnotationStyle[] FixedObscureStyles =
    [
        new(Black, 2, Filter: ObscureFilter.GaussianBlur), new(Black, 4, Filter: ObscureFilter.BoxBlur),
        new(Black, 2, Filter: ObscureFilter.Pixelate), new(Black, 3, Filter: ObscureFilter.Pixelate)
    ];
    private static readonly AnnotationStyle[] ControlStyles = Enum.GetValues<ControlShape>()
        .Select(shape => new AnnotationStyle(0xFF242424, 13, Control: new(shape, AnnotationGraphics.ControlHasCheck(shape))))
        .ToArray();

    private static readonly Lazy<StyleColor[]> Colors = new(() =>
    [
        new("Green", Green),
        new("Blue", Blue),
        new("Red", Red),
        new("Yellow", Yellow),
        new("Orange", Orange),
        new("Purple", Purple),
        new("Cyan", Cyan),
        new("Pink", Pink),
        new("Gray", Gray),
        new("Brown", Brown),
        new("Olive", Olive),
        new("Black", Black),
        new("Lime green", Brand.Argb("Accent")),
        new("Dark green", Brand.Argb("LightAccent")),
        new("Charcoal", Brand.Argb("Background")),
        new("White", Brand.Argb("Foreground")),
        new("Light gray", Brand.Argb("Muted")),
        new("Dark gray", Brand.Argb("LightMuted")),
        new("Off-white", Brand.Argb("LightBackground"))
    ]);
    private static readonly Dictionary<AnnotationKind, AnnotationStyle[]> Defaults = new()
    {
        [AnnotationKind.Arrow] =
        [
            new(Green, 7),
            new(Blue, 4, Arrowhead: ArrowheadStyle.Curved),
            new(Red, 5, Arrowhead: ArrowheadStyle.Tapered),
            new(Yellow, 5, Arrowhead: ArrowheadStyle.Block),
            new(Orange, 3, Arrowhead: ArrowheadStyle.Open),
            new(Purple, 3, Arrowhead: ArrowheadStyle.DoubleEnded),
            new(Cyan, 4, StrokePattern.Dashed),
            new(Pink, 5, StrokePattern.Dotted, ArrowheadStyle.Open)
        ],
        [AnnotationKind.Line] =
        [
            new(Green, 2),
            new(Blue, 3, StrokePattern.Dashed),
            new(Red, 5, StrokePattern.Dotted),
            new(Yellow, 8),
            new(Orange, 4, StrokePattern.Dotted),
            new(Purple, 6, StrokePattern.Dashed),
            new(Cyan, 10),
            new(Pink, 3, StrokePattern.Dashed)
        ],
        [AnnotationKind.Freehand] =
        [
            new(Green, 8),
            new(Blue, 2),
            new(Red, 6),
            new(Yellow, 8, StrokePattern.Dashed),
            new(Orange, 3, StrokePattern.Dotted),
            new(Purple, 10),
            new(Cyan, 3, StrokePattern.Dashed),
            new(Pink, 2, StrokePattern.Dotted)
        ],
        [AnnotationKind.Highlight] =
        [
            Highlight(Cyan), Highlight(Pink), Highlight(Gray), Highlight(Brown), Highlight(Orange), Highlight(Purple),
            Highlight(Olive), Highlight(Black)
        ],
        [AnnotationKind.Text] =
        [
            new(Green, 34, Bold: true),
            new(Blue, 28, Font: AnnotationFont.Serif),
            new(Red, 28, Font: AnnotationFont.Monospace),
            new(Yellow, 28, Outline: true),
            new(Orange, 28, Font: AnnotationFont.Serif, Outline: true),
            new(Purple, 28, Font: AnnotationFont.Monospace, Outline: true),
            new(Cyan, 32, Bold: true, Font: AnnotationFont.Serif),
            new(Pink, 32, Bold: true, Font: AnnotationFont.Monospace)
        ],
        [AnnotationKind.SpeechBubble] =
        [
            new(Green, 24, Bold: true, Bubble: SpeechBubbleShape.Oval),
            new(Blue, 20, Font: AnnotationFont.Serif, Bubble: SpeechBubbleShape.Cloud),
            new(Red, 20, Font: AnnotationFont.Monospace, Bubble: SpeechBubbleShape.Burst),
            new(Yellow, 24, Bold: true, Bubble: SpeechBubbleShape.Star),
            new(Orange, 24, Font: AnnotationFont.Serif, Bubble: SpeechBubbleShape.Oval),
            new(Purple, 22, Font: AnnotationFont.Monospace, Bubble: SpeechBubbleShape.Cloud),
            new(Cyan, 26, Bold: true, Bubble: SpeechBubbleShape.Burst),
            new(Pink, 22, Font: AnnotationFont.Serif, Bubble: SpeechBubbleShape.Star)
        ],
        [AnnotationKind.Eraser] =
        [
            new(Black, 4), new(Black, 6), new(Black, 24), new(Black, 32),
            new(Black, 40), new(Black, 48), new(Black, 64), new(Black, 80)
        ],
        [AnnotationKind.Frame] =
        [
            new(Green, 8),
            new(Blue, 4, Frame: FrameShape.RoundedRectangle),
            new(Red, 4, Frame: FrameShape.Circle),
            new(Yellow, 4, Frame: FrameShape.Cloud),
            new(Orange, 4, Frame: FrameShape.Ellipse),
            new(Purple, 3, StrokePattern.Dashed),
            new(Cyan, 3, StrokePattern.Dashed, Frame: FrameShape.RoundedRectangle),
            new(Pink, 6, StrokePattern.Dotted, Frame: FrameShape.Cloud)
        ],
        [AnnotationKind.Shape] =
        [
            new(0x802D70E8, 0),
            new(Blue, 0, Frame: FrameShape.RoundedRectangle),
            new(Red, 0, Frame: FrameShape.Circle),
            new(Orange, 0, Frame: FrameShape.Ellipse),
            new(Green, 0, Frame: FrameShape.Triangle),
            new(Purple, 0, Frame: FrameShape.Diamond),
            new(Cyan, 0, Frame: FrameShape.Hexagon),
            new(Pink, 0, Frame: FrameShape.Cloud)
        ],
        [AnnotationKind.Number] =
        [
            new(Green, 34),
            new(Blue, 28, Marker: NumberShape.RoundedSquare, Connector: ConnectorStyle.Elbow),
            new(Red, 28, Marker: NumberShape.Diamond, Connector: ConnectorStyle.Arrow),
            new(Yellow, 28, Marker: NumberShape.Square, Connector: ConnectorStyle.Dashed),
            new(Orange, 28, Marker: NumberShape.Hexagon, Connector: ConnectorStyle.Curved),
            new(Purple, 26, Marker: NumberShape.Pill, Connector: ConnectorStyle.Dotted),
            new(Cyan, 30, Marker: NumberShape.Pill, Connector: ConnectorStyle.Arrow),
            new(Pink, 28, Connector: ConnectorStyle.Elbow)
        ],
        [AnnotationKind.Control] = ControlStyles[4..],
        [AnnotationKind.Obscure] =
        [
            new(Black, 6, Filter: ObscureFilter.Blur), new(Black, 16, Filter: ObscureFilter.Blur),
            new(Black, 8, Filter: ObscureFilter.GaussianBlur), new(Black, 12, Filter: ObscureFilter.BoxBlur),
            new(Black, 8, Filter: ObscureFilter.Pixelate), new(Black, 16, Filter: ObscureFilter.Pixelate),
            new(Black, 12, Filter: ObscureFilter.HorizontalBlur), new(Black, 12, Filter: ObscureFilter.VerticalBlur)
        ]
    };
    private readonly AnnotationPresetStore _store = new(directory);

    internal static IReadOnlyList<StyleColor> Palette => Colors.Value;
    internal static IEnumerable<AnnotationKind> Kinds => Defaults.Keys;
    internal static IEnumerable<ObscureFilter> FilterChoices => Enum.GetValues<ObscureFilter>()
        .Where(filter => filter != ObscureFilter.Cover);

    internal AnnotationStyle Get(AnnotationKind kind, int index)
    {
        if (!Defaults.TryGetValue(kind, out var defaults))
            throw new ArgumentOutOfRangeException(nameof(kind), "Choose an annotation tool with presets.");
        if (index is < 0 or >= AnnotationPresetStore.SlotCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (!AnnotationPresetStore.IsEditable(index))
        {
            var position = AnnotationPresetStore.PositionOf(index);
            if (kind == AnnotationKind.Obscure)
                return FixedObscureStyles[position];
            if (kind == AnnotationKind.Control)
                return ControlStyles[position];
            var color = BasicColors[position];
            return kind switch
            {
                AnnotationKind.Highlight => Highlight(color),
                AnnotationKind.SpeechBubble => new(color, 20),
                AnnotationKind.Eraser => new(Black, 8 + 4 * position),
                AnnotationKind.Shape => new(color, 0),
                AnnotationKind.Text or AnnotationKind.Number => new(color, 28),
                _ => new(color, 4)
            };
        }

        try
        {
            if (_store.Load(kind, index) is { } saved)
            {
                if (kind == AnnotationKind.Eraser)
                    return saved with { Argb = Black, Pattern = StrokePattern.Solid };
                if (kind != AnnotationKind.Obscure)
                    return saved;
                if (saved.Filter != ObscureFilter.Cover)
                    return saved with { Argb = Black, Size = ObscureEffects.Strength(saved.Size) };
            }
        }
        catch (Exception error) when (Images.IsFileError(error))
        {
            Trace.TraceWarning("Load annotation preset: {0}", error.Message);
        }
        return defaults[index];
    }

    internal void Save(AnnotationKind kind, int index, AnnotationStyle style) => _store.Save(kind, index, style);

    internal static double ImageScale(int width, int height) => Math.Clamp(Math.Max(width, height) / 1920.0, 0.5, 4);

    internal AnnotationStyle ForImage(AnnotationKind kind, int index, int width, int height)
    {
        var style = Get(kind, index);
        var size = Math.Round(style.Size * ImageScale(width, height) / (style.ReferenceScale ?? 1), MidpointRounding.AwayFromZero);
        return style with { Size = Math.Clamp(size, style.Size == 0 ? 0 : 1, AnnotationStyle.MaximumSize) };
    }

    internal static string ArrowShapeLabel(ArrowheadStyle shape) => shape switch
    {
        ArrowheadStyle.Open => "Open",
        ArrowheadStyle.DoubleEnded => "Double-ended",
        ArrowheadStyle.Tapered => "Tapered",
        ArrowheadStyle.Curved => "Curved",
        ArrowheadStyle.Block => "Block",
        _ => "Filled"
    };

    internal static bool UsesStrokePattern(ArrowheadStyle shape) =>
        shape is not (ArrowheadStyle.Tapered or ArrowheadStyle.Block);

    internal static string FontLabel(AnnotationFont font) => font switch
    {
        AnnotationFont.Serif => "Serif",
        AnnotationFont.Monospace => "Monospace",
        _ => "Sans serif"
    };

    internal static string FrameShapeLabel(FrameShape shape) =>
        shape == FrameShape.RoundedRectangle ? "Rounded rectangle" : shape.ToString();

    internal static string BubbleShapeLabel(SpeechBubbleShape shape) =>
        shape == SpeechBubbleShape.RoundedRectangle ? "Rounded rectangle" : shape.ToString();

    internal static string NumberShapeLabel(NumberShape shape) =>
        shape == NumberShape.RoundedSquare ? "Rounded square" : shape.ToString();

    internal static string ConnectorLabel(ConnectorStyle style) => style switch
    {
        ConnectorStyle.Elbow => "Elbow and dot",
        ConnectorStyle.Arrow => "Arrow",
        ConnectorStyle.Dashed => "Dashed line and dot",
        ConnectorStyle.Curved => "Curve and ring",
        ConnectorStyle.Dotted => "Dotted line and ring",
        _ => "Line and dot"
    };

    internal static string OpacityLabel(byte alpha) => FormattableString.Invariant($"{Math.Round(alpha * 100.0 / 255)}%");

    internal static string FilterLabel(ObscureFilter filter) => filter switch
    {
        ObscureFilter.Blur => "Soft blur",
        ObscureFilter.Pixelate => "Pixelate",
        ObscureFilter.GaussianBlur => "Gaussian blur",
        ObscureFilter.BoxBlur => "Box blur",
        ObscureFilter.HorizontalBlur => "Horizontal blur",
        ObscureFilter.VerticalBlur => "Vertical blur",
        _ => "Solid cover"
    };

    internal static string Describe(AnnotationKind kind, int index, AnnotationStyle style)
    {
        if (style.Control is { } control)
            return $"Preset {AnnotationPresetStore.PositionOf(index) + 1}, {AnnotationGraphics.ControlDefaults(control.Shape).Name}";

        var color = Palette.FirstOrDefault(option => option.Argb == (style.Argb | 0xFF000000))?.Name ?? "Custom color";
        var size = FormattableString.Invariant($"{style.Size} px");
        var details = kind switch
        {
            AnnotationKind.Arrow when UsesStrokePattern(style.Arrowhead) =>
                $"{ArrowShapeLabel(style.Arrowhead)}, {size}, {style.Pattern}",
            AnnotationKind.Arrow => $"{ArrowShapeLabel(style.Arrowhead)}, {size}",
            AnnotationKind.Highlight => OpacityLabel((byte)(style.Argb >> 24)),
            AnnotationKind.Text or AnnotationKind.SpeechBubble => $"{FontLabel(style.Font)}, {size}, {(style.Bold ? "Bold" : "Regular")}" +
                (style.Outline ? ", Outlined" : ""),
            AnnotationKind.Frame => $"{FrameShapeLabel(style.Frame)}, {size}, {style.Pattern}",
            AnnotationKind.Shape => $"{FrameShapeLabel(style.Frame)}, {OpacityLabel((byte)(style.Argb >> 24))}",
            AnnotationKind.Number => $"{NumberShapeLabel(style.Marker)}, {size}, {ConnectorLabel(style.Connector)}",
            AnnotationKind.Obscure => FilterLabel(style.Filter),
            _ => $"{size}, {style.Pattern}"
        };
        var description = kind switch
        {
            AnnotationKind.SpeechBubble => $"{color}, {BubbleShapeLabel(style.Bubble)}, {details}",
            AnnotationKind.Obscure => $"{details}, {size}",
            AnnotationKind.Eraser => $"Background color, {size}",
            _ => $"{color}, {details}"
        };
        return $"Preset {AnnotationPresetStore.PositionOf(index) + 1}, {description}";
    }

    private static AnnotationStyle Highlight(uint color) => new((color & 0x00FFFFFF) | 0x73000000, 4);

    internal sealed record StyleColor(string Name, uint Argb)
    {
        public Brush Swatch { get; } = new SolidColorBrush(AnnotationGraphics.ToColor(Argb));
    }
}
