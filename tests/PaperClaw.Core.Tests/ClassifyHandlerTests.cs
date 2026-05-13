using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PaperClaw.Core.Domain;
using PaperClaw.Core.Handlers;
using PaperClaw.Core.Services;
using PaperClaw.Core.Tests.Support;

namespace PaperClaw.Core.Tests;

public sealed class ClassifyHandlerTests
{
    [Fact]
    public async Task HandleAsync_FilesNewPdfAndEmitsExpectedEventSequence()
    {
        using var temp = new TempDirectory();
        var inbox = Path.Combine(temp.Path, "inbox");
        Directory.CreateDirectory(inbox);
        var pdfPath = Path.Combine(inbox, "doc.pdf");
        await File.WriteAllBytesAsync(pdfPath, [0x25, 0x50, 0x44, 0x46], TestContext.Current.CancellationToken);

        var handler = BuildHandler(
            new FakeInboxReader([pdfPath]),
            new FakeTextExtractor("body text"),
            new FakeClassifier(new Category("Stromrechnung", "stromrechnung")),
            new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance),
            new JsonLinesEventLog());

        var result = await handler.HandleAsync(new ClassifyRequest(temp.Path), TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Processed);
        Assert.Equal(0, result.Failed);
        Assert.Equal(0, result.Skipped);

        var events = await ReadEventTypesAsync(temp.Path);
        Assert.Equal(
            ["run_started", "file_discovered", "text_extracted", "classified", "filed", "run_completed"],
            events);
    }

    [Fact]
    public async Task HandleAsync_SkipsAlreadyFiledPdfAndEmitsFileSkipped()
    {
        using var temp = new TempDirectory();
        var inbox = Path.Combine(temp.Path, "inbox");
        Directory.CreateDirectory(inbox);
        var pdfPath = Path.Combine(inbox, "doc.pdf");
        var pdfBytes = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        await File.WriteAllBytesAsync(pdfPath, pdfBytes, TestContext.Current.CancellationToken);

        // First run: file the PDF.
        var firstHandler = BuildHandler(
            new FakeInboxReader([pdfPath]),
            new FakeTextExtractor("body"),
            new FakeClassifier(new Category("Stromrechnung", "stromrechnung")),
            new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance),
            new JsonLinesEventLog());
        await firstHandler.HandleAsync(new ClassifyRequest(temp.Path), TestContext.Current.CancellationToken);

        // Drop the same bytes into the inbox again under a new name.
        var duplicatePath = Path.Combine(inbox, "doc-copy.pdf");
        await File.WriteAllBytesAsync(duplicatePath, pdfBytes, TestContext.Current.CancellationToken);

        var classifier = new FakeClassifier(new Category("Stromrechnung", "stromrechnung"));
        var extractor = new FakeTextExtractor("body");
        var secondHandler = BuildHandler(
            new FakeInboxReader([duplicatePath]),
            extractor,
            classifier,
            new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance),
            new JsonLinesEventLog());

        var result = await secondHandler.HandleAsync(new ClassifyRequest(temp.Path), TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Processed);
        Assert.Equal(0, result.Failed);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(0, extractor.CallCount);
        Assert.Equal(0, classifier.CallCount);
        Assert.True(File.Exists(duplicatePath), "Duplicate inbox file should not be moved");

        var events = await ReadEventLinesAsync(temp.Path);
        var skipped = events
            .Select(line => JsonDocument.Parse(line))
            .Select(doc => doc.RootElement)
            .Where(el => el.GetProperty("event_type").GetString() == "file_skipped")
            .ToList();
        Assert.Single(skipped);
        Assert.Equal("already_filed", skipped[0].GetProperty("reason").GetString());
        Assert.Equal(duplicatePath, skipped[0].GetProperty("source_path").GetString());
        Assert.False(string.IsNullOrEmpty(skipped[0].GetProperty("existing_target_pdf").GetString()));
    }

    [Fact]
    public async Task HandleAsync_EmitsFileFailedAndRunCompleted_WhenStageThrows()
    {
        using var temp = new TempDirectory();
        var inbox = Path.Combine(temp.Path, "inbox");
        Directory.CreateDirectory(inbox);
        var pdfPath = Path.Combine(inbox, "bad.pdf");
        await File.WriteAllBytesAsync(pdfPath, [0x00], TestContext.Current.CancellationToken);

        var handler = BuildHandler(
            new FakeInboxReader([pdfPath]),
            new ThrowingTextExtractor(new InvalidDataException("not a pdf")),
            new FakeClassifier(new Category("Anything", "anything")),
            new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance),
            new JsonLinesEventLog());

        var result = await handler.HandleAsync(new ClassifyRequest(temp.Path), TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Processed);
        Assert.Equal(1, result.Failed);

        var lines = await ReadEventLinesAsync(temp.Path);
        var failed = lines
            .Select(line => JsonDocument.Parse(line))
            .Select(doc => doc.RootElement)
            .Single(el => el.GetProperty("event_type").GetString() == "file_failed");
        Assert.Equal("extract", failed.GetProperty("stage").GetString());
        Assert.Equal("not a pdf", failed.GetProperty("error_message").GetString());
        Assert.Contains(
            "run_completed",
            lines.Select(l => JsonDocument.Parse(l).RootElement.GetProperty("event_type").GetString()));
    }

    private static ClassifyHandler BuildHandler(
        IInboxReader inboxReader,
        IPdfTextExtractor textExtractor,
        IDocumentClassifier classifier,
        IDocumentStore documentStore,
        IEventLog eventLog) =>
        new(
            inboxReader,
            textExtractor,
            classifier,
            documentStore,
            eventLog,
            NullLogger<ClassifyHandler>.Instance);

    private static async Task<List<string>> ReadEventLinesAsync(string rootPath)
    {
        var path = Path.Combine(rootPath, "events.jsonl");
        return (await File.ReadAllLinesAsync(path)).Where(l => l.Length > 0).ToList();
    }

    private static async Task<List<string?>> ReadEventTypesAsync(string rootPath)
    {
        var lines = await ReadEventLinesAsync(rootPath);
        return lines
            .Select(l => JsonDocument.Parse(l).RootElement.GetProperty("event_type").GetString())
            .ToList();
    }

    private sealed class FakeInboxReader(IEnumerable<string> paths) : IInboxReader
    {
        public async IAsyncEnumerable<string> EnumerateAsync(
            string rootPath,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return path;
            }
            await Task.CompletedTask;
        }
    }

    private sealed class FakeTextExtractor(string text) : IPdfTextExtractor
    {
        public int CallCount { get; private set; }

        public Task<string> ExtractAsync(string pdfPath, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(text);
        }
    }

    private sealed class ThrowingTextExtractor(Exception ex) : IPdfTextExtractor
    {
        public Task<string> ExtractAsync(string pdfPath, CancellationToken cancellationToken) =>
            Task.FromException<string>(ex);
    }

    private sealed class FakeClassifier(Category category) : IDocumentClassifier
    {
        public int CallCount { get; private set; }

        public Task<Category> ClassifyAsync(
            string plainText,
            IReadOnlyList<Category> knownCategories,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(category);
        }
    }
}
