using System.CommandLine;
using Bracecast.Cli.Dataverse;
using Bracecast.Cli.Packages;

namespace Bracecast.Cli.Commands;

/// <summary>bracecast export: templates from an environment into package folders, one brc_Export call each.</summary>
public static class ExportCommand
{
    public static Command Create()
    {
        var output = new Option<string>("--out") { Description = "The folder to write: one folder per template and label-stocks/.", Required = true };
        var templates = new Option<string[]>("--template") { Description = "Template keys to export; all active templates you can read when left out.", AllowMultipleArgumentsPerToken = true };
        var drafts = new Option<bool>("--drafts") { Description = "Also each template's newest draft, under v<n>/." };
        var command = new Command("export", "Export templates from an environment into package folders.");
        command.Options.Add(Online.Env);
        command.Options.Add(output);
        command.Options.Add(templates);
        command.Options.Add(drafts);
        command.Options.Add(Online.Login);
        command.SetAction(parse => Run(parse.GetValue(Online.Env)!, parse.GetValue(output)!, parse.GetValue(templates) ?? [], parse.GetValue(drafts), parse.GetValue(Online.Login),
            parse.InvocationConfiguration.Output, parse.InvocationConfiguration.Error));
        return command;
    }

    public static int Run(string env, string outDir, string[] keys, bool drafts, bool login, TextWriter output, TextWriter error) => Online.Guard(error, () =>
    {
        if (Online.ParseEnv(env, error) is not Uri uri) return Exit.Invalid;
        var client = Online.Connect(uri, login);
        var chosen = keys.Length > 0 ? keys.Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList() : client.TemplateKeysAsync(default).GetAwaiter().GetResult();
        Directory.CreateDirectory(outDir);
        var failed = 0;
        var skipped = 0;
        foreach (var key in chosen)
        {
            try
            {
                var package = client.ExportAsync(key, drafts, default).GetAwaiter().GetResult();
                PackageFolder.Write(outDir, package);
                output.WriteLine($"{key}: exported");
            }
            catch (DataverseException e) when (keys.Length == 0 && e.Message.Contains("has no published version", StringComparison.Ordinal))
            {
                // Listing every template finds ones with nothing to export (no published version, or no versions at all): not a failure.
                skipped++;
                output.WriteLine(drafts ? $"{key}: skipped (no published version and no draft)" : $"{key}: skipped (no published version; --drafts exports its draft)");
            }
            catch (Exception e) when (e is DataverseException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                failed++;
                error.WriteLine($"{key}: {e.Message}");
            }
        }
        output.WriteLine($"{chosen.Count - failed - skipped} of {chosen.Count} template{(chosen.Count == 1 ? "" : "s")} exported to {outDir}{(skipped > 0 ? $", {skipped} skipped" : string.Empty)}.");
        return failed == 0 ? Exit.Ok : Exit.Partial;
    });
}
