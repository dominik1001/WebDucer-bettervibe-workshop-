using Microsoft.Extensions.Logging.Abstractions;
using PaperClaw.Core.Services;
using PaperClaw.Core.Tests.Support;

namespace PaperClaw.Core.Tests;

public sealed class FileSystemInboxReaderTests
{
    [Fact]
    public async Task EnumerateAsync_ReturnsPdfsRecursively_AndIgnoresNonPdfFiles()
    {
        using var temp = new TempDirectory();
        var inbox = Path.Combine(temp.Path, "inbox");
        var nested = Path.Combine(inbox, "nested");
        Directory.CreateDirectory(nested);

        var topPdf = Path.Combine(inbox, "top.pdf");
        var nestedPdf = Path.Combine(nested, "deep.pdf");
        var textFile = Path.Combine(inbox, "notes.txt");
        await File.WriteAllTextAsync(topPdf, "stub", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(nestedPdf, "stub", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(textFile, "stub", TestContext.Current.CancellationToken);

        var reader = new FileSystemInboxReader(NullLogger<FileSystemInboxReader>.Instance);

        var found = new List<string>();
        await foreach (var path in reader.EnumerateAsync(temp.Path, TestContext.Current.CancellationToken))
        {
            found.Add(path);
        }

        Assert.Equal(2, found.Count);
        Assert.Contains(topPdf, found);
        Assert.Contains(nestedPdf, found);
    }

    [Fact]
    public async Task EnumerateAsync_ReturnsEmpty_WhenInboxMissing()
    {
        using var temp = new TempDirectory();
        var reader = new FileSystemInboxReader(NullLogger<FileSystemInboxReader>.Instance);

        var found = new List<string>();
        await foreach (var path in reader.EnumerateAsync(temp.Path, TestContext.Current.CancellationToken))
        {
            found.Add(path);
        }

        Assert.Empty(found);
    }
}
