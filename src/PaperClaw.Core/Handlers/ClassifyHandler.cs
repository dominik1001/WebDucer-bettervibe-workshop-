using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using PaperClaw.Core.Domain;
using PaperClaw.Core.Services;

namespace PaperClaw.Core.Handlers;

public sealed record ClassifyRequest(string RootPath);

public sealed record ClassifyResult(int Processed, int Failed, int Skipped);

public interface IClassifyHandler
{
    Task<ClassifyResult> HandleAsync(ClassifyRequest request, CancellationToken cancellationToken);
}

public sealed class ClassifyHandler(
    IInboxReader inboxReader,
    IPdfTextExtractor textExtractor,
    IDocumentClassifier classifier,
    IDocumentStore documentStore,
    IEventLog eventLog,
    ILogger<ClassifyHandler> logger) : IClassifyHandler
{
    public async Task<ClassifyResult> HandleAsync(ClassifyRequest request, CancellationToken cancellationToken)
    {
        var runId = Guid.NewGuid();
        logger.LogInformation("Starting classification run {RunId} against {RootPath}", runId, request.RootPath);
        var totalStopwatch = Stopwatch.StartNew();

        var processed = 0;
        var failed = 0;
        var skipped = 0;

        await eventLog.AppendAsync(
            request.RootPath,
            new RunStartedEvent
            {
                RunId = runId,
                Timestamp = DateTimeOffset.UtcNow,
                RootPath = request.RootPath,
            },
            cancellationToken);

        var alreadyFiled = await eventLog.GetFiledFilesAsync(request.RootPath, cancellationToken);

        try
        {
            await foreach (var pdfPath in inboxReader.EnumerateAsync(request.RootPath, cancellationToken))
            {
                using var scope = logger.BeginScope("Document {FileName}", Path.GetFileName(pdfPath));
                string? fileId = null;
                var stage = "discover";
                try
                {
                    long sizeBytes;
                    await using (var hashStream = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        sizeBytes = hashStream.Length;
                        var hashBytes = await SHA256.HashDataAsync(hashStream, cancellationToken);
                        fileId = Convert.ToHexString(hashBytes).ToLowerInvariant();
                    }

                    await eventLog.AppendAsync(
                        request.RootPath,
                        new FileDiscoveredEvent
                        {
                            RunId = runId,
                            Timestamp = DateTimeOffset.UtcNow,
                            FileId = fileId,
                            SourcePath = pdfPath,
                            SizeBytes = sizeBytes,
                        },
                        cancellationToken);

                    if (alreadyFiled.TryGetValue(fileId, out var existingTarget))
                    {
                        logger.LogWarning(
                            "Skipping duplicate {Path} (file_id {FileId}); previously filed at {ExistingTarget}",
                            pdfPath,
                            fileId,
                            existingTarget);

                        await eventLog.AppendAsync(
                            request.RootPath,
                            new FileSkippedEvent
                            {
                                RunId = runId,
                                Timestamp = DateTimeOffset.UtcNow,
                                FileId = fileId,
                                SourcePath = pdfPath,
                                Reason = "already_filed",
                                ExistingTargetPdf = string.IsNullOrEmpty(existingTarget) ? null : existingTarget,
                            },
                            cancellationToken);

                        skipped++;
                        continue;
                    }

                    logger.LogInformation("Processing {Path}", pdfPath);

                    stage = "extract";
                    var extractStopwatch = Stopwatch.StartNew();
                    var text = await textExtractor.ExtractAsync(pdfPath, cancellationToken);
                    extractStopwatch.Stop();
                    logger.LogDebug("Plain text preview ({Chars} chars):\n{Text}", text.Length, Preview(text));

                    await eventLog.AppendAsync(
                        request.RootPath,
                        new TextExtractedEvent
                        {
                            RunId = runId,
                            Timestamp = DateTimeOffset.UtcNow,
                            FileId = fileId,
                            CharCount = text.Length,
                            DurationMs = extractStopwatch.ElapsedMilliseconds,
                        },
                        cancellationToken);

                    var knownCategories = await documentStore.ListCategoriesAsync(request.RootPath, cancellationToken);

                    stage = "classify";
                    var classifyStopwatch = Stopwatch.StartNew();
                    var category = await classifier.ClassifyAsync(text, knownCategories, cancellationToken);
                    classifyStopwatch.Stop();

                    var isNewCategory = !knownCategories.Any(c =>
                        string.Equals(c.FolderPath, category.FolderPath, StringComparison.Ordinal));

                    await eventLog.AppendAsync(
                        request.RootPath,
                        new ClassifiedEvent
                        {
                            RunId = runId,
                            Timestamp = DateTimeOffset.UtcNow,
                            FileId = fileId,
                            Category = category.Name,
                            CategoryFolder = category.FolderPath,
                            IsNewCategory = isNewCategory,
                            DurationMs = classifyStopwatch.ElapsedMilliseconds,
                        },
                        cancellationToken);

                    stage = "file";
                    var document = new Document(pdfPath, DateTimeOffset.UtcNow, category, text);
                    var filing = await documentStore.FileAsync(request.RootPath, document, cancellationToken);

                    await eventLog.AppendAsync(
                        request.RootPath,
                        new FiledEvent
                        {
                            RunId = runId,
                            Timestamp = DateTimeOffset.UtcNow,
                            FileId = fileId,
                            TargetPdf = filing.TargetPdfPath,
                            TargetMd = filing.TargetMarkdownPath,
                        },
                        cancellationToken);

                    logger.LogInformation("Filed under category {Category}", category.Name);
                    processed++;
                }
                catch (OperationCanceledException)
                {
                    logger.LogWarning("Processing canceled for {Path}", pdfPath);
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;
                    logger.LogError(ex, "Failed to process {Path}", pdfPath);
                    await eventLog.AppendAsync(
                        request.RootPath,
                        new FileFailedEvent
                        {
                            RunId = runId,
                            Timestamp = DateTimeOffset.UtcNow,
                            FileId = fileId,
                            SourcePath = pdfPath,
                            Stage = stage,
                            ErrorType = ex.GetType().FullName ?? ex.GetType().Name,
                            ErrorMessage = ex.Message,
                        },
                        CancellationToken.None);
                }
            }
        }
        finally
        {
            totalStopwatch.Stop();
            logger.LogInformation(
                "Classification run complete in {Elapsed} ms: {Processed} processed, {Failed} failed, {Skipped} skipped",
                totalStopwatch.ElapsedMilliseconds,
                processed,
                failed,
                skipped);

            await eventLog.AppendAsync(
                request.RootPath,
                new RunCompletedEvent
                {
                    RunId = runId,
                    Timestamp = DateTimeOffset.UtcNow,
                    Processed = processed,
                    Failed = failed,
                    Skipped = skipped,
                    DurationMs = totalStopwatch.ElapsedMilliseconds,
                },
                CancellationToken.None);
        }

        return new ClassifyResult(processed, failed, skipped);
    }

    private static string Preview(string text)
    {
        const int max = 500;
        return text.Length <= max ? text : string.Concat(text.AsSpan(0, max), "... [truncated]");
    }
}
