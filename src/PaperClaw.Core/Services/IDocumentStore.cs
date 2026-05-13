using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using PaperClaw.Core.Domain;

namespace PaperClaw.Core.Services;

public sealed record FilingResult(string TargetPdfPath, string TargetMarkdownPath);

public interface IDocumentStore
{
    Task<FilingResult> FileAsync(string rootPath, Document document, CancellationToken cancellationToken);

    Task<IReadOnlyList<Category>> ListCategoriesAsync(string rootPath, CancellationToken cancellationToken);
}

public sealed class FileSystemDocumentStore : IDocumentStore
{
    private const string CategoriesFolderName = "categories";
    private const string TimestampFormat = "yyyyMMddHHmmss";

    private readonly ILogger<FileSystemDocumentStore> _logger;

    public FileSystemDocumentStore(ILogger<FileSystemDocumentStore> logger)
    {
        _logger = logger;
    }

    public Task<IReadOnlyList<Category>> ListCategoriesAsync(string rootPath, CancellationToken cancellationToken)
    {
        var categoriesRoot = Path.Combine(rootPath, CategoriesFolderName);
        if (!Directory.Exists(categoriesRoot))
        {
            _logger.LogDebug("Categories folder does not exist yet: {Path}", categoriesRoot);
            return Task.FromResult<IReadOnlyList<Category>>([]);
        }

        var categories = new List<Category>();
        foreach (var directory in Directory.EnumerateDirectories(categoriesRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folderName = Path.GetFileName(directory);
            if (!string.IsNullOrEmpty(folderName))
            {
                categories.Add(new Category(folderName, folderName));
            }
        }

        _logger.LogDebug("Discovered {Count} existing categor{Suffix}", categories.Count, categories.Count == 1 ? "y" : "ies");
        return Task.FromResult<IReadOnlyList<Category>>(categories);
    }

    public async Task<FilingResult> FileAsync(string rootPath, Document document, CancellationToken cancellationToken)
    {
        var targetFolder = Path.Combine(rootPath, CategoriesFolderName, document.Category.FolderPath);
        Directory.CreateDirectory(targetFolder);

        var sourceName = Path.GetFileNameWithoutExtension(document.SourcePath);
        var extension = Path.GetExtension(document.SourcePath);
        var timestamp = document.Timestamp.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        var baseName = $"{timestamp}_{sourceName}";

        var targetPdf = Path.Combine(targetFolder, baseName + extension);
        var targetMarkdown = Path.Combine(targetFolder, baseName + ".md");

        File.Move(document.SourcePath, targetPdf, overwrite: false);
        _logger.LogInformation("Moved {Source} -> {Target}", document.SourcePath, targetPdf);

        var markdown = BuildMarkdown(document, sourceName + extension);
        await File.WriteAllTextAsync(targetMarkdown, markdown, Encoding.UTF8, cancellationToken);
        _logger.LogInformation("Wrote {Target}", targetMarkdown);

        return new FilingResult(targetPdf, targetMarkdown);
    }

    private static string BuildMarkdown(Document document, string originalFileName)
    {
        var classifiedAt = document.Timestamp.ToString("o", CultureInfo.InvariantCulture);
        var builder = new StringBuilder();
        builder.AppendLine("---");
        builder.Append("category: ").AppendLine(EscapeYaml(document.Category.Name));
        builder.Append("category_folder: ").AppendLine(EscapeYaml(document.Category.FolderPath));
        builder.Append("source_file: ").AppendLine(EscapeYaml(originalFileName));
        builder.Append("classified_at: ").AppendLine(classifiedAt);
        builder.AppendLine("---");
        builder.AppendLine();
        builder.Append(document.PlainText);
        return builder.ToString();
    }

    private static string EscapeYaml(string value)
    {
        if (value.IndexOfAny(['"', '\\', ':', '#', '\n', '\r']) < 0)
        {
            return value;
        }
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }
}
