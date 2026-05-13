using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaperClaw.Core.Configuration;
using PaperClaw.Core.Domain;
using PaperClaw.Core.Services;

namespace PaperClaw.Core.Tests;

public sealed class AnthropicClassifierTests
{
    [Fact]
    public async Task ClassifyAsync_ReturnsCategoryFromTrimmedResponse()
    {
        var fake = new FakeAnthropicMessageClient("Stromrechnung");
        var classifier = BuildClassifier(fake);

        var category = await classifier.ClassifyAsync(
            "Plain text body",
            [],
            TestContext.Current.CancellationToken);

        Assert.Equal("Stromrechnung", category.Name);
        Assert.Equal("stromrechnung", category.FolderPath);
    }

    [Fact]
    public async Task ClassifyAsync_StripsQuotesAndExtraLinesFromResponse()
    {
        var fake = new FakeAnthropicMessageClient("\"Steuerbescheid\"\nErklärung wird ignoriert.");
        var classifier = BuildClassifier(fake);

        var category = await classifier.ClassifyAsync(
            "Plain text body",
            [],
            TestContext.Current.CancellationToken);

        Assert.Equal("Steuerbescheid", category.Name);
        Assert.Equal("steuerbescheid", category.FolderPath);
    }

    [Fact]
    public async Task ClassifyAsync_IncludesKnownCategoriesInSystemPrompt()
    {
        var fake = new FakeAnthropicMessageClient("Stromrechnung");
        var classifier = BuildClassifier(fake);

        await classifier.ClassifyAsync(
            "Plain text body",
            [new Category("Stromrechnung", "stromrechnung"), new Category("Steuerbescheid", "steuerbescheid")],
            TestContext.Current.CancellationToken);

        Assert.NotNull(fake.LastSystemPrompt);
        Assert.Contains("Stromrechnung", fake.LastSystemPrompt!);
        Assert.Contains("Steuerbescheid", fake.LastSystemPrompt);
    }

    [Fact]
    public async Task ClassifyAsync_NoKnownCategories_SignalsKeineInPrompt()
    {
        var fake = new FakeAnthropicMessageClient("Stromrechnung");
        var classifier = BuildClassifier(fake);

        await classifier.ClassifyAsync(
            "Plain text body",
            [],
            TestContext.Current.CancellationToken);

        Assert.NotNull(fake.LastSystemPrompt);
        Assert.Contains("keine", fake.LastSystemPrompt!);
    }

    [Fact]
    public async Task ClassifyAsync_TruncatesUserMessageToMaxInputCharacters()
    {
        var fake = new FakeAnthropicMessageClient("Stromrechnung");
        var classifier = BuildClassifier(fake, options =>
        {
            options.MaxInputCharacters = 100;
        });

        var longText = new string('a', 500);
        await classifier.ClassifyAsync(longText, [], TestContext.Current.CancellationToken);

        Assert.NotNull(fake.LastUserMessage);
        Assert.Equal(100, fake.LastUserMessage!.Length);
    }

    [Fact]
    public async Task ClassifyAsync_EmptyResponse_Throws()
    {
        var fake = new FakeAnthropicMessageClient("   ");
        var classifier = BuildClassifier(fake);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            classifier.ClassifyAsync("body", [], TestContext.Current.CancellationToken));
    }

    private static AnthropicClassifier BuildClassifier(
        FakeAnthropicMessageClient fake,
        Action<AnthropicOptions>? configure = null)
    {
        var options = new AnthropicOptions();
        configure?.Invoke(options);
        return new AnthropicClassifier(
            fake,
            Options.Create(options),
            NullLogger<AnthropicClassifier>.Instance);
    }

    private sealed class FakeAnthropicMessageClient(string response) : IAnthropicMessageClient
    {
        public string? LastSystemPrompt { get; private set; }
        public string? LastUserMessage { get; private set; }

        public int? LastMaxTokens { get; private set; }

        public Task<string> SendAsync(string systemPrompt, string userMessage, int? maxTokens, CancellationToken cancellationToken)
        {
            LastSystemPrompt = systemPrompt;
            LastUserMessage = userMessage;
            LastMaxTokens = maxTokens;
            return Task.FromResult(response);
        }
    }
}
