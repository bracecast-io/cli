using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;
using NJsonSchema;

namespace Bracecast.Cli.Packages;

/// <summary>The contracts a package must follow, validated with NJsonSchema from the schemas compiled in.</summary>
public static class Schemas
{
    private static readonly ConcurrentDictionary<string, JsonSchema> Loaded = new();

    public static JsonSchema Get(string name) => Loaded.GetOrAdd(name, Load);

    /// <summary>Validation errors as "path: kind", empty when the JSON follows the contract.</summary>
    public static List<string> Errors(string name, JToken json) =>
        Get(name).Validate(json).Select(e => $"{(string.IsNullOrEmpty(e.Path) ? "#" : e.Path)}: {e.Kind}").OrderBy(e => e, StringComparer.Ordinal).ToList();

    private static JsonSchema Load(string name)
    {
        // NJsonSchema resolves "definitions", not draft 2020-12's "$defs" (contracts/CLAUDE.md), so read them as the older keyword.
        var text = Embedded.Text($"schemas/{name}.schema.json").Replace("\"$defs\"", "\"definitions\"").Replace("#/$defs/", "#/definitions/");
        return JsonSchema.FromJsonAsync(text).GetAwaiter().GetResult();
    }
}
