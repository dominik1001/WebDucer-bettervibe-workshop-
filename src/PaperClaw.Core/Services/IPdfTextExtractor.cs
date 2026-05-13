using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace PaperClaw.Core.Services;

public interface IPdfTextExtractor
{
    Task<string> ExtractAsync(string pdfPath, CancellationToken cancellationToken);
}

public sealed class PdfPigTextExtractor(ILogger<PdfPigTextExtractor> logger) : IPdfTextExtractor
{
    public Task<string> ExtractAsync(string pdfPath, CancellationToken cancellationToken)
        => Task.Run(() => ExtractSync(pdfPath, cancellationToken), cancellationToken);

    private string ExtractSync(string pdfPath, CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(pdfPath);
        logger.LogDebug("Opening PDF {FileName} ({Path})", fileName, pdfPath);

        var stopwatch = Stopwatch.StartNew();
        using var document = PdfDocument.Open(pdfPath);

        var builder = new StringBuilder();
        var pageCount = 0;
        var first = true;
        foreach (var page in document.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!first)
            {
                builder.Append("\n\n");
            }
            builder.Append(ContentOrderTextExtractor.GetText(page));
            pageCount++;
            first = false;
        }

        stopwatch.Stop();
        var text = builder.ToString();
        logger.LogInformation(
            "Extracted {Pages} page(s), {Chars} chars from {FileName} in {Elapsed} ms",
            pageCount,
            text.Length,
            fileName,
            stopwatch.ElapsedMilliseconds);

        return text;
    }
}
