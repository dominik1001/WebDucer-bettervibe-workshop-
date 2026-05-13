using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PaperClaw.Core.Domain;
using PaperClaw.Core.Services;

namespace PaperClaw.Core.Handlers;

public sealed record ClassifyRequest(string RootPath);

public sealed record ClassifyResult(int Processed, int Failed);

public interface IClassifyHandler
{
    Task<ClassifyResult> HandleAsync(ClassifyRequest request, CancellationToken cancellationToken);
}

public sealed class ClassifyHandler(
    IInboxReader inboxReader,
    IPdfTextExtractor textExtractor,
    IDocumentClassifier classifier,
    IDocumentStore documentStore,
    ILogger<ClassifyHandler> logger) : IClassifyHandler
{
    public async Task<ClassifyResult> HandleAsync(ClassifyRequest request, CancellationToken cancellationToken)
    {
        logger.LogInformation("Starting classification run against {RootPath}", request.RootPath);
        var totalStopwatch = Stopwatch.StartNew();

        var processed = 0;
        var failed = 0;
        await foreach (var pdfPath in inboxReader.EnumerateAsync(request.RootPath, cancellationToken))
        {
            using var scope = logger.BeginScope("Document {FileName}", Path.GetFileName(pdfPath));
            try
            {
                logger.LogInformation("Processing {Path}", pdfPath);
                var text = await textExtractor.ExtractAsync(pdfPath, cancellationToken);
                logger.LogDebug("Plain text preview ({Chars} chars):\n{Text}", text.Length, Preview(text));

                var knownCategories = await documentStore.ListCategoriesAsync(request.RootPath, cancellationToken);
                var category = await classifier.ClassifyAsync(text, knownCategories, cancellationToken);

                var document = new Document(pdfPath, DateTimeOffset.UtcNow, category, text);
                await documentStore.FileAsync(request.RootPath, document, cancellationToken);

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
            }
        }

        totalStopwatch.Stop();
        logger.LogInformation(
            "Classification run complete in {Elapsed} ms: {Processed} processed, {Failed} failed",
            totalStopwatch.ElapsedMilliseconds,
            processed,
            failed);

        return new ClassifyResult(processed, failed);
    }

    private static string Preview(string text)
    {
        const int max = 500;
        return text.Length <= max ? text : string.Concat(text.AsSpan(0, max), "... [truncated]");
    }
}
