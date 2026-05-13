namespace PaperClaw.Core.Domain;

public sealed record Document(
    string SourcePath,
    DateTimeOffset Timestamp,
    Category Category,
    string PlainText);
