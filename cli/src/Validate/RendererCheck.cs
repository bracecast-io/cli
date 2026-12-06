using System.Net.Http.Headers;
using System.Text;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Validate;

/// <summary>
/// Compiles a template folder's newest version through the renderer's /validate (contracts/validate-request): lint and
/// compile against its sample data, nothing rendered or billed. The renderer checks the API key against the environment's
/// org ID, so both come from the environment: BRC_RENDERER_KEY and BRC_ORG_ID, never arguments.
/// </summary>
public sealed class RendererCheck(HttpClient http, Uri renderer, string key, Guid orgId)
{
    public static RendererCheck? FromEnvironment(string? url, TextWriter error, Func<string, string?>? env = null)
    {
        if (string.IsNullOrEmpty(url)) return null;
        env ??= Environment.GetEnvironmentVariable;
        var key = env("BRC_RENDERER_KEY");
        if (!Uri.TryCreate(url.EndsWith('/') ? url : url + "/", UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            error.WriteLine($"--renderer-url must be an https URL; got '{url}'.");
            throw new ArgumentException("renderer url");
        }
        if (string.IsNullOrEmpty(key) || !Guid.TryParse(env("BRC_ORG_ID"), out var org))
        {
            error.WriteLine("--renderer-url needs BRC_RENDERER_KEY (the environment's renderer key) and BRC_ORG_ID (its Dataverse organization ID) set.");
            throw new ArgumentException("renderer credentials");
        }
        return new RendererCheck(new HttpClient { Timeout = TimeSpan.FromMinutes(1) }, uri, key, org);
    }

    /// <summary>
    /// The renderer's error diagnostics for the folder's newest version, as problems naming the file. A snippet or layout
    /// isn't compiled on its own but with each template that uses it: the snippets and layout a version uses go with it as
    /// components, read from the folders beside it named by their keys. When one isn't there, the check is skipped with a
    /// note to <paramref name="notes"/>, as it is for a snippet or layout.
    /// </summary>
    public List<Problem> Check(string dir, IReadOnlyList<string> stockDirs, TextWriter? notes = null)
    {
        var package = PackageFolder.Read(dir, stockDirs);
        var manifest = (JObject)package["manifest"]!;
        var version = (JObject)((JArray)manifest["versions"]!).Last!;
        var files = (JObject)package["files"]!;
        string? Text(string field) => (string?)version[field] is string path ? (string?)files[path] : null;
        var templateKey = (string?)manifest["key"];
        if ((string?)manifest["role"] is "snippet" or "layout")
        {
            notes?.WriteLine($"{templateKey}: a {manifest["role"]} isn't compiled on its own; the renderer check compiles it with each template beside it that uses it.");
            return [];
        }
        var components = Components(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)))!, version["uses"] as JArray ?? [], stockDirs, out var missing);
        if (missing.Count > 0)
        {
            notes?.WriteLine($"{templateKey}: not compiled: it uses {string.Join(", ", missing.Select(m => $"'{m}'"))}, which isn't in a folder beside it, so it can't be checked here. Validate it with its snippets and layout in one folder.");
            return [];
        }
        var output = (string)manifest["outputType"]!;
        var set = (string?)manifest["binding"]?["scope"] == "set";
        var template = new JObject { ["body"] = Text("body") ?? string.Empty };
        if (components.Count > 0) template["components"] = components;
        if ((string?)version["frame"] is string frame) template["frame"] = frame;
        var request = new JObject
        {
            ["schemaVersion"] = "1.3",
            ["requestId"] = Guid.NewGuid().ToString(),
            ["environment"] = new JObject { ["orgId"] = orgId.ToString() },
            ["templateKey"] = templateKey,
            ["output"] = output,
            ["template"] = template,
            ["engine"] = version["engine"],
            ["scope"] = set ? "set" : "record",
        };
        var schema = Parse(Text("schema"));
        var sample = Parse(Text("sampleData"));
        if (set)
        {
            // As brc_Preview does: run-time parameters beside the records go back onto the record schema, and the sample's go with the request.
            if (schema?["properties"]?["records"]?["items"] is JObject item)
            {
                item = (JObject)item.DeepClone();
                if (schema["properties"]?["parameters"] is JObject parameters)
                {
                    if (item["properties"] is not JObject props) item["properties"] = props = new JObject();
                    props["parameters"] = parameters.DeepClone();
                }
                request["dataSchema"] = item;
            }
            if (sample?["parameters"] is JObject sampleParameters) request["parameters"] = sampleParameters;
            // validate-request takes exactly one sample record, as brc_Preview sends it; none means one is synthesised.
            if (sample?["records"] is JArray { Count: > 0 } records) request["records"] = new JArray(records[0]);
        }
        else
        {
            if (schema != null) request["dataSchema"] = schema;
            if (sample != null) request["records"] = new JArray(sample);
        }
        // The template's images go with the check, as brc_Preview sends them: a body naming one would fail without it.
        var images = new JArray();
        foreach (var asset in (manifest["assets"] as JArray ?? []).OfType<JObject>())
        {
            if ((string?)asset["file"] is string file && (string?)package["assets"]?[file] is string base64)
            {
                images.Add(new JObject { ["key"] = asset["key"], ["contentType"] = asset["contentType"], ["base64"] = base64 });
            }
        }
        if (images.Count > 0) request["assets"] = images;
        if (Fixed(version["locale"]) is string locale && Fixed(version["timeZone"]) is string zone) request["format"] = new JObject { ["locale"] = locale, ["timeZone"] = zone };
        if (output == "email") request["email"] = new JObject { ["subject"] = Text("subject") ?? string.Empty };
        if (output == "text") request["text"] = new JObject { ["format"] = (string?)manifest["textFormat"] ?? "markdown" };
        if (output == "pdf" && !set)
        {
            var layout = new JObject { ["mode"] = (string?)version["batchLayout"] ?? "perRecord" };
            if ((string?)version["labelStock"] is string stockKey && (package["labelStocks"] as JArray)?.OfType<JObject>().FirstOrDefault(s => (string?)s["key"] == stockKey) is JObject stock)
            {
                var geometry = new JObject();
                foreach (var p in stock.Properties().Where(p => p.Name is not ("schemaVersion" or "key" or "name" or "source"))) geometry[p.Name] = p.Value;
                layout["labelStock"] = geometry;
            }
            request["layout"] = layout;
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(renderer, "validate")) { Content = new StringContent(request.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json") };
        message.Headers.Add("X-Api-Key", key);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = http.Send(message);
        var text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        var status = (int)response.StatusCode;
        if (status is 401 or 403 or 429 || status >= 500)
        {
            // The key, its org, the rate or the renderer itself: nothing to do with the template, so a connection failure (exit 2).
            throw new HttpRequestException($"the renderer answered {status}. Check BRC_RENDERER_KEY and BRC_ORG_ID, or try again later.");
        }
        JObject body;
        try
        {
            body = (JObject)Canonical.Parse(text);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return [new Problem((string)version["body"]!, $"The renderer answered {(int)response.StatusCode} without a result.")];
        }
        if (!response.IsSuccessStatusCode && body["diagnostics"] is not JArray { Count: > 0 })
        {
            return [new Problem((string)version["body"]!, $"The renderer refused the check ({(int)response.StatusCode}): {body["error"]?["message"]}")];
        }
        return (body["diagnostics"] as JArray ?? []).OfType<JObject>()
            .Where(d => (string?)d["severity"] == "error")
            .Select(d =>
            {
                var file = (string?)d["file"] switch { "subject" => (string?)version["subject"], "query" => (string?)version["query"], _ => (string?)version["body"] } ?? "body";
                var where = d["line"] is JValue line ? $"line {line}{(d["column"] is JValue col ? $":{col}" : string.Empty)}: " : string.Empty;
                return new Problem(file, where + (string?)d["message"] + ((string?)d["hint"] is string hint ? $" ({hint})" : string.Empty));
            })
            .ToList();
    }

    /// <summary>
    /// The parts named by uses and, in turn, the snippets they render, as validate-request components: each at its newest
    /// published version (its newest when none is), with its parameters as the plug-ins read them from its schema: every
    /// property but data and lang, required as its required lists. Keys with no package folder beside go in missing.
    /// </summary>
    private static JArray Components(string parent, JArray uses, IReadOnlyList<string> stockDirs, out List<string> missing)
    {
        var components = new JArray();
        missing = [];
        var queue = new Queue<string>(uses.Select(u => (string)u!));
        while (queue.TryDequeue(out var key))
        {
            if (missing.Contains(key) || components.Any(c => (string?)c["key"] == key)) continue; // a cycle ends here, as in the plug-ins
            var partDir = Path.Combine(parent, key);
            if (!Validator.KeyPattern.IsMatch(key))
            {
                missing.Add(key); // never a path outside the folder
                continue;
            }
            JObject part;
            try
            {
                part = PackageFolder.Read(partDir, stockDirs);
            }
            catch (Exception e) when (e is IOException or Newtonsoft.Json.JsonException or InvalidCastException)
            {
                missing.Add(key); // absent, or broken: its own validation says how
                continue;
            }
            var versions = ((JArray?)part["manifest"]?["versions"] ?? []).OfType<JObject>().ToList();
            var version = versions.LastOrDefault(v => (string?)v["status"] == "published") ?? versions.LastOrDefault();
            string? Text(string field) => (string?)version?[field] is string path ? (string?)part["files"]?[path] : null;
            var body = Text("body") ?? string.Empty;
            var schema = Parse(Text("schema"));
            var required = ((schema?["required"] as JArray) ?? []).Select(r => (string?)r).ToHashSet();
            var parameters = new JArray();
            foreach (var p in (schema?["properties"] as JObject)?.Properties() ?? [])
            {
                if (p.Name is "data" or "lang") continue;
                var parameter = new JObject { ["name"] = p.Name, ["required"] = required.Contains(p.Name) };
                if ((string?)(p.Value as JObject)?["description"] is string description) parameter["description"] = description.Length > 500 ? description[..500] : description;
                parameters.Add(parameter);
            }
            components.Add(new JObject { ["key"] = key, ["body"] = body, ["parameters"] = parameters });
            foreach (var next in Validator.RenderedKeys(body)) queue.Enqueue(next);
        }
        return components;
    }

    private static JObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            return Canonical.Parse(text) as JObject;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>A fixed locale or time zone; a field or the caller's setting isn't known offline, so the renderer's default is used.</summary>
    private static string? Fixed(JToken? source) => (string?)source?["kind"] == "fixed" ? (string?)source["value"] : null;
}
