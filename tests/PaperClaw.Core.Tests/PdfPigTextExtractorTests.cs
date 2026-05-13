using Microsoft.Extensions.Logging.Abstractions;
using PaperClaw.Core.Services;

namespace PaperClaw.Core.Tests;

public sealed class PdfPigTextExtractorTests
{
    private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "test-files");

    [Theory]
    [InlineData("finanzamt-bescheid.pdf", "Finanzamt")]
    [InlineData("stadtwerke-stromrechnung.pdf", "Stadtwerke")]
    public async Task ExtractAsync_ReturnsRecognizableTextFromSample(string fileName, string expectedSubstring)
    {
        var extractor = new PdfPigTextExtractor(NullLogger<PdfPigTextExtractor>.Instance);
        var path = Path.Combine(SampleDir, fileName);

        var text = await extractor.ExtractAsync(path, TestContext.Current.CancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains(expectedSubstring, text, StringComparison.OrdinalIgnoreCase);
    }
}
