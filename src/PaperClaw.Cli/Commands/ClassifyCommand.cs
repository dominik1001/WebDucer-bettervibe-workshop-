using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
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
            var handler = services.GetRequiredService<IClassifyHandler>();

            var result = await handler.HandleAsync(new ClassifyRequest(root), cancellationToken);
            return result.Failed == 0 ? 0 : 1;
        });

        return command;
    }
}
