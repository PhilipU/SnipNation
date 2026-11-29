using System.Text.Json;

namespace SnipNation.Core;

public sealed class AnnotationPresetStore(string root)
{
    public const int SlotCount = 12;
    private const int FixedCount = 4;
    private const int EditableCount = SlotCount - FixedCount;

    // Display the fixed presets first while keeping existing stored preset indexes.
    public static int IndexAt(int position) => position < FixedCount ? position + EditableCount : position - FixedCount;

    public static int PositionOf(int index) => index < EditableCount ? index + FixedCount : index - EditableCount;

    public static bool IsEditable(int index) => index is >= 0 and < EditableCount;

    public AnnotationStyle? Load(AnnotationKind kind, int index)
    {
        var path = PathFor(kind, index);
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var style = JsonSerializer.Deserialize<AnnotationStyle>(stream, CaptureStore.JsonOptions);
            if (style is null || !style.IsValidFor(kind))
                throw new InvalidDataException("Invalid annotation preset.");
            return style;
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public void Save(AnnotationKind kind, int index, AnnotationStyle style)
    {
        var path = PathFor(kind, index);
        if (!style.IsValidFor(kind))
            throw new ArgumentException("Invalid annotation style.", nameof(style));
        Directory.CreateDirectory(root);
        CaptureStore.WriteFile(path, stream => JsonSerializer.Serialize(stream, style, CaptureStore.JsonOptions));
    }

    private string PathFor(AnnotationKind kind, int index)
    {
        if (!Enum.IsDefined(kind))
            throw new ArgumentOutOfRangeException(nameof(kind));
        if (!IsEditable(index))
            throw new ArgumentOutOfRangeException(nameof(index), "Choose an editable preset.");
        return Path.Combine(root, FormattableString.Invariant($"{kind}-{index + 1}.json"));
    }
}
