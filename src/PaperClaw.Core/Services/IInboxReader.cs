using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace PaperClaw.Core.Services;

public interface IInboxReader
{
    IAsyncEnumerable<string> EnumerateAsync(string rootPath, CancellationToken cancellationToken);
}

public sealed class FileSystemInboxReader(ILogger<FileSystemInboxReader> logger) : IInboxReader
{
    private const string InboxFolderName = "inbox";

    public async IAsyncEnumerable<string> EnumerateAsync(
        string rootPath,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var inboxPath = Path.Combine(rootPath, InboxFolderName);
        if (!Directory.Exists(inboxPath))
        {
            logger.LogWarning("Inbox folder does not exist: {InboxPath}", inboxPath);
            yield break;
        }

        logger.LogInformation("Scanning inbox {InboxPath} for PDF files", inboxPath);

        var count = 0;
        foreach (var file in Directory.EnumerateFiles(inboxPath, "*.pdf", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogDebug("Discovered PDF {Path}", file);
            count++;
            yield return file;
        }

        logger.LogInformation("Inbox scan complete: {Count} PDF file(s) found", count);
        await Task.CompletedTask;
    }
}
