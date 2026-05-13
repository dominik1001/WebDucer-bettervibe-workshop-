using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaperClaw.Core.Handlers;

namespace PaperClaw.Cli.Commands;

internal static class SearchCommand
{
    public static Command Build(Func<Verbosity, IServiceProvider> serviceProviderFactory)
    {
        var queryArgument = new Argument<string>("query")
        {
            Description = "Natural-language question to ask the document collection.",
        };

        var command = new Command("search", "Search the classified document collection by asking a question.");
        command.Arguments.Add(queryArgument);
        command.Options.Add(CommonOptions.Root);
        command.Options.Add(CommonOptions.Verbosity);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var query = parseResult.GetValue(queryArgument)!;
            var root = parseResult.GetValue(CommonOptions.Root)!;
            var verbosity = parseResult.GetValue(CommonOptions.Verbosity);

            await using var services = (ServiceProvider)serviceProviderFactory(verbosity);
            var logger = services.GetRequiredService<ILogger<Program>>();
            var handler = services.GetRequiredService<ISearchHandler>();

            logger.LogInformation("Searching documents under {Root} for: {Query}", root, query);
            var result = await handler.HandleAsync(new SearchRequest(root, query), cancellationToken);
            foreach (var hit in result.Hits)
            {
                Console.WriteLine($"{hit.DocumentPath}\n  {hit.Excerpt}\n");
            }
            return 0;
        });

        return command;
    }
}
