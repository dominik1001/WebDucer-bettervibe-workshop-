using System.CommandLine;
using Microsoft.Extensions.Logging;

namespace PaperClaw.Cli.Commands;

internal static class CommonOptions
{
    public static Option<string> Root { get; } = new("--root", "-r")
    {
        Description = "Root folder of the document management system. Created on first run if missing.",
        DefaultValueFactory = _ => "./document-management",
    };

    public static Option<Verbosity> Verbosity { get; } = new("--verbosity", "-v")
    {
        Description = "Logging verbosity: quiet | normal | detailed | diagnostic.",
        DefaultValueFactory = _ => Cli.Commands.Verbosity.Normal,
    };

    public static LogLevel ToLogLevel(this Verbosity verbosity) => verbosity switch
    {
        Cli.Commands.Verbosity.Quiet => LogLevel.Warning,
        Cli.Commands.Verbosity.Normal => LogLevel.Information,
        Cli.Commands.Verbosity.Detailed => LogLevel.Debug,
        Cli.Commands.Verbosity.Diagnostic => LogLevel.Trace,
        _ => LogLevel.Information,
    };
}

public enum Verbosity
{
    Quiet,
    Normal,
    Detailed,
    Diagnostic,
}
