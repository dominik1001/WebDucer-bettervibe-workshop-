using System.Globalization;
using Microsoft.Extensions.Logging;

namespace PaperClaw.Core.Services;

public sealed record CorpusDocument(
    string MarkdownPath,
    string PdfPath,
    string Category,
    string CategoryFolder,
    string SourceFile,
    DateTimeOffset ClassifiedAt,
    string Body);

public interface IDocumentCorpus
{
    Task<IReadOnlyList<CorpusDocument>> LoadAsync(
        string rootPath,
        string? categoryFolder,
        CancellationToken cancellationToken);
}

public sealed class FileSystemDocumentCorpus : IDocumentCorpus
{
    private const string CategoriesFolderName = "categories";
    private const string FrontmatterDelimiter = "---";

    private readonly ILogger<FileSystemDocumentCorpus> _logger;

    public FileSystemDocumentCorpus(ILogger<FileSystemDocumentCorpus> logger)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<CorpusDocument>> LoadAsync(
        string rootPath,
        string? categoryFolder,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);

        var categoriesRoot = Path.Combine(rootPath, CategoriesFolderName);
        if (!Directory.Exists(categoriesRoot))
        {
            _logger.LogDebug("Categories folder does not exist: {Path}", categoriesRoot);
            return [];
        }

        var documents = new List<CorpusDocument>();
        foreach (var directory in Directory.EnumerateDirectories(categoriesRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folderName = Path.GetFileName(directory);
            if (string.IsNullOrEmpty(folderName))
            {
                continue;
            }
            if (categoryFolder is not null &&
                !string.Equals(folderName, categoryFolder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var markdownPath in Directory.EnumerateFiles(directory, "*.md", SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var parsed = await TryParseAsync(markdownPath, folderName, cancellationToken);
                if (parsed is not null)
                {
                    documents.Add(parsed);
                }
            }
        }

        _logger.LogDebug("Loaded {Count} corpus document(s) from {Path}", documents.Count, categoriesRoot);
        return documents;
    }

    private async Task<CorpusDocument?> TryParseAsync(string markdownPath, string folderName, CancellationToken cancellationToken)
    {
        string content;
        try
        {
            content = await File.ReadAllTextAsync(markdownPath, cancellationToken);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to read transcript {Path}; skipping", markdownPath);
            return null;
        }

        if (!TrySplitFrontmatter(content, out var frontmatter, out var body))
        {
            _logger.LogWarning("Transcript {Path} has no YAML frontmatter; skipping", markdownPath);
            return null;
        }

        var fields = ParseFrontmatter(frontmatter);
        var category = fields.GetValueOrDefault("category", folderName);
        var categoryFolder = fields.GetValueOrDefault("category_folder", folderName);
        var sourceFile = fields.GetValueOrDefault("source_file", Path.GetFileNameWithoutExtension(markdownPath));
        var classifiedAtRaw = fields.GetValueOrDefault("classified_at");
        var classifiedAt = DateTimeOffset.MinValue;
        if (!string.IsNullOrWhiteSpace(classifiedAtRaw) &&
            !DateTimeOffset.TryParse(classifiedAtRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out classifiedAt))
        {
            _logger.LogWarning("Transcript {Path} has unparseable classified_at '{Value}'", markdownPath, classifiedAtRaw);
        }

        var pdfPath = Path.ChangeExtension(markdownPath, ".pdf");

        return new CorpusDocument(
            MarkdownPath: markdownPath,
            PdfPath: pdfPath,
            Category: category,
            CategoryFolder: categoryFolder,
            SourceFile: sourceFile,
            ClassifiedAt: classifiedAt,
            Body: body.TrimStart('\r', '\n'));
    }

    private static bool TrySplitFrontmatter(string content, out string frontmatter, out string body)
    {
        frontmatter = string.Empty;
        body = content;

        var span = content.AsSpan();
        if (!span.StartsWith(FrontmatterDelimiter))
        {
            return false;
        }

        var afterOpenIndex = FrontmatterDelimiter.Length;
        if (afterOpenIndex < span.Length && (span[afterOpenIndex] == '\r' || span[afterOpenIndex] == '\n'))
        {
            afterOpenIndex = SkipNewline(span, afterOpenIndex);
        }
        else if (afterOpenIndex != span.Length)
        {
            return false;
        }

        var closingIndex = content.IndexOf("\n" + FrontmatterDelimiter, afterOpenIndex, StringComparison.Ordinal);
        if (closingIndex < 0)
        {
            return false;
        }

        var frontmatterEnd = closingIndex;
        if (frontmatterEnd > 0 && content[frontmatterEnd - 1] == '\r')
        {
            frontmatterEnd--;
        }

        frontmatter = content[afterOpenIndex..frontmatterEnd];

        var afterClose = closingIndex + 1 + FrontmatterDelimiter.Length;
        if (afterClose < content.Length)
        {
            afterClose = SkipNewline(content.AsSpan(), afterClose);
        }
        body = afterClose >= content.Length ? string.Empty : content[afterClose..];
        return true;
    }

    private static int SkipNewline(ReadOnlySpan<char> span, int index)
    {
        if (index < span.Length && span[index] == '\r')
        {
            index++;
        }
        if (index < span.Length && span[index] == '\n')
        {
            index++;
        }
        return index;
    }

    private static Dictionary<string, string> ParseFrontmatter(string frontmatter)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in frontmatter.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0)
            {
                continue;
            }
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
            }
            result[key] = value;
        }
        return result;
    }
}
