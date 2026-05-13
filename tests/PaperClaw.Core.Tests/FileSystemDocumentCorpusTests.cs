using Microsoft.Extensions.Logging.Abstractions;
using PaperClaw.Core.Services;
using PaperClaw.Core.Tests.Support;

namespace PaperClaw.Core.Tests;

public sealed class FileSystemDocumentCorpusTests
{
    [Fact]
    public async Task LoadAsync_ReturnsEmpty_WhenCategoriesFolderMissing()
    {
        using var temp = new TempDirectory();
        var corpus = NewCorpus();

        var docs = await corpus.LoadAsync(temp.Path, categoryFolder: null, TestContext.Current.CancellationToken);

        Assert.Empty(docs);
    }

    [Fact]
    public async Task LoadAsync_ParsesFrontmatterAndBody()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "categories", "stromrechnung");
        Directory.CreateDirectory(folder);
        var md = Path.Combine(folder, "20260513104217_stadtwerke.md");
        await File.WriteAllTextAsync(
            md,
            """
            ---
            category: Stromrechnung
            category_folder: stromrechnung
            source_file: stadtwerke.pdf
            classified_at: 2026-05-13T10:42:17.0000000+00:00
            ---

            Rechnungsbetrag 123,45 EUR.
            """,
            TestContext.Current.CancellationToken);

        var corpus = NewCorpus();
        var docs = await corpus.LoadAsync(temp.Path, categoryFolder: null, TestContext.Current.CancellationToken);

        var doc = Assert.Single(docs);
        Assert.Equal(md, doc.MarkdownPath);
        Assert.Equal(Path.ChangeExtension(md, ".pdf"), doc.PdfPath);
        Assert.Equal("Stromrechnung", doc.Category);
        Assert.Equal("stromrechnung", doc.CategoryFolder);
        Assert.Equal("stadtwerke.pdf", doc.SourceFile);
        Assert.Contains("Rechnungsbetrag", doc.Body);
    }

    [Fact]
    public async Task LoadAsync_FiltersByCategoryFolder()
    {
        using var temp = new TempDirectory();
        await WriteDocAsync(temp.Path, "stromrechnung", "a.md", "body a", TestContext.Current.CancellationToken);
        await WriteDocAsync(temp.Path, "kontoauszug", "b.md", "body b", TestContext.Current.CancellationToken);

        var corpus = NewCorpus();
        var filtered = await corpus.LoadAsync(temp.Path, "stromrechnung", TestContext.Current.CancellationToken);

        var doc = Assert.Single(filtered);
        Assert.Equal("stromrechnung", doc.CategoryFolder);
    }

    [Fact]
    public async Task LoadAsync_SkipsMarkdownWithoutFrontmatter()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "categories", "misc");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "plain.md"), "no frontmatter here", TestContext.Current.CancellationToken);

        var corpus = NewCorpus();
        var docs = await corpus.LoadAsync(temp.Path, categoryFolder: null, TestContext.Current.CancellationToken);

        Assert.Empty(docs);
    }

    [Fact]
    public async Task LoadAsync_SkipsMarkdownWithUnclosedFrontmatter()
    {
        using var temp = new TempDirectory();
        var folder = Path.Combine(temp.Path, "categories", "misc");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "broken.md"),
            "---\ncategory: X\nbody never closed",
            TestContext.Current.CancellationToken);

        var corpus = NewCorpus();
        var docs = await corpus.LoadAsync(temp.Path, categoryFolder: null, TestContext.Current.CancellationToken);

        Assert.Empty(docs);
    }

    private static FileSystemDocumentCorpus NewCorpus()
        => new(NullLogger<FileSystemDocumentCorpus>.Instance);

    private static async Task WriteDocAsync(string rootPath, string folder, string fileName, string body, CancellationToken cancellationToken)
    {
        var dir = Path.Combine(rootPath, "categories", folder);
        Directory.CreateDirectory(dir);
        var content = $"""
            ---
            category: {folder}
            category_folder: {folder}
            source_file: {Path.ChangeExtension(fileName, ".pdf")}
            classified_at: 2026-05-13T10:42:17.0000000+00:00
            ---

            {body}
            """;
        await File.WriteAllTextAsync(Path.Combine(dir, fileName), content, cancellationToken);
    }
}
