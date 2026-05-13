using System.CommandLine;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaperClaw.Core.Handlers;

namespace PaperClaw.Cli.Commands;

internal static class SearchCommand
{
    private static readonly JsonSerializerOptions JsonOutputOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
    };

    public static Command Build(Func<Verbosity, IServiceProvider> serviceProviderFactory)
    {
        var queryArgument = new Argument<string>("query")
        {
            Description = "Natural-language question to ask the document collection.",
        };

        var categoryOption = new Option<string?>("--category", "-c")
        {
            Description = "Restrict the search to a single category folder (slug as found under categories/).",
            DefaultValueFactory = _ => null,
        };

        var limitOption = new Option<int>("--limit", "-n")
        {
            Description = "Maximum number of hits to return (1-50).",
            DefaultValueFactory = _ => SearchHandler.DefaultLimit,
        };

        var jsonOption = new Option<bool>("--json")
        {
            Description = "Emit the result as JSON on stdout.",
            DefaultValueFactory = _ => false,
        };

        var command = new Command("search", "Search the classified document collection by asking a question.");
        command.Arguments.Add(queryArgument);
        command.Options.Add(CommonOptions.Root);
        command.Options.Add(CommonOptions.Verbosity);
        command.Options.Add(categoryOption);
        command.Options.Add(limitOption);
        command.Options.Add(jsonOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var query = parseResult.GetValue(queryArgument)!;
            var root = parseResult.GetValue(CommonOptions.Root)!;
            var verbosity = parseResult.GetValue(CommonOptions.Verbosity);
            var category = parseResult.GetValue(categoryOption);
            var limit = parseResult.GetValue(limitOption);
            var json = parseResult.GetValue(jsonOption);

            if (limit < 1 || limit > 50)
            {
                Console.Error.WriteLine("--limit must be between 1 and 50.");
                return 2;
            }

            // When emitting JSON to stdout, force quiet logging so the stream stays parseable.
            var effectiveVerbosity = json ? Verbosity.Quiet : verbosity;

            await using var services = (ServiceProvider)serviceProviderFactory(effectiveVerbosity);
            var logger = services.GetRequiredService<ILogger<Program>>();
            var handler = services.GetRequiredService<ISearchHandler>();

            logger.LogInformation("Searching documents under {Root} for: {Query}", root, query);
            var result = await handler.HandleAsync(
                new SearchRequest(root, query, category, limit),
                cancellationToken);

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOutputOptions));
            }
            else
            {
                Console.WriteLine($"Answer: {result.Answer}");
                Console.WriteLine();
                if (result.Hits.Count == 0)
                {
                    Console.WriteLine("(keine Treffer)");
                }
                else
                {
                    Console.WriteLine("Hits:");
                    for (var i = 0; i < result.Hits.Count; i++)
                    {
                        var hit = result.Hits[i];
                        Console.WriteLine($"  {i + 1}. {hit.DocumentPath}");
                        if (!string.IsNullOrEmpty(hit.Excerpt))
                        {
                            Console.WriteLine($"     {hit.Excerpt}");
                        }
                    }
                }
            }
            return 0;
        });

        return command;
    }
}
