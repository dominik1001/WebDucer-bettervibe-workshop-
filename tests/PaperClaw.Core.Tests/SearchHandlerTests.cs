using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaperClaw.Core.Configuration;
using PaperClaw.Core.Handlers;
using PaperClaw.Core.Services;
using PaperClaw.Core.Tests.Support;

namespace PaperClaw.Core.Tests;

public sealed class SearchHandlerTests
{
    [Fact]
    public async Task HandleAsync_EmptyCorpus_ReturnsHelpfulAnswer_AndSkipsLlmCall()
    {
        using var temp = new TempDirectory();
        var corpus = new FakeCorpus([]);
        var client = new FakeAnthropicMessageClient("should-not-be-called");
        var log = new JsonLinesEventLog();
        var handler = NewHandler(corpus, client, log);

        var result = await handler.HandleAsync(
            new SearchRequest(temp.Path, "irgendetwas"),
            TestContext.Current.CancellationToken);

        Assert.Empty(result.Hits);
        Assert.Contains("klassifizierten Dokumente", result.Answer);
        Assert.Equal(0, client.CallCount);

        var events = await File.ReadAllLinesAsync(Path.Combine(temp.Path, "events.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(2, events.Length);
        Assert.Contains("search_started", events[0]);
        Assert.Contains("search_completed", events[1]);
        Assert.Contains("\"corpus_size\":0", events[1]);
        Assert.Contains("\"hit_count\":0", events[1]);
    }

    [Fact]
    public async Task HandleAsync_HappyPath_ReturnsParsedAnswerAndHits_AndForwardsCategoryFilter()
    {
        using var temp = new TempDirectory();
        var mdA = Path.Combine(temp.Path, "categories", "stromrechnung", "a.md");
        var mdB = Path.Combine(temp.Path, "categories", "stromrechnung", "b.md");
        var corpus = new FakeCorpus([
            new CorpusDocument(mdA, mdA.Replace(".md", ".pdf"), "Stromrechnung", "stromrechnung", "a.pdf", DateTimeOffset.UtcNow, "Strom 100 EUR"),
            new CorpusDocument(mdB, mdB.Replace(".md", ".pdf"), "Stromrechnung", "stromrechnung", "b.pdf", DateTimeOffset.UtcNow, "Strom 200 EUR"),
        ]);

        var responseJson = $$"""
            {"answer": "Es gibt zwei Stromrechnungen.", "hits": [
              {"path": "{{mdA.Replace("\\", "\\\\")}}", "excerpt": "Beleg A"},
              {"path": "{{mdB.Replace("\\", "\\\\")}}", "excerpt": "Beleg B"},
              {"path": "/nonexistent.md", "excerpt": "hallucinated"}
            ]}
            """;
        var client = new FakeAnthropicMessageClient(responseJson);
        var handler = NewHandler(corpus, client, new JsonLinesEventLog());

        var result = await handler.HandleAsync(
            new SearchRequest(temp.Path, "Wieviel Strom?", CategoryFolder: "stromrechnung", Limit: 5),
            TestContext.Current.CancellationToken);

        Assert.Equal("Es gibt zwei Stromrechnungen.", result.Answer);
        Assert.Equal(2, result.Hits.Count);
        Assert.Equal(mdA, result.Hits[0].DocumentPath);
        Assert.Equal("Beleg A", result.Hits[0].Excerpt);
        Assert.Equal("stromrechnung", corpus.LastCategoryFolder);
    }

    [Fact]
    public async Task HandleAsync_RespectsLimit()
    {
        using var temp = new TempDirectory();
        var docs = Enumerable.Range(0, 4)
            .Select(i =>
            {
                var p = Path.Combine(temp.Path, "categories", "x", $"{i}.md");
                return new CorpusDocument(p, p.Replace(".md", ".pdf"), "X", "x", $"{i}.pdf", DateTimeOffset.UtcNow, $"body {i}");
            })
            .ToList();
        var corpus = new FakeCorpus(docs);
        var hitsJson = string.Join(",", docs.Select(d => $"{{\"path\":\"{d.MarkdownPath.Replace("\\", "\\\\")}\",\"excerpt\":\"e\"}}"));
        var response = $"{{\"answer\":\"ok\",\"hits\":[{hitsJson}]}}";
        var client = new FakeAnthropicMessageClient(response);
        var handler = NewHandler(corpus, client, new JsonLinesEventLog());

        var result = await handler.HandleAsync(
            new SearchRequest(temp.Path, "frage", Limit: 2),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Hits.Count);
    }

    [Fact]
    public async Task HandleAsync_TolerantParseOnMalformedJson_ReturnsRawAsAnswer()
    {
        using var temp = new TempDirectory();
        var md = Path.Combine(temp.Path, "categories", "x", "a.md");
        var corpus = new FakeCorpus([
            new CorpusDocument(md, md.Replace(".md", ".pdf"), "X", "x", "a.pdf", DateTimeOffset.UtcNow, "body"),
        ]);
        var client = new FakeAnthropicMessageClient("not actually json");
        var handler = NewHandler(corpus, client, new JsonLinesEventLog());

        var result = await handler.HandleAsync(
            new SearchRequest(temp.Path, "frage"),
            TestContext.Current.CancellationToken);

        Assert.Equal("not actually json", result.Answer);
        Assert.Empty(result.Hits);
    }

    [Fact]
    public async Task HandleAsync_EmitsCompletedEvent_EvenWhenLlmThrows()
    {
        using var temp = new TempDirectory();
        var md = Path.Combine(temp.Path, "categories", "x", "a.md");
        var corpus = new FakeCorpus([
            new CorpusDocument(md, md.Replace(".md", ".pdf"), "X", "x", "a.pdf", DateTimeOffset.UtcNow, "body"),
        ]);
        var client = new ThrowingAnthropicMessageClient();
        var log = new JsonLinesEventLog();
        var handler = NewHandler(corpus, client, log);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SearchRequest(temp.Path, "frage"),
            TestContext.Current.CancellationToken));

        var events = await File.ReadAllLinesAsync(Path.Combine(temp.Path, "events.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(2, events.Length);
        Assert.Contains("search_started", events[0]);
        Assert.Contains("search_completed", events[1]);
    }

    [Fact]
    public async Task HandleAsync_StripsCodeFences_BeforeParsing()
    {
        using var temp = new TempDirectory();
        var md = Path.Combine(temp.Path, "categories", "x", "a.md");
        var corpus = new FakeCorpus([
            new CorpusDocument(md, md.Replace(".md", ".pdf"), "X", "x", "a.pdf", DateTimeOffset.UtcNow, "body"),
        ]);
        var fenced = $"```json\n{{\"answer\":\"hi\",\"hits\":[{{\"path\":\"{md.Replace("\\", "\\\\")}\",\"excerpt\":\"e\"}}]}}\n```";
        var client = new FakeAnthropicMessageClient(fenced);
        var handler = NewHandler(corpus, client, new JsonLinesEventLog());

        var result = await handler.HandleAsync(
            new SearchRequest(temp.Path, "frage"),
            TestContext.Current.CancellationToken);

        Assert.Equal("hi", result.Answer);
        Assert.Single(result.Hits);
    }

    private static SearchHandler NewHandler(IDocumentCorpus corpus, IAnthropicMessageClient client, IEventLog log)
    {
        var options = Options.Create(new AnthropicOptions { MaxInputCharacters = 4000 });
        return new SearchHandler(corpus, client, log, options, NullLogger<SearchHandler>.Instance);
    }

    private sealed class FakeCorpus(IReadOnlyList<CorpusDocument> documents) : IDocumentCorpus
    {
        public string? LastCategoryFolder { get; private set; }

        public Task<IReadOnlyList<CorpusDocument>> LoadAsync(string rootPath, string? categoryFolder, CancellationToken cancellationToken)
        {
            LastCategoryFolder = categoryFolder;
            return Task.FromResult(documents);
        }
    }

    private sealed class FakeAnthropicMessageClient(string response) : IAnthropicMessageClient
    {
        public int CallCount { get; private set; }

        public Task<string> SendAsync(string systemPrompt, string userMessage, int? maxTokens, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(response);
        }
    }

    private sealed class ThrowingAnthropicMessageClient : IAnthropicMessageClient
    {
        public Task<string> SendAsync(string systemPrompt, string userMessage, int? maxTokens, CancellationToken cancellationToken)
            => throw new InvalidOperationException("boom");
    }
}
