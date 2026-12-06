using System.CommandLine;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Commands;

/// <summary>
/// bracecast diff: package folders against what an environment would export, file by file, by content: JSON formatting,
/// line endings and version numbers (which every environment assigns itself) don't count, and only what a package holds
/// (manifest, the files it names, images, label stocks) is compared, so a repo's own files (.git, README) aren't differences. Exit 0 when they match, 1
/// when anything differs, as git diff --exit-code does; 2 when the comparison can't be made (a missing folder, an environment that
/// can't be read in full). Draft folders compare as v*/, since draft numbers differ between environments. For a line-by-line view,
/// export and let Git show it.
/// </summary>
public static class DiffCommand
{
    public static Command Create()
    {
        var directory = new Argument<string>("directory") { Description = "A folder of template folders, as export writes it." };
        var stocks = new Option<string[]>("--label-stocks") { Description = "Folders holding label stocks as <key>.json, besides label-stocks/ next to each template, as import takes them.", AllowMultipleArgumentsPerToken = true };
        var drafts = new Option<bool>("--drafts") { Description = "Compare with the environment's newest drafts too, as export --drafts writes them." };
        var json = new Option<bool>("--json") { Description = "Machine-readable output: {\"changed\", \"onlyInPackage\", \"onlyInEnvironment\"} file lists." };
        var command = new Command("diff", "Compare package folders with an environment.");
        command.Arguments.Add(directory);
        command.Options.Add(Online.Env);
        command.Options.Add(drafts);
        command.Options.Add(stocks);
        command.Options.Add(json);
        command.Options.Add(Online.Login);
        command.SetAction(parse => Run(parse.GetValue(directory)!, parse.GetValue(Online.Env)!, parse.GetValue(drafts), parse.GetValue(json), parse.GetValue(Online.Login), parse.GetValue(stocks) ?? [],
            parse.InvocationConfiguration.Output, parse.InvocationConfiguration.Error));
        return command;
    }

