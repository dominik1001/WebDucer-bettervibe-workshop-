using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaperClaw.Core.Handlers;

namespace PaperClaw.Cli.Commands;

internal static class ClassifyCommand
{
    public static Command Build(Func<Verbosity, IServiceProvider> serviceProviderFactory)
    {
        var command = new Command("classify", "Classify new PDF files from the inbox and file them into category folders.");
        command.Options.Add(CommonOptions.Root);
        command.Options.Add(CommonOptions.Verbosity);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var root = parseResult.GetValue(CommonOptions.Root)!;
            var verbosity = parseResult.GetValue(CommonOptions.Verbosity);

            await using var services = (ServiceProvider)serviceProviderFactory(verbosity);
            var logger = services.GetRequiredService<ILogger<Program>>();
            var handler = services.GetRequiredService<IClassifyHandler>();

            logger.LogInformation("Classifying documents under {Root}", root);
            var result = await handler.HandleAsync(new ClassifyRequest(root), cancellationToken);
            logger.LogInformation("Processed {Count} document(s).", result.Processed);
            return 0;
        });

        return command;
    }
}
