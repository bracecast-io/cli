using System.CommandLine;
using Bracecast.Cli.Packages;
using Bracecast.Cli.Validate;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Commands;

/// <summary>bracecast validate: every template folder under a directory, offline. Exit 1 on any problem.</summary>
public static class ValidateCommand
{
    public static Command Create()
    {
        var directory = new Argument<string>("directory") { Description = "A template folder, or a folder of them: every folder holding a manifest.json, searched recursively. A folder of package JSON files (the gallery build's packages/, or brc_Export's output) is unpacked and checked the same way." };
        var stocks = new Option<string[]>("--label-stocks") { Description = "Folders holding label stocks as <key>.json, besides label-stocks/ next to each template.", AllowMultipleArgumentsPerToken = true };
        var json = new Option<bool>("--json") { Description = "Machine-readable output: {\"templates\": [{\"path\", \"problems\": [{\"file\", \"message\"}]}]}." };
        var renderer = new Option<string>("--renderer-url") { Description = "Also compile each template's newest version through this renderer's /validate. Needs BRC_RENDERER_KEY and BRC_ORG_ID set; nothing is rendered or billed." };
        var command = new Command("validate", "Check template packages on disk against the contracts: files, hashes, layouts and label stocks.");
        command.Arguments.Add(directory);
        command.Options.Add(stocks);
        command.Options.Add(json);
        command.Options.Add(renderer);
        command.SetAction(parse => Run(parse.GetValue(directory)!, parse.GetValue(stocks) ?? [], parse.GetValue(json), parse.InvocationConfiguration.Output, parse.InvocationConfiguration.Error, parse.GetValue(renderer)));
        return command;
    }

    /// <summary>Makes the renderer check from --renderer-url and the environment; tests replace it.</summary>
    public static Func<string?, TextWriter, RendererCheck?> Renderer = (url, error) => RendererCheck.FromEnvironment(url, error);

    public static int Run(string directory, string[] stockDirs, bool json, TextWriter output, TextWriter error, string? rendererUrl = null)
    {
        RendererCheck? renderer;
        try
        {
            renderer = Renderer(rendererUrl, error);
        }
        catch (ArgumentException)
        {
            return Exit.Invalid; // the message is written
        }
        if (!Directory.Exists(directory))
        {
            error.WriteLine($"No such folder: {directory}");
            return Exit.Invalid;
        }
        var root = Path.GetFullPath(directory);
        string? unpacked = null;
        try
        {
            var dirs = PackageFolder.TemplateDirs(root);
            if (dirs.Count == 0 && UnpackPackages(root, error) is string temp)
            {
                // Package JSON files, each a template in transit: checked as the folders they'd be written to.
                unpacked = temp;
                root = temp;
                dirs = PackageFolder.TemplateDirs(root);
            }
            if (dirs.Count == 0)
            {
                error.WriteLine($"No template folders (manifest.json) or package files under {directory}.");
                return Exit.Invalid;
            }
            return Check(root, dirs, stockDirs, json, output, error, renderer);
        }
        catch (InvalidDataException e)
        {
            error.WriteLine(e.Message);
            return Exit.Invalid;
        }
        finally
        {
            if (unpacked != null) Directory.Delete(unpacked, recursive: true);
        }
    }

    /// <summary>The *.json package files directly under root written out as folders in a temp folder, or null when there are none.</summary>
    private static string? UnpackPackages(string root, TextWriter error)
    {
        var packages = new List<(string File, JObject Json)>();
        foreach (var file in Directory.GetFiles(root, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            JToken parsed;
            try
            {
                parsed = Canonical.Parse(File.ReadAllText(file));
            }
            catch (Newtonsoft.Json.JsonException)
            {
                throw new InvalidDataException($"{Path.GetFileName(file)}: isn't JSON.");
            }
            if (parsed is JObject json && json["manifest"] is JObject) packages.Add((file, json));
        }
        if (packages.Count == 0) return null;
        var temp = Directory.CreateTempSubdirectory("bracecast-validate-").FullName;
        try
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (file, json) in packages)
            {
                var problems = Schemas.Errors("gallery-package", json);
                if (problems.Count > 0) throw new InvalidDataException($"{Path.GetFileName(file)}: {string.Join("; ", problems)}");
                // Two files for one template would land in one folder, the second hiding the first.
                if (!seen.Add((string?)json["manifest"]!["key"] ?? string.Empty)) throw new InvalidDataException($"{Path.GetFileName(file)}: another package file holds template '{json["manifest"]!["key"]}'. Keep one.");
                PackageFolder.Write(temp, json);
            }
            return temp;
        }
        catch
        {
            Directory.Delete(temp, recursive: true);
            throw;
        }
    }

    private static int Check(string root, List<string> dirs, string[] stockDirs, bool json, TextWriter output, TextWriter error, RendererCheck? renderer)
    {
        var extraStocks = stockDirs.Concat([Path.Combine(root, PackageFolder.StocksDir)]).Where(Directory.Exists).ToList();
        var report = new JArray();
        var total = 0;
        foreach (var dir in dirs)
        {
            var problems = Validator.Folder(dir, extraStocks);
            if (problems.Count == 0 && renderer != null)
            {
                try
                {
                    problems = renderer.Check(dir, extraStocks, error);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    error.WriteLine($"Couldn't reach the renderer: {e.Message}");
                    return Exit.Connection;
                }
            }
            total += problems.Count;
            var shown = Path.GetRelativePath(root, dir);
            if (shown == ".") shown = Path.GetFileName(root);
            if (json)
            {
                report.Add(new JObject
                {
                    ["path"] = shown.Replace('\\', '/'),
                    ["problems"] = new JArray(problems.Select(p => new JObject { ["file"] = p.File, ["message"] = p.Message }).ToArray()),
                });
            }
            else if (problems.Count == 0)
            {
                output.WriteLine($"{shown}: ok");
            }
            else
            {
                foreach (var p in problems) output.WriteLine($"{shown}/{p}");
            }
        }
        if (json) output.Write(Canonical.Write(new JObject { ["templates"] = report, ["problems"] = total }));
        else output.WriteLine($"{dirs.Count} template{(dirs.Count == 1 ? "" : "s")}, {total} problem{(total == 1 ? "" : "s")}.");
        return total == 0 ? Exit.Ok : Exit.Invalid;
    }
}
