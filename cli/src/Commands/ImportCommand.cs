using System.CommandLine;
using Bracecast.Cli.Dataverse;
using Bracecast.Cli.Packages;
using Bracecast.Cli.Validate;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Commands;

/// <summary>
/// bracecast import: package folders into an environment, one brc_Import call per template: snippets, then layouts, then templates, each by key. Each folder
/// is validated offline first. Exit 0 when every template is created, unchanged or published as asked; 3 when one is
/// blocked or, with --publish, left as a draft; 1 with --strict at the first such template (later ones aren't sent).
/// A support bundle file (contracts/support-bundle) imports the same way, as drafts only: --publish and --update-shared
/// are refused, so a bundle can't change published documents or shared items.
/// </summary>
public static class ImportCommand
{
    public static Command Create()
    {
        var directory = new Argument<string>("directory") { Description = "A template folder, a folder of them, or a support bundle (.json)." };
        var templates = new Option<string[]>("--template") { Description = "Only these template keys.", AllowMultipleArgumentsPerToken = true };
        var stocks = new Option<string[]>("--label-stocks") { Description = "Folders holding label stocks as <key>.json, besides label-stocks/ next to each template.", AllowMultipleArgumentsPerToken = true };
        var dryRun = new Option<bool>("--dry-run") { Description = "Report what would change and write nothing." };
        var publish = new Option<bool>("--publish") { Description = "Publish each new draft through brc_Publish, with the package's effective dates." };
        var strict = new Option<bool>("--strict") { Description = "Stop at the first template that is blocked or left as a draft, and exit 1." };
        var updateShared = new Option<bool>("--update-shared") { Description = "Change existing label stocks and images that differ. They are live: published documents change too." };
        var json = new Option<bool>("--json") { Description = "Machine-readable output: the import-result of each template." };
        var command = new Command("import", "Import package folders into an environment.");
        command.Arguments.Add(directory);
        command.Options.Add(Online.Env);
        foreach (var o in new Option[] { templates, stocks, dryRun, publish, strict, updateShared, json, Online.Login }) command.Options.Add(o);
        command.SetAction(parse => Run(new Options(parse.GetValue(directory)!, parse.GetValue(Online.Env)!, parse.GetValue(templates) ?? [], parse.GetValue(stocks) ?? [],
            parse.GetValue(dryRun), parse.GetValue(publish), parse.GetValue(strict), parse.GetValue(updateShared), parse.GetValue(json), parse.GetValue(Online.Login)),
            parse.InvocationConfiguration.Output, parse.InvocationConfiguration.Error));
        return command;
    }

    public sealed record Options(string Directory, string Env, string[] Templates, string[] Stocks, bool DryRun, bool Publish, bool Strict, bool UpdateShared, bool Json, bool Login);

