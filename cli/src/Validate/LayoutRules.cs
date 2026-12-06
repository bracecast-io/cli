using System.Text.RegularExpressions;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Validate;

/// <summary>
/// The layout contract's rules NJsonSchema doesn't apply (contracts/CLAUDE.md: generators ignore if/then and
/// propertyNames, so consumers check them): a block's required properties by kind, read from the schema's own
/// $defs/block/allOf so a new rule there is checked without a code change, and the translation and who-label keys.
/// </summary>
public static class LayoutRules
{
    private static readonly Lazy<List<(HashSet<string> Kinds, string[] Required)>> Rules = new(Load);
    private static readonly Regex Language = new("^[a-z]{2,3}\\z", RegexOptions.CultureInvariant);

    public static List<string> Check(JObject layout)
    {
        var problems = new List<string>();
        foreach (var block in layout.Descendants().OfType<JObject>().Where(o => o["kind"] is JValue { Type: JTokenType.String } && o["id"] != null))
        {
            var kind = (string)block["kind"]!;
            foreach (var (kinds, required) in Rules.Value)
            {
                if (!kinds.Contains(kind)) continue;
                foreach (var name in required.Where(r => block[r] == null)) problems.Add($"Block '{block["id"]}' ({kind}) needs '{name}'.");
            }
            if (block["whoLabels"] is JObject labels)
            {
                foreach (var p in labels.Properties().Where(p => p.Name.Length > 100)) problems.Add($"Block '{block["id"]}': a who label's value is longer than 100 characters.");
            }
        }
        if (layout["translations"] is JObject translations)
        {
            foreach (var language in translations.Properties())
            {
                if (!Language.IsMatch(language.Name)) problems.Add($"Translations key '{language.Name}' isn't a language code (2 or 3 lowercase letters).");
                if (language.Value is JObject strings)
                {
                    foreach (var p in strings.Properties().Where(p => p.Name.Length is 0 or > 2000)) problems.Add($"Translations '{language.Name}': a source text is empty or longer than 2000 characters.");
                }
            }
        }
        return problems;
    }

    private static List<(HashSet<string>, string[])> Load()
    {
        var schema = Embedded.Json("schemas/layout.schema.json");
        var rules = new List<(HashSet<string>, string[])>();
        foreach (var rule in (schema["$defs"]?["block"]?["allOf"] as JArray ?? []).OfType<JObject>())
        {
            var kind = rule["if"]?["properties"]?["kind"];
            var kinds = kind?["const"] is JValue one ? [(string)one!] : (kind?["enum"] as JArray ?? []).Select(k => (string)k!).ToArray();
            var required = (rule["then"]?["required"] as JArray ?? []).Select(r => (string)r!).ToArray();
            if (kinds.Length > 0 && required.Length > 0) rules.Add((new HashSet<string>(kinds, StringComparer.Ordinal), required));
        }
        return rules;
    }
}
