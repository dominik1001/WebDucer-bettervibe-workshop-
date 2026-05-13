using PaperClaw.Core.Domain;

namespace PaperClaw.Core.Services;

public interface IDocumentStore
{
    Task FileAsync(Document document, CancellationToken cancellationToken);

    Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken);
}

public sealed class FileSystemDocumentStore : IDocumentStore
{
    public Task FileAsync(Document document, CancellationToken cancellationToken)
        => throw new NotImplementedException("Document filing not implemented yet.");

    public Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken)
        => throw new NotImplementedException("Category listing not implemented yet.");
}
