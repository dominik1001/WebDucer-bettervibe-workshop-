using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PaperClaw.Core.Services;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "event_type")]
[JsonDerivedType(typeof(RunStartedEvent), "run_started")]
[JsonDerivedType(typeof(FileDiscoveredEvent), "file_discovered")]
[JsonDerivedType(typeof(TextExtractedEvent), "text_extracted")]
[JsonDerivedType(typeof(ClassifiedEvent), "classified")]
[JsonDerivedType(typeof(FiledEvent), "filed")]
[JsonDerivedType(typeof(FileSkippedEvent), "file_skipped")]
[JsonDerivedType(typeof(FileFailedEvent), "file_failed")]
[JsonDerivedType(typeof(RunCompletedEvent), "run_completed")]
[JsonDerivedType(typeof(SearchStartedEvent), "search_started")]
[JsonDerivedType(typeof(SearchCompletedEvent), "search_completed")]
public abstract record EventRecord
{
    public int SchemaVersion { get; init; } = 1;

    public required Guid RunId { get; init; }

    public required DateTimeOffset Timestamp { get; init; }
}

public sealed record RunStartedEvent : EventRecord
{
    public required string RootPath { get; init; }
}

public sealed record FileDiscoveredEvent : EventRecord
{
    public required string FileId { get; init; }

    public required string SourcePath { get; init; }

    public required long SizeBytes { get; init; }
}

public sealed record TextExtractedEvent : EventRecord
{
    public required string FileId { get; init; }

    public required int CharCount { get; init; }

    public required long DurationMs { get; init; }
}

public sealed record ClassifiedEvent : EventRecord
{
    public required string FileId { get; init; }

    public required string Category { get; init; }

    public required string CategoryFolder { get; init; }

    public required bool IsNewCategory { get; init; }

    public required long DurationMs { get; init; }
}

public sealed record FiledEvent : EventRecord
{
    public required string FileId { get; init; }

    public required string TargetPdf { get; init; }

    public required string TargetMd { get; init; }
}

public sealed record FileSkippedEvent : EventRecord
{
    public required string FileId { get; init; }

    public required string SourcePath { get; init; }

    public required string Reason { get; init; }

    public string? ExistingTargetPdf { get; init; }
}

public sealed record FileFailedEvent : EventRecord
{
    public required string? FileId { get; init; }

    public required string SourcePath { get; init; }

    public required string Stage { get; init; }

    public required string ErrorType { get; init; }

    public required string ErrorMessage { get; init; }
}

public sealed record RunCompletedEvent : EventRecord
{
    public required int Processed { get; init; }

    public required int Failed { get; init; }

    public required int Skipped { get; init; }

    public required long DurationMs { get; init; }
}

public sealed record SearchStartedEvent : EventRecord
{
    public required string RootPath { get; init; }

    public required string Query { get; init; }

    public required int Limit { get; init; }

    public string? CategoryFolder { get; init; }
}

public sealed record SearchCompletedEvent : EventRecord
{
    public required int CorpusSize { get; init; }

    public required int HitCount { get; init; }

    public required bool WasTruncated { get; init; }

    public required long DurationMs { get; init; }
}

public interface IEventLog
{
    Task AppendAsync(string rootPath, EventRecord record, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, string>> GetFiledFilesAsync(string rootPath, CancellationToken cancellationToken);
}

public sealed class JsonLinesEventLog : IEventLog, IDisposable
{
    public const string EventLogFileName = "events.jsonl";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false,
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task AppendAsync(string rootPath, EventRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrEmpty(rootPath);

        Directory.CreateDirectory(rootPath);
        var path = Path.Combine(rootPath, EventLogFileName);
        var json = JsonSerializer.Serialize<EventRecord>(record, SerializerOptions);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read);
            await using var writer = new StreamWriter(stream, Utf8NoBom) { NewLine = "\n" };
            await writer.WriteLineAsync(json.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> GetFiledFilesAsync(string rootPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);

        var path = Path.Combine(rootPath, EventLogFileName);
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var filed = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StreamReader(path, Utf8NoBom);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
                if (!root.TryGetProperty("event_type", out var eventType) ||
                    eventType.ValueKind != JsonValueKind.String ||
                    eventType.GetString() != "filed")
                {
                    continue;
                }
                if (root.TryGetProperty("file_id", out var fileIdElement) &&
                    fileIdElement.ValueKind == JsonValueKind.String &&
                    fileIdElement.GetString() is { Length: > 0 } fileId)
                {
                    var targetPdf = root.TryGetProperty("target_pdf", out var targetElement) &&
                        targetElement.ValueKind == JsonValueKind.String
                        ? targetElement.GetString() ?? string.Empty
                        : string.Empty;
                    filed[fileId] = targetPdf;
                }
            }
            catch (JsonException)
            {
                // Skip malformed lines; the log is append-only and a partial last line is possible.
            }
        }
        return filed;
    }

    public void Dispose() => _gate.Dispose();
}