    public static int Run(string directory, string env, bool drafts, bool json, bool login, string[] stockDirs, TextWriter output, TextWriter error)
    {
        // Exit 1 means "differs", so anything that stops the comparison is 2, never 1.
        if (!Directory.Exists(directory))
        {
            error.WriteLine($"No such folder: {directory}");
            return Exit.Connection;
        }
        var temp = Directory.CreateTempSubdirectory("bracecast-diff-").FullName;
        try
        {
            var exported = ExportCommand.Run(env, temp, [], drafts, login, TextWriter.Null, error);
            if (exported != Exit.Ok) return Exit.Connection; // an environment that couldn't be read in full can't be compared
            Dictionary<string, byte[]> ours;
            try
            {
                ours = Files(Path.GetFullPath(directory), stockDirs);
            }
            catch (Exception e) when (e is InvalidDataException or Newtonsoft.Json.JsonException or InvalidCastException or InvalidOperationException or IOException)
            {
                error.WriteLine($"The package folders can't be read for comparison: {e.Message} Run bracecast validate on them.");
                return Exit.Connection;
            }
            var theirs = Files(temp, []);
            var changed = ours.Keys.Intersect(theirs.Keys).Where(k => !ours[k].AsSpan().SequenceEqual(theirs[k])).OrderBy(k => k, StringComparer.Ordinal).ToList();
            var onlyOurs = ours.Keys.Except(theirs.Keys).OrderBy(k => k, StringComparer.Ordinal).ToList();
            var onlyTheirs = theirs.Keys.Except(ours.Keys).OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (json)
            {
                output.Write(Canonical.Write(new JObject
                {
                    ["changed"] = new JArray(changed.ToArray<object>()),
                    ["onlyInPackage"] = new JArray(onlyOurs.ToArray<object>()),
                    ["onlyInEnvironment"] = new JArray(onlyTheirs.ToArray<object>()),
                }));
            }
            else
            {
                foreach (var f in changed) output.WriteLine($"changed            {f}");
                foreach (var f in onlyOurs) output.WriteLine($"only in package    {f}");
                foreach (var f in onlyTheirs) output.WriteLine($"only in {new Uri(env.TrimEnd('/') + "/").Host}  {f}");
                output.WriteLine(changed.Count + onlyOurs.Count + onlyTheirs.Count == 0 ? "No differences." : $"{changed.Count} changed, {onlyOurs.Count} only in the package, {onlyTheirs.Count} only in the environment.");
            }
            return changed.Count + onlyOurs.Count + onlyTheirs.Count == 0 ? Exit.Ok : Exit.Invalid;
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static readonly string[] TextExtensions = [".typ", ".liquid", ".md", ".txt"];

    /// <summary>A draft's folder, v&lt;n&gt;/: its number is the environment's own, so it's compared as v*/.</summary>
    private static readonly System.Text.RegularExpressions.Regex DraftFolder = new(@"^v\d+/", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly string[] FileFields = ["body", "subject", "layout", "query", "schema", "sampleData"];

    /// <summary>
    /// What each template's package holds, and nothing else, keyed as &lt;template key&gt;/&lt;path in its folder&gt; (label stocks as
    /// label-stocks/&lt;key&gt;.json), wherever the folders sit under root: its manifest, the files its versions name, its images
    /// and the label stocks it uses. Stray files (.DS_Store, a README, .git) are never part of a package, so never a difference.
    /// </summary>
    private static Dictionary<string, byte[]> Files(string root, string[] stockDirs)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var dir in PackageFolder.TemplateDirs(root))
        {
            var manifestPath = Path.Combine(dir, PackageFolder.ManifestFile);
            var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
            var key = (string?)manifest["key"] ?? Path.GetFileName(dir);
            void Add(string name, string file)
            {
                if (!files.TryAdd(name, Comparable(file))) throw new InvalidDataException($"Two folders hold {name}. Keep one.");
            }
            Add(key + "/" + PackageFolder.ManifestFile, manifestPath);
            var named = new SortedSet<string>(StringComparer.Ordinal);
            // A bound template's schema isn't authored: each environment regenerates it from the query and its own
            // metadata, and the content hash leaves it out for the same reason.
            var bound = (string?)manifest["binding"]?["mode"] == "bound";
            foreach (var version in (manifest["versions"] as JArray ?? []).OfType<JObject>())
            {
                foreach (var field in FileFields) if (!(bound && field == "schema") && (string?)version[field] is string path) named.Add(path);
                if ((string?)version["labelStock"] is string stockKey && PackageFolder.StockFile(dir, [.. stockDirs, Path.Combine(root, PackageFolder.StocksDir)], stockKey) is string stockFile)
                {
                    // The same stock carried by several templates is one shared stock: equal copies are one entry.
                    var stockName = $"{PackageFolder.StocksDir}/{stockKey}.json";
                    var bytes = Comparable(stockFile);
                    if (files.TryGetValue(stockName, out var seen) && !seen.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException($"Two different copies of {stockName}. Keep one.");
                    files[stockName] = bytes;
                }
            }
            foreach (var asset in (manifest["assets"] as JArray ?? []).OfType<JObject>()) if ((string?)asset["file"] is string path) named.Add(path);
            foreach (var path in named.Where(p => PackageFolder.SafePath.IsMatch(p)))
            {
                var file = Path.Combine(dir, path);
                if (File.Exists(file)) Add(key + "/" + DraftFolder.Replace(path, "v*/"), file);
            }
        }
        return files;
    }

    private static byte[] Comparable(string file)
    {
        if (file.EndsWith(".json", StringComparison.Ordinal))
        {
            var text = File.ReadAllText(file);
            if (Path.GetFileName(file) == PackageFolder.ManifestFile)
            {
                try
                {
                    var manifest = (JObject)Canonical.Parse(text);
                    foreach (var v in (manifest["versions"] as JArray ?? []).OfType<JObject>())
                    {
                        v.Remove("version");
                        foreach (var p in v.Properties().Where(p => p.Value.Type == JTokenType.String).ToList()) p.Value = DraftFolder.Replace((string)p.Value!, "v*/");
                    }
                    return System.Text.Encoding.UTF8.GetBytes(Canonical.Write(manifest));
                }
                catch (Exception e) when (e is Newtonsoft.Json.JsonException or InvalidCastException)
                {
                    return System.Text.Encoding.UTF8.GetBytes(text);
                }
            }
            return System.Text.Encoding.UTF8.GetBytes(Canonical.Rewrite(text));
        }
        return TextExtensions.Any(x => file.EndsWith(x, StringComparison.Ordinal))
            ? System.Text.Encoding.UTF8.GetBytes(Packaging.PackageHash.Lf(File.ReadAllText(file)))
            : File.ReadAllBytes(file);
    }
}
