using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Packages;

/// <summary>
/// The one JSON shape the CLI writes to disk, so Git diffs stay clean: keys sorted (ordinal) at every level, two-space
/// indentation, LF line endings, a trailing newline, non-ASCII kept. Reading keeps dates as strings, since Newtonsoft
/// would otherwise turn an ISO date into a DateTime and reformat it, and numbers as decimals, so a 19-digit money sample
/// isn't rounded to a double's 17 digits on its way to disk and back.
/// </summary>
public static class Canonical
{
    private static readonly JsonSerializerSettings ReadSettings = new() { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal };
    private static readonly JsonSerializerSettings DoubleSettings = new() { DateParseHandling = DateParseHandling.None };

    /// <summary>
    /// Numbers as decimals, which keep every digit of a money value; where a decimal can't hold one (1.5e40 is out of
    /// range, 1e-30 would become 0), the text is read with doubles instead, so no value is lost or refused.
    /// </summary>
    public static JToken Parse(string text)
    {
        var asDouble = JsonConvert.DeserializeObject<JToken>(text, DoubleSettings) ?? throw new JsonException("The text holds no JSON value.");
        try
        {
            var asDecimal = JsonConvert.DeserializeObject<JToken>(text, ReadSettings);
            return asDecimal != null && !Underflows(asDecimal, asDouble) ? asDecimal : asDouble;
        }
        catch (JsonReaderException)
        {
            return asDouble;
        }
    }

    /// <summary>Whether a number the doubles read as non-zero came out of the decimal read as zero.</summary>
    private static bool Underflows(JToken asDecimal, JToken asDouble) => (asDecimal, asDouble) switch
    {
        (JValue { Value: decimal d }, JValue { Value: double x }) => d == 0 && x != 0,
        (JContainer a, JContainer b) => a.Children().Zip(b.Children()).Any(p => Underflows(p.First, p.Second)),
        _ => false,
    };

    public static string Write(JToken token)
    {
        var sb = new StringBuilder();
        using (var sw = new StringWriter(sb) { NewLine = "\n" })
        using (var writer = new JsonTextWriter(sw) { Formatting = Formatting.Indented, Indentation = 2, IndentChar = ' ' })
        {
            Sorted(token).WriteTo(writer);
        }
        sb.Append('\n');
        return sb.ToString();
    }

    /// <summary>
    /// One line, keys sorted, numbers exactly as written: the content hash's canonical form (PackageHash.cs), and the form
    /// sent to Dataverse. Text that isn't strict JSON comes back as it is.
    /// </summary>
    public static string Compact(string text) => Packaging.PackageHash.CanonicalJson(text);

    /// <summary>
    /// A JSON file's text in the canonical shape, indented: keys sorted, numbers exactly as written (never reparsed, so
    /// nothing a runtime's number formatting does reaches the file or its hash). Text that isn't strict JSON comes back as it is.
    /// </summary>
    public static string Rewrite(string text) => Packaging.PackageHash.IndentedJson(text) is string indented ? indented + "\n" : text;

    private static JToken Sorted(JToken token)
    {
        switch (token)
        {
            case JObject o:
                var sorted = new JObject();
                foreach (var p in o.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)) sorted[p.Name] = Sorted(p.Value);
                return sorted;
            case JArray a:
                return new JArray(a.Select(Sorted).ToArray());
            default:
                return token;
        }
    }
}
