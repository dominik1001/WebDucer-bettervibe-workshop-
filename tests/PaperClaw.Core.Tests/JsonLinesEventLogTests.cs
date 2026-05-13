using System.Text.Json;
using PaperClaw.Core.Services;
using PaperClaw.Core.Tests.Support;

namespace PaperClaw.Core.Tests;

public sealed class JsonLinesEventLogTests
{
    [Fact]
    public async Task AppendAsync_WritesOneJsonLinePerEvent_WithSnakeCaseAndDiscriminator()
    {
        using var temp = new TempDirectory();
        var log = new JsonLinesEventLog();
        var runId = Guid.NewGuid();
        var ts = new DateTimeOffset(2026, 5, 13, 10, 42, 17, TimeSpan.Zero);

        await log.AppendAsync(
            temp.Path,
            new RunStartedEvent { RunId = runId, Timestamp = ts, RootPath = temp.Path },
            TestContext.Current.CancellationToken);
        await log.AppendAsync(
            temp.Path,
            new FileDiscoveredEvent
            {
                RunId = runId,
                Timestamp = ts,
                FileId = "abc123",
                SourcePath = "/inbox/x.pdf",
                SizeBytes = 4096,
            },
            TestContext.Current.CancellationToken);
        await log.AppendAsync(
            temp.Path,
            new RunCompletedEvent
            {
                RunId = runId,
                Timestamp = ts,
                Processed = 1,
                Failed = 0,
                Skipped = 0,
                DurationMs = 123,
            },
            TestContext.Current.CancellationToken);

        var path = Path.Combine(temp.Path, "events.jsonl");
        var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(3, lines.Length);

        using var first = JsonDocument.Parse(lines[0]);
        Assert.Equal("run_started", first.RootElement.GetProperty("event_type").GetString());
        Assert.Equal(1, first.RootElement.GetProperty("schema_version").GetInt32());
        Assert.Equal(runId.ToString(), first.RootElement.GetProperty("run_id").GetString());
        Assert.Equal(temp.Path, first.RootElement.GetProperty("root_path").GetString());

        using var second = JsonDocument.Parse(lines[1]);
        Assert.Equal("file_discovered", second.RootElement.GetProperty("event_type").GetString());
        Assert.Equal("abc123", second.RootElement.GetProperty("file_id").GetString());
        Assert.Equal(4096, second.RootElement.GetProperty("size_bytes").GetInt64());

        using var third = JsonDocument.Parse(lines[2]);
        Assert.Equal("run_completed", third.RootElement.GetProperty("event_type").GetString());
        Assert.Equal(0, third.RootElement.GetProperty("skipped").GetInt32());
        Assert.Equal(123, third.RootElement.GetProperty("duration_ms").GetInt64());
    }

    [Fact]
    public async Task AppendAsync_AppendsToExistingFile()
    {
        using var temp = new TempDirectory();
        var log = new JsonLinesEventLog();
        var runId = Guid.NewGuid();
        var ts = DateTimeOffset.UtcNow;

        await log.AppendAsync(
            temp.Path,
            new RunStartedEvent { RunId = runId, Timestamp = ts, RootPath = temp.Path },
            TestContext.Current.CancellationToken);
        await log.AppendAsync(
            temp.Path,
            new RunStartedEvent { RunId = runId, Timestamp = ts, RootPath = temp.Path },
            TestContext.Current.CancellationToken);

        var path = Path.Combine(temp.Path, "events.jsonl");
        var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public async Task GetFiledFilesAsync_ReturnsEmpty_WhenLogMissing()
    {
        using var temp = new TempDirectory();
        var log = new JsonLinesEventLog();

        var filed = await log.GetFiledFilesAsync(temp.Path, TestContext.Current.CancellationToken);

        Assert.Empty(filed);
    }

    [Fact]
    public async Task GetFiledFilesAsync_CollectsFileIdToTargetPdfFromFiledEvents()
    {
        using var temp = new TempDirectory();
        var log = new JsonLinesEventLog();
        var runId = Guid.NewGuid();
        var ts = DateTimeOffset.UtcNow;

        await log.AppendAsync(
            temp.Path,
            new FileDiscoveredEvent
            {
                RunId = runId,
                Timestamp = ts,
                FileId = "hash-a",
                SourcePath = "/inbox/a.pdf",
                SizeBytes = 10,
            },
            TestContext.Current.CancellationToken);
        await log.AppendAsync(
            temp.Path,
            new FiledEvent
            {
                RunId = runId,
                Timestamp = ts,
                FileId = "hash-a",
                TargetPdf = "/categories/cat/20260101_a.pdf",
                TargetMd = "/categories/cat/20260101_a.md",
            },
            TestContext.Current.CancellationToken);
        await log.AppendAsync(
            temp.Path,
            new FiledEvent
            {
                RunId = runId,
                Timestamp = ts,
                FileId = "hash-b",
                TargetPdf = "/categories/cat/20260102_b.pdf",
                TargetMd = "/categories/cat/20260102_b.md",
            },
            TestContext.Current.CancellationToken);

        var filed = await log.GetFiledFilesAsync(temp.Path, TestContext.Current.CancellationToken);

        Assert.Equal(2, filed.Count);
        Assert.Equal("/categories/cat/20260101_a.pdf", filed["hash-a"]);
        Assert.Equal("/categories/cat/20260102_b.pdf", filed["hash-b"]);
    }

    [Fact]
    public async Task GetFiledFilesAsync_SkipsMalformedLines()
    {
        using var temp = new TempDirectory();
        var log = new JsonLinesEventLog();
        var path = Path.Combine(temp.Path, "events.jsonl");

        await File.WriteAllLinesAsync(
            path,
            [
                "{not valid json",
                """{"event_type":"filed","file_id":"hash-x","target_pdf":"/p.pdf"}""",
                string.Empty,
            ],
            TestContext.Current.CancellationToken);

        var filed = await log.GetFiledFilesAsync(temp.Path, TestContext.Current.CancellationToken);

        Assert.Single(filed);
        Assert.Equal("/p.pdf", filed["hash-x"]);
    }
}
