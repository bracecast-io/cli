using System.Text;
using System.Text.RegularExpressions;
using Bracecast.Packaging;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Packages;

/// <summary>
/// A template package on disk (cli/CLAUDE.md): one folder per template, named by its key, holding manifest.json and the
/// files the manifest names, assets/ for images, and label-stocks/&lt;key&gt;.json beside the template folders (a template
/// folder shared on its own may carry its own label-stocks/). In transit the same package is one gallery-package JSON
/// (contracts/gallery-package.schema.json), which brc_Export returns and brc_Import takes: this class converts between
/// the two. Writing is deterministic: JSON files in the canonical shape, bodies with LF line endings, the folder rebuilt
/// from scratch so stale files go.
/// </summary>
public static class PackageFolder
{
    public const string StocksDir = "label-stocks";
    public const string ManifestFile = "manifest.json";

    /// <summary>The contract's relative path rule: no leading slash, no parent segments, a safe character set.</summary>
    public static readonly Regex SafePath = new(@"^(?!/)(?!.*\.\.)[A-Za-z0-9._/-]{1,200}\z", RegexOptions.CultureInvariant);

    private static readonly string[] FileFields = ["body", "subject", "layout", "query", "schema", "sampleData"];

    /// <summary>Writes the template's folder under root, from scratch, and its label stocks into root/label-stocks. Returns the folder.</summary>
    public static string Write(string root, JObject package)
    {
        var manifest = package["manifest"] as JObject ?? throw new InvalidDataException("The package has no manifest.");
        var key = (string?)manifest["key"] ?? throw new InvalidDataException("The package's manifest has no key.");
        if (!Regex.IsMatch(key, @"^[a-z0-9][a-z0-9-]{0,99}\z")) throw new InvalidDataException($"'{key}' isn't a template key.");
        if (key == StocksDir) throw new InvalidDataException($"'{key}' is reserved for the label stocks folder; rename the template.");
        var files = package["files"] as JObject ?? new JObject();
        var assets = package["assets"] as JObject ?? new JObject();
        foreach (var path in files.Properties().Select(p => p.Name).Concat(assets.Properties().Select(p => p.Name)))
        {
            if (!SafePath.IsMatch(path)) throw new InvalidDataException($"The package names a file path that isn't allowed: '{path}'.");
        }
        // Everything that could still fail is read now, so a bad package never leaves the old folder deleted and a new one half written.
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var asset in assets.Properties())
        {
            try
            {
                bytes[asset.Name] = Convert.FromBase64String((string?)asset.Value ?? string.Empty);
            }
            catch (FormatException)
            {
                throw new InvalidDataException($"The package's image {asset.Name} isn't Base64.");
            }
        }
        var stocks = new List<(string Key, JObject Stock)>();
        foreach (var stock in (package["labelStocks"] as JArray ?? new JArray()).OfType<JObject>())
        {
            var stockKey = (string?)stock["key"] ?? throw new InvalidDataException("A label stock in the package has no key.");
            if (!Regex.IsMatch(stockKey, @"^[a-z0-9][a-z0-9-]{0,99}\z")) throw new InvalidDataException($"'{stockKey}' isn't a label stock key.");
            stocks.Add((stockKey, stock));
        }

