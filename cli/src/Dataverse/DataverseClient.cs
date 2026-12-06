using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Dataverse;

/// <summary>Dataverse refused a call with a readable message (a plug-in's InvalidPluginExecutionException, a 404): the call's fault, not the connection's.</summary>
public sealed class DataverseException(string message, HttpStatusCode status) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// The Dataverse Web API calls the CLI makes: the active template keys, brc_Export and brc_Import. Retries 429 and 503
/// with Retry-After a few times, as service protection limits ask. Never logs bodies, which hold templates.
/// </summary>
public sealed class DataverseClient(HttpClient http, Uri environment, ITokenSource tokens)
{
    private const int Attempts = 4;

    public Uri Environment { get; } = environment;

    /// <summary>The keys of every active template the caller can read, sorted.</summary>
    public async Task<List<string>> TemplateKeysAsync(CancellationToken cancel)
    {
        var keys = new List<string>();
        string? next = "brc_templates?$select=brc_key&$filter=statecode eq 0&$orderby=brc_key";
        while (next != null)
        {
            var page = await SendAsync(HttpMethod.Get, next, null, cancel);
            keys.AddRange((page["value"] as JArray ?? []).Select(r => (string?)r["brc_key"]).OfType<string>());
            next = (string?)page["@odata.nextLink"];
        }
        return keys.Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    /// <summary>brc_Export: the template's package in transit.</summary>
    public async Task<JObject> ExportAsync(string key, bool includeDraft, CancellationToken cancel)
    {
        var response = await SendAsync(HttpMethod.Post, "brc_Export", new JObject { ["TemplateKey"] = key, ["IncludeDraft"] = includeDraft, ["Source"] = "cli" }, cancel);
        return (JObject)Canonical.Parse((string?)response["Package"] ?? throw new DataverseException("brc_Export returned no package.", HttpStatusCode.OK));
    }

    /// <summary>brc_Import: what was (or on a dry run would be) done, an import-result.</summary>
    public async Task<JObject> ImportAsync(JObject package, bool dryRun, bool publish, bool updateShared, CancellationToken cancel)
    {
        var response = await SendAsync(HttpMethod.Post, "brc_Import", new JObject
        {
            ["Package"] = package.ToString(Newtonsoft.Json.Formatting.None),
            ["DryRun"] = dryRun,
            ["Publish"] = publish,
            ["UpdateShared"] = updateShared,
            ["Source"] = "cli",
        }, cancel);
        return (JObject)Canonical.Parse((string?)response["Result"] ?? throw new DataverseException("brc_Import returned no result.", HttpStatusCode.OK));
    }

    private async Task<JObject> SendAsync(HttpMethod method, string path, JObject? body, CancellationToken cancel)
    {
        var url = path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new Uri(path) : new Uri(Environment, "api/data/v9.2/" + path);
        if (url.GetLeftPart(UriPartial.Authority) != Environment.GetLeftPart(UriPartial.Authority))
        {
            throw new DataverseException("Dataverse returned a link to another host; refusing to follow it.", HttpStatusCode.OK);
        }
        var token = await tokens.GetAsync(Environment, cancel);
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("OData-MaxVersion", "4.0");
            request.Headers.Add("OData-Version", "4.0");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body != null) request.Content = new StringContent(body.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json");
            using var response = await http.SendAsync(request, cancel);
            var text = await response.Content.ReadAsStringAsync(cancel);
            if (response.IsSuccessStatusCode) return text.Length == 0 ? new JObject() : (JObject)Canonical.Parse(text);
            if ((response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.ServiceUnavailable) && attempt < Attempts)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
                await Task.Delay(wait > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : wait, cancel);
                continue;
            }
            var message = Message(text) ?? $"{(int)response.StatusCode} {response.ReasonPhrase}";
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden && !IsPluginFault(text))
            {
                throw new AuthException($"Dataverse refused the credentials ({(int)response.StatusCode}): {message} Check that the application user exists in this environment and holds the Bracecast Template Author role.");
            }
            throw new DataverseException(message, response.StatusCode);
        }
    }

    private static string? Message(string text)
    {
        try
        {
            return (string?)Canonical.Parse(text)["error"]?["message"];
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>A plug-in's refusal (InvalidPluginExecutionException) comes back as 400, sometimes 403 for privilege checks.</summary>
    private static bool IsPluginFault(string text) => text.Contains("\"code\":\"0x80040265\"", StringComparison.Ordinal);
}
