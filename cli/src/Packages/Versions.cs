using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Packages;

/// <summary>The contract versions this build was made with (contracts/versions.json), and which a package may carry.</summary>
public static class Versions
{
    private static readonly Lazy<JObject> Current = new(() => (JObject)Embedded.Json("versions.json")["current"]!);

    public static string CurrentOf(string contract) =>
        (string?)Current.Value[contract] ?? throw new ArgumentException($"No contract named '{contract}'.", nameof(contract));

    /// <summary>The current major, or the one before it: a package from the previous release still reads.</summary>
    public static bool Accepts(string contract, string? schemaVersion)
    {
        var current = Major(CurrentOf(contract));
        var major = Major(schemaVersion);
        return major != null && (major == current || major == current - 1) && major >= 1;
    }

    private static int? Major(string? version)
    {
        var parts = (version ?? string.Empty).Split('.');
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? major
            : null;
    }
}

/// <summary>The contract files compiled into the tool.</summary>
internal static class Embedded
{
    public static string Text(string name)
    {
        using var stream = typeof(Embedded).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"No embedded resource '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static JObject Json(string name) => (JObject)Canonical.Parse(Text(name));
}