        var dir = Path.Combine(root, key);
        if (Directory.Exists(dir))
        {
            // Only a template folder (or an empty one) is rebuilt: a key like "docs" must never wipe someone's docs/.
            if (!File.Exists(Path.Combine(dir, ManifestFile)) && Directory.EnumerateFileSystemEntries(dir).Any())
            {
                throw new InvalidDataException($"{dir} exists and isn't a template folder (no manifest.json). Export elsewhere, or move it.");
            }
            Directory.Delete(dir, recursive: true);
        }
        Directory.CreateDirectory(dir);
        WriteText(Path.Combine(dir, ManifestFile), Canonical.Write(manifest));
        foreach (var file in files.Properties())
        {
            var text = (string?)file.Value ?? string.Empty;
            WriteText(Path.Combine(dir, file.Name), file.Name.EndsWith(".json", StringComparison.Ordinal) ? Canonical.Rewrite(text) : PackageHash.Lf(text));
        }
        foreach (var (name, data) in bytes)
        {
            var target = Path.Combine(dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, data);
        }
        var stocksDir = Path.Combine(root, StocksDir);
        foreach (var (stockKey, stock) in stocks)
        {
            Directory.CreateDirectory(stocksDir);
            WriteText(Path.Combine(stocksDir, stockKey + ".json"), Canonical.Write(stock));
        }
        return dir;
    }

    /// <summary>
    /// The folder as one package: the manifest as it is, the text of the files its versions name, its images as Base64,
    /// and the label stocks its versions name, looked up as &lt;key&gt;.json in the folder's own label-stocks/, then in each
    /// of stockDirs. A stock that isn't found is left out; validate and brc_Import say so.
    /// </summary>
    public static JObject Read(string dir, IEnumerable<string> stockDirs)
    {
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(Path.Combine(dir, ManifestFile), Encoding.UTF8));
        var files = new JObject();
        var stocks = new JArray();
        var seenStocks = new HashSet<string>(StringComparer.Ordinal);
        foreach (var version in (manifest["versions"] as JArray ?? new JArray()).OfType<JObject>())
        {
            foreach (var field in FileFields)
            {
                if (version[field] is not JValue { Type: JTokenType.String } path) continue;
                var relative = (string)path!;
                var full = Path.Combine(dir, relative);
                // JSON goes as compact JSON, the form Dataverse stores (layout.schema.json counts its size as stored).
                if (SafePath.IsMatch(relative) && File.Exists(full))
                {
                    var text = File.ReadAllText(full, Encoding.UTF8);
                    files[relative] = relative.EndsWith(".json", StringComparison.Ordinal) ? Canonical.Compact(text) : text;
                }
            }
            if ((string?)version["labelStock"] is string stockKey && seenStocks.Add(stockKey) && FindStock(dir, stockDirs, stockKey) is JObject stock)
            {
                stocks.Add(stock);
            }
        }
        var assets = new JObject();
        foreach (var asset in (manifest["assets"] as JArray ?? new JArray()).OfType<JObject>())
        {
            if ((string?)asset["file"] is not string relative) continue;
            var full = Path.Combine(dir, relative);
            if (SafePath.IsMatch(relative) && File.Exists(full)) assets[relative] = Convert.ToBase64String(File.ReadAllBytes(full));
        }
        var package = new JObject
        {
            ["schemaVersion"] = Versions.CurrentOf("gallery-package"),
            ["manifest"] = manifest,
            ["files"] = files,
        };
        if (assets.Count > 0) package["assets"] = assets;
        package["labelStocks"] = stocks;
        return package;
    }

    /// <summary>
    /// The label stock file for a key, if any: the template's own label-stocks/, then the one beside the template folder
    /// (where export writes them), then the given folders.
    /// </summary>
    public static string? StockFile(string dir, IEnumerable<string> stockDirs, string key)
    {
        if (!Regex.IsMatch(key, @"^[a-z0-9][a-z0-9-]{0,99}\z")) return null;
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dir));
        var near = parent == null ? [Path.Combine(dir, StocksDir)] : new[] { Path.Combine(dir, StocksDir), Path.Combine(parent, StocksDir) };
        foreach (var folder in near.Concat(stockDirs))
        {
            var file = Path.Combine(folder, key + ".json");
            if (File.Exists(file)) return file;
        }
        return null;
    }

    private static JObject? FindStock(string dir, IEnumerable<string> stockDirs, string key)
    {
        var file = StockFile(dir, stockDirs, key);
        if (file == null) return null;
        try
        {
            return Canonical.Parse(File.ReadAllText(file, Encoding.UTF8)) as JObject;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Every template folder under root (a folder with manifest.json; root itself counts), sorted by path.</summary>
    public static List<string> TemplateDirs(string root)
    {
        if (File.Exists(Path.Combine(root, ManifestFile))) return [root];
        return Directory.EnumerateFiles(root, ManifestFile, SearchOption.AllDirectories)
            .Select(f => Path.GetDirectoryName(f)!)
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToList();
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
