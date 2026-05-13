namespace PaperClaw.Core.Services;

public interface IPdfTextExtractor
{
    Task<string> ExtractAsync(string pdfPath, CancellationToken cancellationToken);
}

public sealed class PdfPigTextExtractor : IPdfTextExtractor
{
    public Task<string> ExtractAsync(string pdfPath, CancellationToken cancellationToken)
        => throw new NotImplementedException("PDF extraction not implemented yet.");
}
