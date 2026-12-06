using System.Text;
using System.Text.RegularExpressions;
using Bracecast.Cli.Packages;
using Bracecast.Packaging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Validate;

/// <summary>One thing wrong with a package: the file it's in (relative to the template folder; empty for the folder itself) and why.</summary>
public sealed record Problem(string File, string Message)
{
    public override string ToString() => File.Length == 0 ? Message : $"{File}: {Message}";
}

/// <summary>
/// Offline checks of a template package on disk: the manifest against its contract and version, every file it names
/// present and safe, the layout against its contract (its bodyHash may trail the body: the editor's record of a Code edit),
/// the query, schema and sample data readable, the label stock resolvable and valid, images matching their sha256, and
/// contentHash matching the files. Compiling through the renderer is a separate, online step.
/// </summary>
public static class Validator
{
    private static readonly string[] FileFields = ["body", "subject", "layout", "query", "schema", "sampleData"];

    // As the plug-ins' Snippets.Keys reads a body: {% render 'key' %}, render lines inside {% liquid %}, Liquid comments skipped.
    private static readonly Regex RenderTag = new(@"\{%-?\s*render\s+(['""])([^'""\r\n]*)\1", RegexOptions.Compiled);
    private static readonly Regex LiquidTag = new(@"\{%-?\s*liquid\b([\s\S]*?)-?%\}", RegexOptions.Compiled);
    private static readonly Regex RenderLine = new(@"^[ \t]*render\s+(['""])([^'""\r\n]*)\1", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex Comments = new(@"\{%-?\s*comment\s*-?%\}[\s\S]*?\{%-?\s*endcomment\s*-?%\}|\{%-?\s*#[\s\S]*?%\}", RegexOptions.Compiled);
    internal static readonly Regex KeyPattern = new(@"^[a-z0-9][a-z0-9-]{0,99}\z", RegexOptions.CultureInvariant);

    /// <summary>The snippet keys a body renders, outside Liquid comments, once each in order (bad keys included).</summary>
    public static List<string> RenderedKeys(string? body)
    {
        var source = Comments.Replace(body ?? string.Empty, string.Empty);
        return RenderTag.Matches(source)
            .Concat(LiquidTag.Matches(source).SelectMany(t => RenderLine.Matches(t.Groups[1].Value)))
            .Select(m => m.Groups[2].Value).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The manifest alone: contract, version, and the rules the schema can't express (if/then).</summary>
    public static List<Problem> Manifest(JObject manifest)
    {
        var problems = Schemas.Errors("template-package", manifest).Select(e => new Problem(PackageFolder.ManifestFile, e)).ToList();
        if (problems.Count > 0) return problems; // the rules below read fields the contract guarantees
        if (!Versions.Accepts("template-package", (string?)manifest["schemaVersion"]))
        {
            problems.Add(new Problem(PackageFolder.ManifestFile, $"schemaVersion '{manifest["schemaVersion"]}' isn't one this tool reads (current {Versions.CurrentOf("template-package")})."));
        }
        var binding = manifest["binding"] as JObject;
        if ((string?)binding?["mode"] == "bound" && string.IsNullOrEmpty((string?)binding?["table"]))
        {
            problems.Add(new Problem(PackageFolder.ManifestFile, "binding.table is required when binding.mode is bound."));
        }
        var email = (string?)manifest["outputType"] == "email";
        var role = (string?)manifest["role"] ?? "template";
        if (role != "template" && (!email || (string?)binding?["mode"] == "bound"))
        {
            problems.Add(new Problem(PackageFolder.ManifestFile, $"A {role} is an unbound email: set outputType to email and binding.mode to unbound."));
        }
        var versions = (manifest["versions"] as JArray ?? new JArray()).OfType<JObject>().ToList();
        for (var i = 0; i < versions.Count; i++)
        {
            var v = versions[i];
            var frame = (string?)v["frame"];
            if (!email && (frame != null || v["uses"] != null))
            {
                problems.Add(new Problem(PackageFolder.ManifestFile, $"versions[{i}] has frame or uses, which only an email can have."));
            }
            else if (frame != null && role != "template")
            {
                problems.Add(new Problem(PackageFolder.ManifestFile, $"versions[{i}].frame: a {role} can't go into a layout; only an email template can."));
            }
            else if (frame != null && (v["uses"] as JArray)?.Any(u => (string?)u == frame) != true)
            {
                problems.Add(new Problem(PackageFolder.ManifestFile, $"versions[{i}].uses must list its frame '{frame}'."));
            }
            if ((string?)v["batchLayout"] == "labelSheet" && string.IsNullOrEmpty((string?)v["labelStock"]))
            {
                problems.Add(new Problem(PackageFolder.ManifestFile, $"versions[{i}].labelStock is required for a label sheet."));
            }
            if ((string?)binding?["mode"] == "bound" && string.IsNullOrEmpty((string?)v["query"]))
            {
                problems.Add(new Problem(PackageFolder.ManifestFile, $"versions[{i}].query is required for a bound template."));
            }
            if (i > 0 && (int?)v["version"] <= (int?)versions[i - 1]["version"])
            {
                problems.Add(new Problem(PackageFolder.ManifestFile, $"versions[{i}] isn't newer than versions[{i - 1}]: versions go oldest first."));
            }
        }
        return problems;
    }

    /// <summary>A template folder and everything it names. A file of an unexpected shape is a problem, never a crash.</summary>
    public static List<Problem> Folder(string dir, IReadOnlyList<string> stockDirs)
    {
        try
        {
            return FolderChecked(dir, stockDirs);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or InvalidCastException or OverflowException)
        {
            return [new Problem(string.Empty, $"A file doesn't have the shape the contracts describe ({e.Message}). Run validate on it alone, or export it again.")];
        }
    }

    private static List<Problem> FolderChecked(string dir, IReadOnlyList<string> stockDirs)
    {
        var problems = new List<Problem>();
        var manifestPath = Path.Combine(dir, PackageFolder.ManifestFile);
        if (!File.Exists(manifestPath)) return [new Problem(string.Empty, "No manifest.json.")];
        JObject manifest;
        try
        {
            manifest = Canonical.Parse(File.ReadAllText(manifestPath, Encoding.UTF8)) as JObject ?? throw new JsonException("not an object");
        }
        catch (JsonException e)
        {
            return [new Problem(PackageFolder.ManifestFile, $"Not valid JSON: {e.Message}")];
        }
        problems.AddRange(Manifest(manifest));
        if (problems.Count > 0) return problems; // the rest reads fields the contract guarantees

        var bound = (string?)manifest["binding"]?["mode"] == "bound";
        var email = (string?)manifest["outputType"] == "email";
        var template = ((string?)manifest["role"] ?? "template") == "template";
        foreach (var version in (manifest["versions"] as JArray)!.OfType<JObject>())
        {
            var n = (int?)version["version"] ?? 0;
            string? Text(string field)
            {
                if ((string?)version[field] is not string relative) return null;
                if (!PackageFolder.SafePath.IsMatch(relative))
                {
                    problems.Add(new Problem(PackageFolder.ManifestFile, $"versions v{n}.{field} names a path that isn't allowed: '{relative}'."));
                    return null;
                }
                var full = Path.Combine(dir, relative);
                if (!File.Exists(full))
                {
                    problems.Add(new Problem(relative, $"Named by version {n} as its {field}, but missing."));
                    return null;
                }
                return File.ReadAllText(full, Encoding.UTF8);
            }

            var texts = FileFields.ToDictionary(f => f, Text, StringComparer.Ordinal);
            var body = texts["body"];
            if (body != null && body.Trim().Length == 0) problems.Add(new Problem((string)version["body"]!, "The body is empty."));
            CheckJson(problems, version, "query", texts["query"], "query-definition");
            CheckJson(problems, version, "schema", texts["schema"], null);
            CheckJson(problems, version, "sampleData", texts["sampleData"], null);
            var layoutText = texts["layout"];
            // A bodyHash that trails the body is the editor's record of a Code edit, which it offers to keep or undo: not a problem.
            var beforeLayout = problems.Count;
            if (layoutText != null && CheckJson(problems, version, "layout", layoutText, "layout") is JObject layout && problems.Count == beforeLayout)
            {
                problems.AddRange(LayoutRules.Check(layout).Select(m => new Problem((string)version["layout"]!, m)));
            }
            // A snippet or layout has no subject of its own: the email that uses it does.
            if (email && template && texts["subject"] == null && version["subject"] == null) problems.Add(new Problem(PackageFolder.ManifestFile, $"Version {n} of an email template names no subject file."));
            if (email && body != null)
            {
                var rendered = RenderedKeys(body);
                foreach (var bad in rendered.Where(k => !KeyPattern.IsMatch(k)))
                {
                    problems.Add(new Problem((string)version["body"]!, $"It renders '{bad}', which isn't a snippet key: lower-case letters, digits and dashes, such as brand-footer."));
                }
                var expected = rendered.Where(k => KeyPattern.IsMatch(k)).Append((string?)version["frame"]).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
                var listed = (version["uses"] as JArray ?? []).Select(u => (string)u!).ToList();
                if (!expected.SequenceEqual(listed, StringComparer.Ordinal))
                {
                    static string List(List<string> keys) => keys.Count == 0 ? "none" : string.Join(", ", keys);
                    problems.Add(new Problem(PackageFolder.ManifestFile, $"Version {n}'s uses is {List(listed)}, but its body and frame use {List(expected)} (sorted). Export the template again, or correct uses."));
                }
            }

            if ((string?)version["labelStock"] is string stockKey)
            {
                var stockFile = PackageFolder.StockFile(dir, stockDirs, stockKey);
                if (stockFile == null)
                {
                    problems.Add(new Problem(PackageFolder.ManifestFile, $"Version {n} names label stock '{stockKey}', but no {PackageFolder.StocksDir}/{stockKey}.json was found beside the template or in --label-stocks."));
                }
                else
                {
                    try
                    {
                        var stock = Canonical.Parse(File.ReadAllText(stockFile, Encoding.UTF8));
                        var stockName = $"{PackageFolder.StocksDir}/{stockKey}.json";
                        var stockErrors = Schemas.Errors("label-stock", stock);
                        problems.AddRange(stockErrors.Select(e => new Problem(stockName, e)));
                        if (stockErrors.Count == 0 && (string?)((JObject)stock)["key"] != stockKey) problems.Add(new Problem(stockName, $"Its key is '{stock["key"]}', not '{stockKey}'."));
                    }
                    catch (JsonException e)
                    {
                        problems.Add(new Problem($"{PackageFolder.StocksDir}/{stockKey}.json", $"Not valid JSON: {e.Message}"));
                    }
                }
            }

            if ((string?)version["contentHash"] is string declared)
            {
                var computed = PackageHash.ContentHash(version, path => File.Exists(Path.Combine(dir, path)) ? File.ReadAllText(Path.Combine(dir, path), Encoding.UTF8) : null, bound);
                if (declared != computed) problems.Add(new Problem(PackageFolder.ManifestFile, $"Version {n}'s contentHash doesn't match its files. Export the template again, or remove the hash to let the next import compare content."));
            }
        }

        foreach (var asset in (manifest["assets"] as JArray ?? new JArray()).OfType<JObject>())
        {
            var relative = (string?)asset["file"] ?? string.Empty;
            if (!PackageFolder.SafePath.IsMatch(relative)) continue; // the schema reported it
            var full = Path.Combine(dir, relative);
            if (!File.Exists(full))
            {
                problems.Add(new Problem(relative, $"Named as image '{asset["key"]}', but missing."));
                continue;
            }
            if ((string?)asset["sha256"] is string sha && sha != PackageHash.Sha256(File.ReadAllBytes(full)))
            {
                problems.Add(new Problem(relative, "Its sha256 doesn't match the file."));
            }
        }
        return problems;
    }

    /// <summary>Parses a JSON file a version names and, given a contract, validates it; the parsed JSON or null.</summary>
    private static JToken? CheckJson(List<Problem> problems, JObject version, string field, string? text, string? contract)
    {
        // An empty file is a column left empty (a version with no sample data yet): export writes it so, and the hash reads it as empty.
        if (text == null || text.Trim().Length == 0) return null;
        var file = (string)version[field]!;
        try
        {
            // Dataverse, the editor and the content hash read strict JSON only: comments, trailing commas or single quotes would break them.
            if (PackageHash.IndentedJson(text) == null)
            {
                problems.Add(new Problem(file, "Not strict JSON (a comment, a trailing comma, single quotes or NaN?)."));
                return null;
            }
            var json = Canonical.Parse(text);
            if (contract != null) problems.AddRange(Schemas.Errors(contract, json).Select(e => new Problem(file, e)));
            return json;
        }
        catch (JsonException e)
        {
            problems.Add(new Problem(file, $"Not valid JSON: {e.Message}"));
            return null;
        }
    }
}
