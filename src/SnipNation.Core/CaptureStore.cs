using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnipNation.Core;

public sealed record CaptureFile(string DirectoryPath)
{
    public string Id => Path.GetFileName(DirectoryPath);
    public string OriginalPath => Path.Combine(DirectoryPath, "original.png");
    public string AnnotationPath => Path.Combine(DirectoryPath, "annotations.json");
}

public sealed record SavedCaptureEdits(CaptureEdits Edits, string Revision)
{
    public CaptureEdits[] Undo { get; init; } = [];
    public CaptureEdits[] Redo { get; init; } = [];
}

public sealed class CaptureEditConflictException() : IOException("Screenshot edits changed. Read the current revision and try again.");

public sealed class CaptureStore(string root)
{
    private const string TimestampFormat = "yyyyMMdd'T'HHmmssfff'Z'";
    private sealed record EditDocument(Annotation[] Annotations, PixelRect? Crop, CaptureEdits[] Undo, CaptureEdits[] Redo);

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IgnoreReadOnlyProperties = true,
        Converters =
        {
            new JsonStringEnumConverter<AnnotationKind>(),
            new JsonStringEnumConverter<StrokePattern>(),
            new JsonStringEnumConverter<ArrowheadStyle>(),
            new JsonStringEnumConverter<AnnotationFont>(),
            new JsonStringEnumConverter<FrameShape>(),
            new JsonStringEnumConverter<SpeechBubbleShape>(),
            new JsonStringEnumConverter<NumberShape>(),
            new JsonStringEnumConverter<ConnectorStyle>(),
            new JsonStringEnumConverter<ObscureFilter>(),
            new JsonStringEnumConverter<ControlShape>()
        }
    };

    public string DirectoryPath { get; } = root;

    public CaptureFile SaveCapture(Action<Stream> writePng)
    {
        var timestamp = DateTimeOffset.UtcNow.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        var directory = Directory.CreateDirectory(Path.Combine(DirectoryPath, $"{timestamp}_{Guid.NewGuid():N}"));
        var capture = new CaptureFile(directory.FullName);
        WriteFile(capture.OriginalPath, writePng);
        return capture;
    }

    public CaptureFile? Find(string id)
    {
        if (!IsCaptureId(id))
            return null;

        var capture = new CaptureFile(Path.Combine(DirectoryPath, id));
        return File.Exists(capture.OriginalPath) ? capture : null;
    }

    public CaptureFile? FindByOriginalPath(string path)
    {
        var id = Path.GetFileName(Path.GetDirectoryName(path));
        return id is not null && Find(id) is { } capture &&
            string.Equals(path, capture.OriginalPath, StringComparison.OrdinalIgnoreCase) ? capture : null;
    }

    public IReadOnlyList<CaptureFile> Recent(int limit, string? before = null) => Recent(ExistingCaptures(), limit, before);

    public (int Total, IReadOnlyList<CaptureFile> Recent) ReadHistory(int limit)
    {
        var captures = ExistingCaptures().ToArray();
        return (captures.Length, Recent(captures, limit));
    }

    private IEnumerable<CaptureFile> ExistingCaptures() => Directory.Exists(DirectoryPath)
        ? Directory.EnumerateDirectories(DirectoryPath)
            .Select(path => new CaptureFile(path))
            .Where(capture => IsCaptureId(capture.Id) && File.Exists(capture.OriginalPath))
        : [];

    private static CaptureFile[] Recent(IEnumerable<CaptureFile> captures, int limit, string? before = null) =>
        captures.Where(capture => before is null || string.CompareOrdinal(capture.Id, before) < 0)
            .OrderByDescending(capture => capture.Id, StringComparer.Ordinal)
            .Take(limit)
            .ToArray();

    public static bool IsCaptureId(string id)
    {
        var span = id.AsSpan();
        var separator = span.IndexOf('_');
        return separator > 0 && span.Length == separator + 33 &&
            Guid.TryParseExact(span[(separator + 1)..], "N", out _) &&
            DateTimeOffset.TryParseExact(span[..separator], TimestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out _);
    }

    public static CaptureEdits LoadEdits(CaptureFile capture) => ReadEdits(capture, includeHistory: false).Edits;

    public static SavedCaptureEdits ReadEdits(CaptureFile capture, bool includeHistory = true)
    {
        using var stream = OpenEdits(capture);
        if (stream is null)
            return new SavedCaptureEdits(new CaptureEdits([]), "0");

        var revision = Convert.ToHexString(SHA256.HashData(stream));
        stream.Position = 0;
        using var document = JsonDocument.Parse(stream);
        var content = document.RootElement;
        var edits = content.ValueKind == JsonValueKind.Array
            ? new CaptureEdits(content.Deserialize<Annotation[]>(JsonOptions)!)
            : content.Deserialize<CaptureEdits>(JsonOptions);
        if (edits is null || !IsValidEdits(edits))
            throw new InvalidDataException("Invalid screenshot edits.");

        return new SavedCaptureEdits(edits, revision)
        {
            Undo = includeHistory ? ReadEditStack(content, "undo") : [],
            Redo = includeHistory ? ReadEditStack(content, "redo") : []
        };
    }

    private static CaptureEdits[] ReadEditStack(JsonElement content, string property)
    {
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(property, out var history))
            return [];

        var frames = history.Deserialize<CaptureEdits[]>(JsonOptions);
        if (frames is null || frames.Any(frame => !IsValidEdits(frame)))
            throw new InvalidDataException("Invalid screenshot edit history.");
        return frames;
    }

    private static bool IsValidEdits(CaptureEdits? edits) => edits?.Annotations is { } annotations &&
        annotations.All(IsValidAnnotation) && (edits.Crop is not { } crop || crop.FitsWithin(int.MaxValue, int.MaxValue));

    private static FileStream? OpenEdits(CaptureFile capture)
    {
        try
        {
            return File.Open(capture.AnnotationPath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static string ReadRevision(CaptureFile capture)
    {
        using var stream = OpenEdits(capture);
        return stream is null ? "0" : Convert.ToHexString(SHA256.HashData(stream));
    }

    public static string SaveEdits(CaptureFile capture, CaptureEdits edits, string? expectedRevision = null,
        CaptureEdits[]? undo = null, CaptureEdits[]? redo = null)
    {
        using var mutex = new Mutex(false, $"SnipNation.Capture.{capture.Id.ToUpperInvariant()}");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5)))
                throw new IOException("Another process is saving this screenshot.");
        }
        catch (AbandonedMutexException)
        {
            // This process owns the mutex after an interrupted writer.
        }

        try
        {
            if (expectedRevision is not null && ReadRevision(capture) != expectedRevision)
                throw new CaptureEditConflictException();

            using var hash = SHA256.Create();
            WriteFile(capture.AnnotationPath, stream =>
            {
                using var output = new CryptoStream(stream, hash, CryptoStreamMode.Write, leaveOpen: true);
                if (undo is { Length: > 0 } || redo is { Length: > 0 })
                    JsonSerializer.Serialize(output, new EditDocument(edits.Annotations, edits.Crop, undo ?? [], redo ?? []), JsonOptions);
                else if (edits.Crop is null)
                    JsonSerializer.Serialize(output, edits.Annotations, JsonOptions);
                else
                    JsonSerializer.Serialize(output, edits, JsonOptions);
            });
            return Convert.ToHexString(hash.Hash!);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public static void WriteFile(string path, Action<Stream> write, bool overwrite = true)
    {
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(stream);
            File.Move(tempPath, path, overwrite);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    public static bool IsValidAnnotation(Annotation? annotation)
    {
        if (annotation is null || annotation.Points is null || annotation.Text is null ||
            !annotation.Style.IsValidFor(annotation.Kind) || annotation.PresetIndex is < 0 or >= AnnotationPresetStore.SlotCount ||
            (annotation.Image is not null && annotation.Kind != AnnotationKind.Image) ||
            (annotation.TextWidth is { } width && (annotation.Kind != AnnotationKind.Text || !(width is >= 1 and <= int.MaxValue))) ||
            (annotation.TextHeight is { } height && (annotation.TextWidth is null || !(height is >= 1 and <= int.MaxValue))) ||
            annotation.Transform is { IsValid: false } ||
            annotation.Points.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y)))
            return false;

        return annotation.Kind switch
        {
            AnnotationKind.Arrow or AnnotationKind.Line or AnnotationKind.Highlight or AnnotationKind.Frame or AnnotationKind.Obscure =>
                annotation.Points.Length == 2,
            AnnotationKind.Freehand or AnnotationKind.Eraser => annotation.Points.Length >= 2,
            AnnotationKind.Text => annotation.Points.Length == 1,
            AnnotationKind.Control or AnnotationKind.Shape => annotation.Points is [var a, var b] &&
                Math.Abs(b.X - a.X) is >= 1 and <= int.MaxValue && Math.Abs(b.Y - a.Y) is >= 1 and <= int.MaxValue,
            AnnotationKind.SpeechBubble => annotation.Points is [var a, var b, _] &&
                Math.Abs(b.X - a.X) is >= 1 and <= int.MaxValue && Math.Abs(b.Y - a.Y) is >= 1 and <= int.MaxValue,
            AnnotationKind.Number => (annotation.Points.Length is 1 or 2) && annotation.Number > 0,
            AnnotationKind.Image => annotation.Points is [var center] && annotation.PresetIndex is null &&
                center.X is >= int.MinValue and <= int.MaxValue && center.Y is >= int.MinValue and <= int.MaxValue &&
                annotation.Image is { IsValid: true },
            _ => false
        };
    }
}
