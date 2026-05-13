using System.CommandLine;
using Anthropic;
using DotNetEnv;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PaperClaw.Cli.Commands;
using PaperClaw.Core.Configuration;
using PaperClaw.Core.Handlers;
using PaperClaw.Core.Services;

namespace PaperClaw.Cli;

public sealed class Program
{
    public static Task<int> Main(string[] args)
    {
        Env.TraversePath().Load();

        var root = new RootCommand("PaperClaw - AI-driven PDF document classifier.");
        root.Subcommands.Add(ClassifyCommand.Build(BuildServices));
        root.Subcommands.Add(SearchCommand.Build(BuildServices));
        return root.Parse(args).InvokeAsync();
    }

    private static IServiceProvider BuildServices(Verbosity verbosity)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOptions<AnthropicOptions>()
            .Bind(configuration.GetSection(AnthropicOptions.SectionName))
            .PostConfigure(options =>
            {
                var keyFromEnv = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
                if (!string.IsNullOrWhiteSpace(keyFromEnv))
                {
                    options.ApiKey = keyFromEnv;
                }
            });

        services.AddLogging(builder =>
        {
            builder.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            });
            builder.SetMinimumLevel(verbosity.ToLogLevel());
        });

        services.AddSingleton<IAnthropicClient>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AnthropicOptions>>().Value;
            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                throw new InvalidOperationException(
                    "ANTHROPIC_API_KEY is not configured. Set it in environment, .env, or appsettings.json (Anthropic:ApiKey).");
            }
            return new AnthropicClient { ApiKey = options.ApiKey };
        });

        services.AddSingleton<IInboxReader, FileSystemInboxReader>();
        services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();
        services.AddSingleton<IAnthropicMessageClient, AnthropicMessageClient>();
        services.AddSingleton<IDocumentClassifier, AnthropicClassifier>();
        services.AddSingleton<IDocumentStore, FileSystemDocumentStore>();
        services.AddSingleton<IDocumentCorpus, FileSystemDocumentCorpus>();
        services.AddSingleton<IEventLog, JsonLinesEventLog>();
        services.AddSingleton<IClassifyHandler, ClassifyHandler>();
        services.AddSingleton<ISearchHandler, SearchHandler>();

        return services.BuildServiceProvider();
    }
}
