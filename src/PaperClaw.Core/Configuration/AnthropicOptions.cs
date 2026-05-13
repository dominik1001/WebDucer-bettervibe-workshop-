namespace PaperClaw.Core.Configuration;

public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    public string Model { get; set; } = "claude-haiku-4-5";

    public string? ApiKey { get; set; }

    public int MaxTokens { get; set; } = 256;

    public int MaxInputCharacters { get; set; } = 8000;
}