    public static int Run(Options o, TextWriter output, TextWriter error)
    {
        if (!Bundle.IsBundle(o.Directory)) return RunFolders(o, output, error);
        if (o.Publish || o.UpdateShared)
        {
            error.WriteLine("A support bundle imports as drafts only: leave out --publish and --update-shared.");
            return Exit.Invalid;
        }
        var temp = Directory.CreateTempSubdirectory("brc-bundle-").FullName;
        try
        {
            var problems = Bundle.Unpack(o.Directory, temp);
            foreach (var p in problems) error.WriteLine(p);
            return problems.Count > 0 ? Exit.Invalid : RunFolders(o with { Directory = temp }, output, error);
        }
        finally
        {
            // A folder held open (antivirus, the indexer) mustn't turn a finished import into a crash; it may hold picked records, so say where.
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                error.WriteLine($"Couldn't remove the bundle's temporary folder {temp}: {e.Message} Delete it yourself.");
            }
        }
    }

    private static int RunFolders(Options o, TextWriter output, TextWriter error) => Online.Guard(error, () =>
    {
        if (!Directory.Exists(o.Directory))
        {
            error.WriteLine($"No such folder: {o.Directory}");
            return Exit.Invalid;
        }
        if (Online.ParseEnv(o.Env, error) is not Uri uri) return Exit.Invalid;
        var root = Path.GetFullPath(o.Directory);
        var stockDirs = o.Stocks.Concat([Path.Combine(root, PackageFolder.StocksDir)]).Where(Directory.Exists).ToList();
        var folders = new List<(string Key, int Rank, string Dir)>();
        var renders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var dir in PackageFolder.TemplateDirs(root))
        {
            var problems = Validator.Folder(dir, stockDirs);
            if (problems.Count > 0)
            {
                foreach (var p in problems) error.WriteLine($"{Path.GetRelativePath(root, dir)}/{p}");
                error.WriteLine("Nothing was imported: fix these first (bracecast validate shows the same).");
                return Exit.Invalid;
            }
            var manifest = Canonical.Parse(File.ReadAllText(Path.Combine(dir, PackageFolder.ManifestFile)));
            var key = (string)manifest["key"]!;
            if (o.Templates.Length == 0 || o.Templates.Contains(key, StringComparer.Ordinal)) folders.Add((key, Rank((string?)manifest["role"]), dir));
            renders[key] = RendersOf(dir, manifest);
        }
        var duplicate = folders.GroupBy(f => f.Key).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
        {
            error.WriteLine($"Two folders hold template '{duplicate.Key}'. Keep one.");
            return Exit.Invalid;
        }
        var unknown = o.Templates.Except(folders.Select(f => f.Key), StringComparer.Ordinal).ToList();
        if (folders.Count > 0 && unknown.Count > 0)
        {
            error.WriteLine($"No folder holds template{(unknown.Count == 1 ? "" : "s")} {string.Join(", ", unknown)}. Nothing was imported.");
            return Exit.Invalid;
        }
        if (folders.Count == 0)
        {
            error.WriteLine(o.Templates.Length > 0 ? "None of the --template keys is among the folders." : $"No template folders (manifest.json) under {o.Directory}.");
            return Exit.Invalid;
        }

        var client = Online.Connect(uri, o.Login);
        var results = new JArray();
        var partial = false;
        try
        {
            foreach (var (key, _, dir) in ImportOrder(folders, f => f.Key, f => f.Rank, f => renders.TryGetValue(f.Key, out var r) ? r : []))
            {
                JObject result;
                try
                {
                    result = client.ImportAsync(PackageFolder.Read(dir, stockDirs), o.DryRun, o.Publish, o.UpdateShared, default).GetAwaiter().GetResult();
                }
                catch (DataverseException e)
                {
                    // A refusal that ended the call (a renderer validation error inside --publish rolls everything back).
                    result = new JObject
                    {
                        ["key"] = key,
                        ["dryRun"] = o.DryRun,
                        ["items"] = new JArray(new JObject { ["kind"] = "template", ["key"] = key, ["action"] = "blocked", ["reasons"] = new JArray(e.Message + (o.Publish ? " Nothing was written; import without --publish to keep the draft." : string.Empty)) }),
                    };
                }
                results.Add(result);
                var incomplete = Incomplete(result);
                partial |= incomplete;
                if (!o.Json) Print(output, result);
                if (incomplete && o.Strict)
                {
                    if (!o.Json) error.WriteLine($"Stopped at '{key}' (--strict).");
                    Summary(output, results, o);
                    return Exit.Invalid;
                }
            }
        }
        catch (Exception e) when (o.Json && e is HttpRequestException or TaskCanceledException)
        {
            // Templates already imported stay imported: --json still says which, before Guard reports the failure (exit 2).
            Summary(output, results, o);
            throw;
        }
        Summary(output, results, o);
        return partial ? Exit.Partial : Exit.Ok;
    });

    /// <summary>
    /// Import order: snippets, then layouts (which may render snippets), then templates, since brc_Import refuses a version
    /// whose uses aren't in the environment yet. A used key that isn't in the input is left to that refusal.
    /// </summary>
    internal static int Rank(string? role) => role switch { "snippet" => 0, "layout" => 1, _ => 2 };

    /// <summary>
    /// The import order: by rank, then key, with each package after the packages of the same or a lower rank it renders
    /// (a snippet that renders another goes after it). A cycle is left in key order, for brc_Import to refuse.
    /// </summary>
    internal static List<T> ImportOrder<T>(IEnumerable<T> items, Func<T, string> key, Func<T, int> rank, Func<T, IEnumerable<string>> renders)
    {
        var sorted = items.OrderBy(rank).ThenBy(key, StringComparer.Ordinal).ToList();
        var byKey = sorted.ToDictionary(key, StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var order = new List<T>();
        void Visit(T item)
        {
            var k = key(item);
            if (done.Contains(k) || !visiting.Add(k)) return;
            foreach (var r in renders(item).OrderBy(x => x, StringComparer.Ordinal))
            {
                if (byKey.TryGetValue(r, out var dep) && rank(dep) <= rank(item)) Visit(dep);
            }
            visiting.Remove(k);
            done.Add(k);
            order.Add(item);
        }
        foreach (var item in sorted) Visit(item);
        return order;
    }

    /// <summary>The snippet keys a package's versions render, from their bodies.</summary>
    internal static List<string> RendersOf(string dir, JToken manifest) =>
        (manifest["versions"] as JArray ?? [])
            .Select(v => (string?)v["body"])
            .Where(b => b != null && File.Exists(Path.Combine(dir, b)))
            .SelectMany(b => Validator.RenderedKeys(File.ReadAllText(Path.Combine(dir, b!))))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Blocked anywhere, or a draft left unpublished although --publish was asked (its version item carries reasons).</summary>
    public static bool Incomplete(JObject result) =>
        (result["items"] as JArray ?? []).Any(i => (string?)i["action"] == "blocked" || ((string?)i["kind"] == "version" && (i["reasons"] as JArray)?.Count > 0));

    private static void Print(TextWriter output, JObject result)
    {
        foreach (var item in (result["items"] as JArray ?? []).OfType<JObject>())
        {
            var version = item["version"] is JValue v ? $" v{v}" : string.Empty;
            output.WriteLine($"{result["key"]}: {item["kind"]} {item["key"]}{version} {item["action"]}");
            foreach (var reason in (item["reasons"] as JArray ?? []).Select(r => (string?)r)) output.WriteLine($"    {reason}");
        }
    }

    private static void Summary(TextWriter output, JArray results, Options o)
    {
        if (o.Json)
        {
            output.Write(Canonical.Write(new JObject { ["dryRun"] = o.DryRun, ["results"] = results }));
            return;
        }
        var blocked = results.Count(r => Incomplete((JObject)r));
        output.WriteLine($"{results.Count} template{(results.Count == 1 ? "" : "s")}{(o.DryRun ? " checked (dry run, nothing written)" : " imported")}, {blocked} blocked or left as a draft.");
    }
}
