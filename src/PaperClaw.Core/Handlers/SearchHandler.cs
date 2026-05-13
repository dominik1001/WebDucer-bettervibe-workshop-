using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaperClaw.Core.Configuration;
using PaperClaw.Core.Services;

namespace PaperClaw.Core.Handlers;

public sealed record SearchRequest(string RootPath, string Query, string? CategoryFolder = null, int Limit = SearchHandler.DefaultLimit);

public sealed record SearchHit(string DocumentPath, string Excerpt);

public sealed record SearchResult(string Answer, IReadOnlyList<SearchHit> Hits);

public interface ISearchHandler
{
    Task<SearchResult> HandleAsync(SearchRequest request, CancellationToken cancellationToken);
}

public sealed class SearchHandler : ISearchHandler
{
    public const int DefaultLimit = 5;
    public const int SearchMaxTokens = 2048;

    private static readonly JsonSerializerOptions ResponseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly IDocumentCorpus _corpus;
    private readonly IAnthropicMessageClient _client;
    private readonly IEventLog _eventLog;
    private readonly AnthropicOptions _options;
    private readonly ILogger<SearchHandler> _logger;

    public SearchHandler(
        IDocumentCorpus corpus,
        IAnthropicMessageClient client,
        IEventLog eventLog,
        IOptions<AnthropicOptions> options,
        ILogger<SearchHandler> logger)
    {
        _corpus = corpus;
        _client = client;
        _eventLog = eventLog;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SearchResult> HandleAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.RootPath);
        ArgumentException.ThrowIfNullOrEmpty(request.Query);
        var limit = request.Limit < 1 ? DefaultLimit : request.Limit;

        var runId = Guid.NewGuid();
        var stopwatch = Stopwatch.StartNew();
        var corpusSize = 0;
        var hitCount = 0;
        var wasTruncated = false;

        _logger.LogInformation("Starting search run {RunId} against {RootPath} for: {Query}", runId, request.RootPath, request.Query);

        await _eventLog.AppendAsync(
            request.RootPath,
            new SearchStartedEvent
            {
                RunId = runId,
                Timestamp = DateTimeOffset.UtcNow,
                RootPath = request.RootPath,
                Query = request.Query,
                Limit = limit,
                CategoryFolder = request.CategoryFolder,
            },
            cancellationToken);

        try
        {
            var documents = await _corpus.LoadAsync(request.RootPath, request.CategoryFolder, cancellationToken);
            corpusSize = documents.Count;

            if (documents.Count == 0)
            {
                _logger.LogInformation("Corpus is empty under {RootPath}", request.RootPath);
                return new SearchResult(
                    "Im Dokumenten-Bestand befinden sich noch keine klassifizierten Dokumente. Bitte zuerst `paperclaw classify` ausführen.",
                    []);
            }

            var (prompt, truncated) = BuildPrompt(request.Query, documents, limit);
            wasTruncated = truncated;
            var systemPrompt = BuildSystemPrompt(limit);

            string raw;
            try
            {
                raw = await _client.SendAsync(systemPrompt, prompt, SearchMaxTokens, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Search LLM call failed");
                throw;
            }

            var result = ParseResponse(raw, documents, limit);
            hitCount = result.Hits.Count;
            return result;
        }
        finally
        {
            stopwatch.Stop();
            await _eventLog.AppendAsync(
                request.RootPath,
                new SearchCompletedEvent
                {
                    RunId = runId,
                    Timestamp = DateTimeOffset.UtcNow,
                    CorpusSize = corpusSize,
                    HitCount = hitCount,
                    WasTruncated = wasTruncated,
                    DurationMs = stopwatch.ElapsedMilliseconds,
                },
                CancellationToken.None);
        }
    }

