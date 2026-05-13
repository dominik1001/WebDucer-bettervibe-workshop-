using Microsoft.Extensions.Logging.Abstractions;
using PaperClaw.Core.Domain;
using PaperClaw.Core.Services;
using PaperClaw.Core.Tests.Support;

namespace PaperClaw.Core.Tests;

public sealed class FileSystemDocumentStoreTests
{
    [Fact]
    public async Task ListCategoriesAsync_ReturnsEmpty_WhenCategoriesFolderMissing()
    {
        using var temp = new TempDirectory();
        var store = new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance);

        var categories = await store.ListCategoriesAsync(temp.Path, TestContext.Current.CancellationToken);

        Assert.Empty(categories);
    }

    [Fact]
    public async Task ListCategoriesAsync_ReturnsExistingFolderNames()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, "categories", "stromrechnung"));
        Directory.CreateDirectory(Path.Combine(temp.Path, "categories", "steuerbescheid"));

        var store = new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance);
        var categories = await store.ListCategoriesAsync(temp.Path, TestContext.Current.CancellationToken);

        Assert.Equal(2, categories.Count);
        Assert.Contains(categories, c => c.Name == "stromrechnung" && c.FolderPath == "stromrechnung");
        Assert.Contains(categories, c => c.Name == "steuerbescheid" && c.FolderPath == "steuerbescheid");
    }

    [Fact]
    public async Task FileAsync_MovesPdfAndWritesMarkdownWithFrontmatter()
    {
        using var temp = new TempDirectory();
        var inbox = Path.Combine(temp.Path, "inbox");
        Directory.CreateDirectory(inbox);

        var pdfPath = Path.Combine(inbox, "stadtwerke-stromrechnung.pdf");
        await File.WriteAllBytesAsync(pdfPath, [0x25, 0x50, 0x44, 0x46], TestContext.Current.CancellationToken);

        var timestamp = new DateTimeOffset(2026, 5, 13, 10, 42, 17, TimeSpan.Zero);
        var category = new Category("Stromrechnung", "stromrechnung");
        var document = new Document(pdfPath, timestamp, category, "Rechnungsbetrag: 123,45 EUR");

        var store = new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance);
        var result = await store.FileAsync(temp.Path, document, TestContext.Current.CancellationToken);

        var targetFolder = Path.Combine(temp.Path, "categories", "stromrechnung");
        var expectedPdf = Path.Combine(targetFolder, "20260513104217_stadtwerke-stromrechnung.pdf");
        var expectedMd = Path.Combine(targetFolder, "20260513104217_stadtwerke-stromrechnung.md");

        Assert.Equal(expectedPdf, result.TargetPdfPath);
        Assert.Equal(expectedMd, result.TargetMarkdownPath);
        Assert.True(File.Exists(expectedPdf), "PDF should be moved into the category folder");
        Assert.False(File.Exists(pdfPath), "Original PDF should no longer exist in the inbox");
        Assert.True(File.Exists(expectedMd), "Markdown file should be written next to the PDF");

        var markdown = await File.ReadAllTextAsync(expectedMd, TestContext.Current.CancellationToken);
        Assert.StartsWith("---", markdown);
        Assert.Contains("category: Stromrechnung", markdown);
        Assert.Contains("category_folder: stromrechnung", markdown);
        Assert.Contains("source_file: stadtwerke-stromrechnung.pdf", markdown);
        Assert.Contains("classified_at: 2026-05-13T10:42:17", markdown);
        Assert.Contains("Rechnungsbetrag: 123,45 EUR", markdown);
    }

    [Fact]
    public async Task FileAsync_CreatesCategoryFolder_WhenItDoesNotExist()
    {
        using var temp = new TempDirectory();
        var inbox = Path.Combine(temp.Path, "inbox");
        Directory.CreateDirectory(inbox);

        var pdfPath = Path.Combine(inbox, "anything.pdf");
        await File.WriteAllTextAsync(pdfPath, "stub", TestContext.Current.CancellationToken);

        var document = new Document(
            pdfPath,
            DateTimeOffset.UtcNow,
            new Category("Neue Kategorie", "neue-kategorie"),
            "body");

        var store = new FileSystemDocumentStore(NullLogger<FileSystemDocumentStore>.Instance);
        await store.FileAsync(temp.Path, document, TestContext.Current.CancellationToken);

        Assert.True(Directory.Exists(Path.Combine(temp.Path, "categories", "neue-kategorie")));
    }
}
