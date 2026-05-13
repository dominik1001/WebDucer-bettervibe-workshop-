using PaperClaw.Core.Domain;

namespace PaperClaw.Core.Services;

public interface IDocumentClassifier
{
    Task<Category> ClassifyAsync(string plainText, IReadOnlyList<Category> knownCategories, CancellationToken cancellationToken);
}

public sealed class AnthropicClassifier : IDocumentClassifier
{
    public Task<Category> ClassifyAsync(string plainText, IReadOnlyList<Category> knownCategories, CancellationToken cancellationToken)
        => throw new NotImplementedException("Anthropic classification not implemented yet.");
}