    private static string BuildSystemPrompt(int limit)
    {
        return $$"""
            Du bist ein Such-Assistent für eine private deutsche Dokumentensammlung.
            Beantworte die Frage des Nutzers ausschließlich auf Basis der bereitgestellten Dokumente.
            Antworte ausschließlich mit gültigem JSON in genau diesem Format, ohne zusätzlichen Text und ohne Markdown-Codefences:
            {"answer": "<kurze Antwort auf die Frage>", "hits": [{"path": "<exakter Pfad aus dem Kontext>", "excerpt": "<knapper Beleg, 1-2 Sätze>"}]}
            Maximal {{limit}} Treffer. Wenn nichts passt: `answer` knapp begründen, `hits` leer lassen.
            Verwende ausschließlich Pfade, die im Kontext vorkommen. Erfinde keine Dokumente.
            """;
    }

    private (string Prompt, bool Truncated) BuildPrompt(string query, IReadOnlyList<CorpusDocument> documents, int limit)
    {
        var totalBudget = Math.Max(_options.MaxInputCharacters, 1000);
        var perDocBudget = Math.Max(totalBudget / Math.Max(documents.Count, 1), 200);

        var builder = new StringBuilder();
        builder.Append("Frage: ").AppendLine(query);
        builder.AppendLine();
        builder.Append("Maximal ").Append(limit).AppendLine(" Treffer zurückgeben.");
        builder.AppendLine();
        builder.AppendLine("Dokumente:");

        var used = builder.Length;
        var truncated = false;
        foreach (var doc in documents)
        {
            var body = doc.Body.Length > perDocBudget ? doc.Body[..perDocBudget] + "…" : doc.Body;
            var block = $"\n### {doc.MarkdownPath}\nKategorie: {doc.Category}\nQuelldatei: {doc.SourceFile}\n\n{body}\n";
            if (used + block.Length > totalBudget && builder.Length > 0)
            {
                truncated = true;
                break;
            }
            builder.Append(block);
            used += block.Length;
        }

        return (builder.ToString(), truncated);
    }

    private SearchResult ParseResponse(string raw, IReadOnlyList<CorpusDocument> documents, int limit)
    {
        var cleaned = StripCodeFences(raw).Trim();

        LlmResponse? parsed = null;
        try
        {
            parsed = JsonSerializer.Deserialize<LlmResponse>(cleaned, ResponseOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse LLM response as JSON; returning raw answer with no hits");
        }

        if (parsed is null)
        {
            return new SearchResult(raw.Trim(), []);
        }

        var byPath = documents.ToDictionary(d => d.MarkdownPath, StringComparer.Ordinal);
        var hits = new List<SearchHit>();
        foreach (var hit in parsed.Hits ?? [])
        {
            if (string.IsNullOrWhiteSpace(hit.Path))
            {
                continue;
            }
            var resolved = ResolvePath(hit.Path, byPath, documents);
            if (resolved is null)
            {
                _logger.LogDebug("Dropping hit with unknown path: {Path}", hit.Path);
                continue;
            }
            hits.Add(new SearchHit(resolved, (hit.Excerpt ?? string.Empty).Trim()));
            if (hits.Count >= limit)
            {
                break;
            }
        }

        return new SearchResult((parsed.Answer ?? string.Empty).Trim(), hits);
    }

    private static string? ResolvePath(string path, Dictionary<string, CorpusDocument> byPath, IReadOnlyList<CorpusDocument> documents)
    {
        if (byPath.ContainsKey(path))
        {
            return path;
        }
        foreach (var doc in documents)
        {
            if (doc.MarkdownPath.EndsWith(path, StringComparison.Ordinal))
            {
                return doc.MarkdownPath;
            }
        }
        return null;
    }

    private static string StripCodeFences(string raw)
    {
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewline = trimmed.IndexOf('\n');
        if (firstNewline < 0)
        {
            return trimmed;
        }
        var inner = trimmed[(firstNewline + 1)..];
        if (inner.EndsWith("```", StringComparison.Ordinal))
        {
            inner = inner[..^3];
        }
        return inner.Trim();
    }

    private sealed class LlmResponse
    {
        [JsonPropertyName("answer")]
        public string? Answer { get; set; }

        [JsonPropertyName("hits")]
        public List<LlmHit>? Hits { get; set; }
    }

    private sealed class LlmHit
    {
        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("excerpt")]
        public string? Excerpt { get; set; }
    }
}
