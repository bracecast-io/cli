using System.CommandLine;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Commands;

/// <summary>
/// bracecast reference (hidden): every command, argument and option with its description, and the exit codes, as JSON.
/// The website's CLI reference page is built from it (website/src/data/cli-reference.json, written by
/// cli/scripts/reference.ps1), so the docs can't drift from the commands; a test fails when the file is stale.
/// </summary>
public static class ReferenceCommand
{
    public static Command Create(RootCommand root)
    {
        var command = new Command("reference", "The command reference as JSON, for the website.") { Hidden = true };
        command.SetAction(parse => parse.InvocationConfiguration.Output.Write(Json(root)));
        return command;
    }

    public static string Json(RootCommand root) => Canonical.Write(new JObject
    {
        ["description"] = root.Description,
        ["commands"] = new JArray(root.Subcommands.Where(c => !c.Hidden).Select(c => new JObject
        {
            ["name"] = c.Name,
            ["description"] = c.Description,
            ["arguments"] = new JArray(c.Arguments.Select(a => new JObject { ["name"] = a.Name, ["description"] = a.Description })),
            ["options"] = new JArray(c.Options.Where(o => !o.Hidden).Select(o => new JObject
            {
                ["name"] = o.Name,
                ["description"] = o.Description,
                ["required"] = o.Required,
                ["flag"] = o.ValueType == typeof(bool),
            })),
        })),
        ["exitCodes"] = new JArray(
            new JObject { ["code"] = Exit.Ok, ["meaning"] = "Success. For diff: no differences." },
            new JObject { ["code"] = Exit.Invalid, ["meaning"] = "Validation errors, or bad arguments. For diff: differences found. With import --strict: the first blocked template." },
            new JObject { ["code"] = Exit.Connection, ["meaning"] = "Sign-in or connection failure. For diff: couldn't compare." },
            new JObject { ["code"] = Exit.Partial, ["meaning"] = "Import finished with a template blocked or, with --publish, left as a draft." }),
    });
}
