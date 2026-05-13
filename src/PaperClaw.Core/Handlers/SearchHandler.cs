namespace PaperClaw.Core.Handlers;

public sealed record SearchRequest(string RootPath, string Query);

public sealed record SearchHit(string DocumentPath, string Excerpt);

public sealed record SearchResult(IReadOnlyList<SearchHit> Hits);

public interface ISearchHandler
{
    Task<SearchResult> HandleAsync(SearchRequest request, CancellationToken cancellationToken);
}

public sealed class SearchHandler : ISearchHandler
{
    public Task<SearchResult> HandleAsync(SearchRequest request, CancellationToken cancellationToken)
        => throw new NotImplementedException("Search pipeline not implemented yet.");
}
