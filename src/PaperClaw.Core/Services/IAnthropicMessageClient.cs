using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaperClaw.Core.Configuration;

namespace PaperClaw.Core.Services;

public interface IAnthropicMessageClient
{
    Task<string> SendAsync(string systemPrompt, string userMessage, CancellationToken cancellationToken)
        => SendAsync(systemPrompt, userMessage, maxTokens: null, cancellationToken);

    Task<string> SendAsync(string systemPrompt, string userMessage, int? maxTokens, CancellationToken cancellationToken);
}

public sealed class AnthropicMessageClient : IAnthropicMessageClient
{
    private readonly IAnthropicClient _client;
    private readonly AnthropicOptions _options;
    private readonly ILogger<AnthropicMessageClient> _logger;

    public AnthropicMessageClient(
        IAnthropicClient client,
        IOptions<AnthropicOptions> options,
        ILogger<AnthropicMessageClient> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> SendAsync(string systemPrompt, string userMessage, int? maxTokens, CancellationToken cancellationToken)
    {
        var effectiveMaxTokens = maxTokens ?? _options.MaxTokens;
        var parameters = new MessageCreateParams
        {
            Model = _options.Model,
            MaxTokens = effectiveMaxTokens,
            System = systemPrompt,
            Messages = new List<MessageParam>
            {
                new()
                {
                    Role = "user",
                    Content = userMessage,
                },
            },
        };

        _logger.LogDebug("Sending Anthropic request: model={Model}, maxTokens={MaxTokens}, userChars={Chars}",
            _options.Model, effectiveMaxTokens, userMessage.Length);

        var response = await _client.Messages.Create(parameters, cancellationToken);

        foreach (var block in response.Content)
        {
            if (block.TryPickText(out var text))
            {
                return text.Text;
            }
        }

        throw new InvalidOperationException("Anthropic response contained no text block.");
    }
}
