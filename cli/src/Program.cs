using System.CommandLine;
using Bracecast.Cli.Commands;

namespace Bracecast.Cli;

/// <summary>Exit codes pipelines depend on (cli/CLAUDE.md).</summary>
public static class Exit
{
    public const int Ok = 0;
    public const int Invalid = 1;
    public const int Connection = 2;
    public const int Partial = 3;
}

public static class Program
{
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter output, TextWriter error) =>
        Root().Parse(args).Invoke(new InvocationConfiguration { Output = output, Error = error });

    public static RootCommand Root()
    {
        var root = new RootCommand("Bracecast template packages: validate, export, import and diff. See https://bracecast.io/docs/alm.");
        root.Subcommands.Add(ValidateCommand.Create());
        root.Subcommands.Add(ExportCommand.Create());
        root.Subcommands.Add(ImportCommand.Create());
        root.Subcommands.Add(DiffCommand.Create());
        root.Subcommands.Add(ReferenceCommand.Create(root));
        return root;
    }
}
