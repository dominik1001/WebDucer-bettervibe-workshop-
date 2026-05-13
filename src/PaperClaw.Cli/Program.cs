using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaperClaw.Cli.Commands;
using PaperClaw.Core.Handlers;
using PaperClaw.Core.Services;

namespace PaperClaw.Cli;

public sealed class Program
{
    public static Task<int> Main(string[] args)
    {
        var root = new RootCommand("PaperClaw - AI-driven PDF document classifier.");
        root.Subcommands.Add(ClassifyCommand.Build(BuildServices));
        root.Subcommands.Add(SearchCommand.Build(BuildServices));
        return root.Parse(args).InvokeAsync();
    }

    private static IServiceProvider BuildServices(Verbosity verbosity)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder =>
        {
            builder.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            });
            builder.SetMinimumLevel(verbosity.ToLogLevel());
        });

        services.AddSingleton<IInboxReader, FileSystemInboxReader>();
        services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();
        services.AddSingleton<IDocumentClassifier, AnthropicClassifier>();
        services.AddSingleton<IDocumentStore, FileSystemDocumentStore>();
        services.AddSingleton<IClassifyHandler, ClassifyHandler>();
        services.AddSingleton<ISearchHandler, SearchHandler>();

        return services.BuildServiceProvider();
    }
}
