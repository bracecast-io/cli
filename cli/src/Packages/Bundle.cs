using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Packages;

/// <summary>
/// A support bundle (contracts/support-bundle 1.0) as package folders: each package written as export writes it, with the
/// bundle's data for that template as every version's sample data (and the content hash recomputed to match), so the
/// template renders in a sandbox with no customer data unless the user picked records. Import takes them as drafts only.
/// </summary>
public static class Bundle
{
    public const string Kind = "bracecast-support-bundle";

    /// <summary>Whether a path given to import is a bundle file rather than a folder.</summary>
    public static bool IsBundle(string path) => File.Exists(path) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes the bundle's packages as folders under root. Returns the problems; nothing is written when there are any.</summary>
    public static List<string> Unpack(string file, string root)
    {
        JObject bundle;
        try
        {
            bundle = Canonical.Parse(File.ReadAllText(file)) as JObject ?? throw new InvalidDataException();
        }
        catch (Exception e) when (e is Newtonsoft.Json.JsonException or InvalidDataException)
        {
            return [$"{file} isn't JSON."];
        }
        if ((string?)bundle["kind"] != Kind) return [$"{file} isn't a support bundle (kind {Kind})."];
        if (!Versions.Accepts("support-bundle", (string?)bundle["schemaVersion"]))
        {
            return [$"Support bundle version {bundle["schemaVersion"]} isn't supported; this CLI reads {Versions.CurrentOf("support-bundle")}. Update bracecast."];
        }
        var problems = Schemas.Errors("support-bundle", bundle).Select(e => $"bundle: {e}").ToList();
        var packages = (bundle["packages"] as JArray ?? []).OfType<JObject>().ToList();
        foreach (var package in packages)
        {
            problems.AddRange(Schemas.Errors("gallery-package", package).Select(e => $"{package["manifest"]?["key"]}: {e}"));
        }
        if (problems.Count > 0) return problems;

        var data = bundle["data"] as JObject ?? new JObject();
        foreach (var package in packages)
        {
            var manifest = (JObject)package["manifest"]!;
            if (data[(string?)manifest["key"] ?? string.Empty]?["json"] is not JObject json) continue;
            var files = (JObject)package["files"]!;
            var bound = (string?)manifest["binding"]?["mode"] == "bound";
            foreach (var version in (manifest["versions"] as JArray ?? []).OfType<JObject>())
            {
                if ((string?)version["sampleData"] is not string path) continue;
                files[path] = Canonical.Write(json);
                version["contentHash"] = Packaging.PackageHash.ContentHash(version, p => (string?)files[p], bound);
            }
        }
        try
        {
            foreach (var package in packages) PackageFolder.Write(root, package);
        }
        catch (InvalidDataException e)
        {
            return [e.Message];
        }
        return [];
    }
}
