using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaperClaw.Core.Configuration;
using PaperClaw.Core.Domain;

namespace PaperClaw.Core.Services;

public interface IDocumentClassifier
{
    Task<Category> ClassifyAsync(string plainText, IReadOnlyList<Category> knownCategories, CancellationToken cancellationToken);
}

public sealed class AnthropicClassifier : IDocumentClassifier
{
    private const int MaxCategoryLength = 60;

    private readonly IAnthropicMessageClient _client;
    private readonly AnthropicOptions _options;
    private readonly ILogger<AnthropicClassifier> _logger;

    public AnthropicClassifier(
        IAnthropicMessageClient client,
        IOptions<AnthropicOptions> options,
        ILogger<AnthropicClassifier> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Category> ClassifyAsync(string plainText, IReadOnlyList<Category> knownCategories, CancellationToken cancellationToken)
    {
        var systemPrompt = BuildSystemPrompt(knownCategories);
        var userMessage = Truncate(plainText, _options.MaxInputCharacters);

        _logger.LogInformation(
            "Classifying document ({Chars} chars, truncated to {SentChars}) against {Count} known categor{Suffix}",
            plainText.Length,
            userMessage.Length,
            knownCategories.Count,
            knownCategories.Count == 1 ? "y" : "ies");

        var raw = await _client.SendAsync(systemPrompt, userMessage, cancellationToken);
        var name = NormalizeResponse(raw);

        if (string.IsNullOrEmpty(name))
        {
            throw new InvalidOperationException("Classifier returned an empty category name.");
        }

        var folder = CategoryNameSanitizer.Sanitize(name);
        _logger.LogInformation("Classified as {Category} (folder: {Folder})", name, folder);
        return new Category(name, folder);
    }

    private static string BuildSystemPrompt(IReadOnlyList<Category> knownCategories)
    {
        var known = knownCategories.Count == 0
            ? "keine"
            : string.Join(", ", knownCategories.Select(c => c.Name));

        return $"""
            Du bist ein Dokumenten-Klassifikator für deutsche Privatdokumente.
            Antworte ausschließlich mit genau einer kurzen deutschen Kategorienbezeichnung (1 bis 3 Wörter).
            Keine Anführungszeichen, keine Erklärung, keine zusätzlichen Zeilen.
            Bekannte Kategorien (bevorzuge eine davon, falls eindeutig passend): {known}.
            Falls keine bestehende Kategorie eindeutig passt, schlage eine neue, prägnante deutsche Kategorie vor.
            """;
    }

    private static string NormalizeResponse(string raw)
    {
        var trimmed = raw.Trim();

        var firstLineEnd = trimmed.IndexOfAny(['\r', '\n']);
        if (firstLineEnd >= 0)
        {
            trimmed = trimmed[..firstLineEnd].Trim();
        }

        trimmed = trimmed.Trim('"', '\'', '`', '*', '.', ' ');

        if (trimmed.Length > MaxCategoryLength)
        {
            trimmed = trimmed[..MaxCategoryLength].TrimEnd();
        }

        return trimmed;
    }

    private static string Truncate(string text, int maxLength)
    {
        if (maxLength <= 0 || text.Length <= maxLength)
        {
            return text;
        }
        return text[..maxLength];
    }
}
