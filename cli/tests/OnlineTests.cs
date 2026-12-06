using System.Net;
using System.Text;
using Bracecast.Cli.Commands;
using Bracecast.Cli.Dataverse;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Tests;

/// <summary>A Dataverse Web API in memory: answers the template list, brc_Export and brc_Import, and records what was sent.</summary>
internal sealed class FakeDataverse : HttpMessageHandler
{
    public readonly List<(string Path, JObject? Body)> Calls = [];
    public readonly Dictionary<string, JObject?> Packages = new(StringComparer.Ordinal);
    public Func<JObject, JObject> Import = request => new JObject
    {
        ["schemaVersion"] = "1.0",
        ["requestId"] = "r",
        ["key"] = (string)Canonical.Parse((string)request["Package"]!)["manifest"]!["key"]!,
        ["dryRun"] = (bool)request["DryRun"]!,
        ["items"] = new JArray(new JObject { ["kind"] = "version", ["key"] = "k", ["action"] = "unchanged", ["reasons"] = new JArray(), ["version"] = 1 }),
    };
    public HttpStatusCode? Fail;
    public string FailBody = "{\"error\":{\"code\":\"0x80040265\",\"message\":\"Refused.\"}}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        var path = request.RequestUri!.PathAndQuery;
        var body = request.Content == null ? null : (JObject)Canonical.Parse(await request.Content.ReadAsStringAsync(cancel));
        Calls.Add((path, body));
        Assert.Equal("Bearer test-token", request.Headers.Authorization!.ToString());
        if (Fail is HttpStatusCode status) return Json(status, FailBody);
        if (path.StartsWith("/api/data/v9.2/brc_templates", StringComparison.Ordinal))
        {
            return Json(HttpStatusCode.OK, new JObject { ["value"] = new JArray(Packages.Keys.Select(k => new JObject { ["brc_key"] = k }).ToArray()) }.ToString());
        }
        if (path == "/api/data/v9.2/brc_Export")
        {
            var key = (string)body!["TemplateKey"]!;
            if (Packages.TryGetValue(key, out var listed) && listed == null)
            {
                return Json(HttpStatusCode.BadRequest, $"{{\"error\":{{\"code\":\"0x80040265\",\"message\":\"Template '{key}' has no published version. Pass IncludeDraft to export its draft.\"}}}}");
            }
            return Packages.TryGetValue(key, out var package)
                ? Json(HttpStatusCode.OK, new JObject { ["Package"] = package!.ToString(Newtonsoft.Json.Formatting.None), ["RequestId"] = "r" }.ToString())
                : Json(HttpStatusCode.BadRequest, $"{{\"error\":{{\"code\":\"0x80040265\",\"message\":\"No active template with key '{key}' that you can read.\"}}}}");
        }
        if (path == "/api/data/v9.2/brc_Import")
        {
            return Json(HttpStatusCode.OK, new JObject { ["Result"] = Import(body!).ToString(Newtonsoft.Json.Formatting.None), ["RequestId"] = "r" }.ToString());
        }
        return Json(HttpStatusCode.NotFound, "{}");
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string text) => new(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
}

internal sealed class FixedToken : ITokenSource
{
    public Task<string> GetAsync(Uri environment, CancellationToken cancel) => Task.FromResult("test-token");
}

[Collection("Online")] // Online.Connect is shared state
public class OnlineTests : IDisposable
{
    private const string Env = "https://contoso-dev.crm.dynamics.com";
    private readonly FakeDataverse _dv = new();
    private readonly Func<Uri, bool, DataverseClient> _connect = Online.Connect;
    private readonly Repo.Temp _temp = new();

    public OnlineTests()
    {
        Online.Connect = (env, _) => new DataverseClient(new HttpClient(_dv), env, new FixedToken());
        _dv.Packages["account-summary"] = Starter(Repo.File("gallery", "starters", "statement", "account-summary"));
        _dv.Packages["contact-address"] = Labels();
        // An image, so export writes assets/ and import sends them back.
        var account = _dv.Packages["account-summary"]!;
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        account["manifest"]!["assets"] = new JArray(new JObject { ["key"] = "logo", ["file"] = "assets/logo.png", ["contentType"] = "image/png", ["sha256"] = Packaging.PackageHash.Sha256(png) });
        account["assets"] = new JObject { ["assets/logo.png"] = Convert.ToBase64String(png) };
    }

    public void Dispose()
    {
        Online.Connect = _connect;
        _temp.Dispose();
    }

    private static JObject Labels() => Starter(Repo.File("gallery", "starters", "mailing-labels", "contact-address"));

    /// <summary>A gallery starter as brc_Export would return it: a 1.4 manifest, published, with its content hash.</summary>
    private static JObject Starter(string dir)
    {
        var package = PackageFolder.Read(dir, [Repo.File("gallery", "label-stocks")]);
        var manifest = (JObject)package["manifest"]!;
        manifest["schemaVersion"] = "1.4";
        manifest.Remove("category");
        manifest.Remove("starterVersion");
        var version = (JObject)manifest["versions"]![0]!;
        version["status"] = "published";
        version["contentHash"] = Packaging.PackageHash.ContentHash(version, p => (string?)package["files"]![p], bound: true);
        return package;
    }

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        return (Program.Run(args, output, error), output.ToString(), error.ToString());
    }

    private static Dictionary<string, byte[]> Snapshot(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllBytes);

    [Fact]
    public void Export_writes_every_template_and_twice_gives_the_same_bytes()
    {
        var (code, output, error) = Run("export", "--env", Env, "--out", _temp.Path);
        Assert.Equal(Exit.Ok, code);
        Assert.Equal(string.Empty, error);
        Assert.Contains("2 of 2 templates exported", output);
        Assert.True(File.Exists(Path.Combine(_temp.Path, "account-summary", "manifest.json")));
        Assert.True(File.Exists(Path.Combine(_temp.Path, "label-stocks", "avery-5160.json")));
        var exportCall = _dv.Calls.First(c => c.Path.EndsWith("brc_Export"));
        Assert.Equal("cli", (string)exportCall.Body!["Source"]!);
        Assert.False((bool)exportCall.Body!["IncludeDraft"]!);

        var first = Snapshot(_temp.Path);
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path).Code);
        var second = Snapshot(_temp.Path);
        Assert.Equal(first.Keys.OrderBy(k => k), second.Keys.OrderBy(k => k));
        foreach (var (name, bytes) in first) Assert.Equal(bytes, second[name]);

        // What export wrote passes validate, with the stocks it wrote beside it.
        Assert.Equal(Exit.Ok, Run("validate", Path.Combine(_temp.Path, "contact-address")).Code);
    }

    [Fact]
    public void Export_of_chosen_templates_with_drafts_and_a_missing_one_is_partial()
    {
        var (code, output, error) = Run("export", "--env", Env, "--out", _temp.Path, "--template", "contact-address", "nope", "--drafts");
        Assert.Equal(Exit.Partial, code);
        Assert.Contains("nope: No active template", error);
        Assert.Contains("1 of 2 templates exported", output);
        Assert.DoesNotContain(_dv.Calls, c => c.Path.Contains("brc_templates"));
        Assert.True((bool)_dv.Calls.First(c => c.Path.EndsWith("brc_Export")).Body!["IncludeDraft"]!);
    }

    [Fact]
    public void Import_validates_first_then_sends_one_package_per_template_with_its_stocks()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path).Code);
        _dv.Calls.Clear();
        var (code, output, _) = Run("import", _temp.Path, "--env", Env, "--dry-run", "--publish", "--update-shared");
        Assert.Equal(Exit.Ok, code);
        var imports = _dv.Calls.Where(c => c.Path.EndsWith("brc_Import")).ToList();
        Assert.Equal(2, imports.Count);
        var labels = imports.Single(c => ((string)c.Body!["Package"]!).Contains("contact-address"));
        Assert.True((bool)labels.Body!["DryRun"]!);
        Assert.True((bool)labels.Body!["Publish"]!);
        Assert.True((bool)labels.Body!["UpdateShared"]!);
        Assert.Equal("cli", (string)labels.Body!["Source"]!);
        var package = (JObject)Canonical.Parse((string)labels.Body!["Package"]!);
        Assert.Equal("avery-5160", (string)package["labelStocks"]![0]!["key"]!);
        Assert.DoesNotContain("\n", (string)package["files"]!["query.json"]!); // JSON goes compact
        Assert.Contains("2 templates checked (dry run, nothing written), 0 blocked", output);

        // A tampered folder stops the import before anything is sent.
        File.AppendAllText(Path.Combine(_temp.Path, "contact-address", "body.typ"), "// edited\n");
        _dv.Calls.Clear();
        var (tampered, _, error) = Run("import", _temp.Path, "--env", Env);
        Assert.Equal(Exit.Invalid, tampered);
        Assert.Contains("contentHash", error); // an exported folder carries its hash, so a hand edit shows
        Assert.Empty(_dv.Calls);
    }

    [Fact]
    public void Import_sends_snippets_then_layouts_then_templates()
    {
        EmailParts.WriteAll(_temp.Path);
        EmailParts.Write(_temp.Path, "z-footer", "snippet", "<p>Bye</p>");
        EmailParts.Write(_temp.Path, "a-notice", null, "<p>Hi</p>");
        var (code, _, _) = Run("import", _temp.Path, "--env", Env, "--dry-run");
        Assert.Equal(Exit.Ok, code);
        var keys = _dv.Calls.Where(c => c.Path.EndsWith("brc_Import")).Select(c => (string)Canonical.Parse((string)c.Body!["Package"]!)["manifest"]!["key"]!);
        Assert.Equal(["brand-button", "z-footer", "brand-layout", "a-notice", "invoice-sent"], keys);
    }

    private string BundleFile(JObject? data = null)
    {
        var bundle = new JObject
        {
            ["schemaVersion"] = "1.0",
            ["kind"] = Bundle.Kind,
            ["createdOn"] = "2026-11-06T15:04:05Z",
            ["environment"] = new JObject { ["url"] = Env, ["orgId"] = "00000000-0000-0000-0000-000000000001" },
            ["packages"] = new JArray(_dv.Packages["contact-address"]!.DeepClone()),
            ["renderLog"] = new JArray(),
            ["data"] = data ?? new JObject { ["contact-address"] = new JObject { ["kind"] = "synthetic", ["json"] = new JObject { ["records"] = new JArray(new JObject { ["fullname"] = "full name" }) } } },
        };
        var file = Path.Combine(_temp.Path, "bundle.json");
        File.WriteAllText(file, bundle.ToString());
        return file;
    }

    [Fact]
    public void A_support_bundle_imports_its_packages_with_its_data_as_sample_data()
    {
        var (code, output, error) = Run("import", BundleFile(), "--env", Env, "--dry-run");
        Assert.Equal(Exit.Ok, code);
        Assert.Equal(string.Empty, error);
        var import = Assert.Single(_dv.Calls, c => c.Path.EndsWith("brc_Import"));
        Assert.False((bool)import.Body!["Publish"]!);
        Assert.False((bool)import.Body!["UpdateShared"]!);
        var package = (JObject)Canonical.Parse((string)import.Body!["Package"]!);
        Assert.Equal("{\"records\":[{\"fullname\":\"full name\"}]}", (string)package["files"]!["sample-data.json"]!);
        Assert.Contains("1 template checked", output);
    }

    [Theory]
    [InlineData("--publish")]
    [InlineData("--update-shared")]
    public void A_support_bundle_imports_as_drafts_only(string flag)
    {
        var (code, _, error) = Run("import", BundleFile(), "--env", Env, flag);
        Assert.Equal(Exit.Invalid, code);
        Assert.Contains("drafts only", error);
        Assert.Empty(_dv.Calls);
    }

    [Fact]
    public void A_json_file_that_is_not_a_bundle_is_refused()
    {
        var file = Path.Combine(_temp.Path, "other.json");
        File.WriteAllText(file, "{\"kind\":\"something\"}");
        var (code, _, error) = Run("import", file, "--env", Env);
        Assert.Equal(Exit.Invalid, code);
        Assert.Contains("isn't a support bundle", error);
        Assert.Empty(_dv.Calls);
    }

    [Fact]
    public void A_blocked_template_is_exit_3_or_with_strict_exit_1_and_a_stop()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path).Code);
        _dv.Import = request => new JObject
        {
            ["schemaVersion"] = "1.0",
            ["requestId"] = "r",
            ["key"] = "k",
            ["dryRun"] = false,
            ["items"] = new JArray(new JObject { ["kind"] = "template", ["key"] = "k", ["action"] = "blocked", ["reasons"] = new JArray("This environment lacks contact.address1_city.") }),
        };
        var (code, output, _) = Run("import", _temp.Path, "--env", Env);
        Assert.Equal(Exit.Partial, code);
        Assert.Contains("lacks contact.address1_city", output);

        _dv.Calls.Clear();
        var (strict, _, error) = Run("import", _temp.Path, "--env", Env, "--strict");
        Assert.Equal(Exit.Invalid, strict);
        Assert.Contains("Stopped at", error);
        Assert.Single(_dv.Calls, c => c.Path.EndsWith("brc_Import"));
    }

    [Fact]
    public void A_draft_left_unpublished_is_partial_and_json_lists_the_results()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path, "--template", "contact-address").Code);
        _dv.Import = request => new JObject
        {
            ["schemaVersion"] = "1.0",
            ["requestId"] = "r",
            ["key"] = "contact-address",
            ["dryRun"] = false,
            ["items"] = new JArray(new JObject { ["kind"] = "version", ["key"] = "contact-address", ["action"] = "newVersion", ["reasons"] = new JArray("You aren't a Bracecast publisher."), ["version"] = 2 }),
        };
        var (code, output, _) = Run("import", _temp.Path, "--env", Env, "--publish", "--json");
        Assert.Equal(Exit.Partial, code);
        var report = (JObject)Canonical.Parse(output);
        Assert.Equal("newVersion", (string)report["results"]![0]!["items"]![0]!["action"]!);
    }

    [Fact]
    public void A_refused_call_is_reported_per_template_and_a_refused_sign_in_is_exit_2()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path, "--template", "contact-address").Code);
        _dv.Fail = HttpStatusCode.BadRequest;
        _dv.FailBody = "{\"error\":{\"code\":\"0x80040265\",\"message\":\"Version 2 can't be published: the template has 1 error(s).\"}}";
        var (code, output, _) = Run("import", _temp.Path, "--env", Env, "--publish");
        Assert.Equal(Exit.Partial, code);
        Assert.Contains("can't be published", output);
        Assert.Contains("import without --publish", output);

        _dv.Fail = HttpStatusCode.Unauthorized;
        _dv.FailBody = "{\"error\":{\"code\":\"0x80072560\",\"message\":\"The user is not a member of the organization.\"}}";
        var (auth, _, error) = Run("export", "--env", Env, "--out", _temp.Path);
        Assert.Equal(Exit.Connection, auth);
        Assert.Contains("application user", error);
    }

    [Fact]
    public void Diff_is_0_when_the_folders_match_the_environment_and_1_when_they_differ()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path).Code);
        var (same, sameOut, _) = Run("diff", _temp.Path, "--env", Env);
        Assert.Equal(Exit.Ok, same);
        Assert.Contains("No differences.", sameOut);

        // Content is compared: CRLF, version numbers and a repo's own files aren't differences.
        var body = Path.Combine(_temp.Path, "contact-address", "body.typ");
        File.WriteAllText(body, File.ReadAllText(body).Replace("\n", "\r\n"));
        var manifestPath = Path.Combine(_temp.Path, "contact-address", "manifest.json");
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
        manifest["versions"]![0]!["version"] = 7;
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Directory.CreateDirectory(Path.Combine(_temp.Path, ".git"));
        File.WriteAllText(Path.Combine(_temp.Path, ".git", "HEAD"), "ref");
        File.WriteAllText(Path.Combine(_temp.Path, "README.md"), "# templates");
        File.WriteAllText(Path.Combine(_temp.Path, "contact-address", ".DS_Store"), "x");
        File.WriteAllText(Path.Combine(_temp.Path, "contact-address", "notes.txt"), "mine");
        // A bound template's schema is regenerated by each environment, as the content hash knows: not a difference.
        File.WriteAllText(Path.Combine(_temp.Path, "contact-address", "schema.json"), "{\"type\": \"object\", \"title\": \"generated elsewhere\"}\n");
        Assert.Equal(Exit.Ok, Run("diff", _temp.Path, "--env", Env).Code);

        File.AppendAllText(Path.Combine(_temp.Path, "contact-address", "body.typ"), "// local edit\n");
        File.Delete(Path.Combine(_temp.Path, "contact-address", "query.json"));
        var (differ, json, _) = Run("diff", _temp.Path, "--env", Env, "--json");
        Assert.Equal(Exit.Invalid, differ);
        var report = (JObject)Canonical.Parse(json);
        Assert.Equal("contact-address/body.typ", (string)report["changed"]![0]!);
        Assert.Equal("contact-address/query.json", (string)report["onlyInEnvironment"]![0]!);
    }

    [Fact]
    public void A_failed_template_list_is_exit_2_for_export_and_diff_not_a_difference()
    {
        _dv.Fail = HttpStatusCode.InternalServerError;
        _dv.FailBody = "<html>oops</html>";
        var (export, _, error) = Run("export", "--env", Env, "--out", _temp.Path);
        Assert.Equal(Exit.Connection, export);
        Assert.Contains("refused the call", error);
        Directory.CreateDirectory(Path.Combine(_temp.Path, "x"));
        Assert.Equal(Exit.Connection, Run("diff", _temp.Path, "--env", Env).Code);
    }

    [Fact]
    public void Exporting_everything_skips_draft_only_templates_and_diff_still_compares()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path).Code);
        _dv.Packages["draft-only"] = null!; // listed, but brc_Export refuses it: no published version
        var (code, output, _) = Run("export", "--env", Env, "--out", Path.Combine(_temp.Path, "again"));
        Assert.Equal(Exit.Ok, code);
        Assert.Contains("draft-only: skipped (no published version", output);
        Assert.Contains(", 1 skipped", output);
        var (withDrafts, draftsOutput, _) = Run("export", "--env", Env, "--out", Path.Combine(_temp.Path, "again"), "--drafts");
        Assert.Equal(Exit.Ok, withDrafts);
        Assert.Contains("draft-only: skipped", draftsOutput);
        Directory.Delete(Path.Combine(_temp.Path, "again"), recursive: true);
        Assert.Equal(Exit.Ok, Run("diff", _temp.Path, "--env", Env).Code);
    }

    [Fact]
    public void Diff_keys_files_by_template_so_one_folder_or_a_nested_layout_compares()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", _temp.Path).Code);
        var nested = Path.Combine(_temp.Path, "repo", "templates", "pdf");
        Directory.CreateDirectory(nested);
        Directory.Move(Path.Combine(_temp.Path, "contact-address"), Path.Combine(nested, "contact-address"));
        Directory.Move(Path.Combine(_temp.Path, "account-summary"), Path.Combine(nested, "account-summary"));
        Directory.Move(Path.Combine(_temp.Path, "label-stocks"), Path.Combine(nested, "contact-address", "label-stocks"));
        Assert.Equal(Exit.Ok, Run("diff", Path.Combine(_temp.Path, "repo"), "--env", Env).Code);

        // Two templates each carrying the same stock: one shared stock, not a conflict.
        Repo.CopyDir(Path.Combine(nested, "contact-address", "label-stocks"), Path.Combine(nested, "account-summary", "label-stocks"));
        Assert.Equal(Exit.Ok, Run("diff", Path.Combine(_temp.Path, "repo"), "--env", Env).Code);

        // One template folder: the other template shows as only in the environment, nothing else.
        var (code, json, _) = Run("diff", Path.Combine(nested, "contact-address"), "--env", Env, "--json");
        Assert.Equal(Exit.Invalid, code);
        var report = (JObject)Canonical.Parse(json);
        Assert.Empty((JArray)report["changed"]!);
        Assert.Empty((JArray)report["onlyInPackage"]!);
        Assert.All((JArray)report["onlyInEnvironment"]!, f => Assert.StartsWith("account-summary/", (string)f!));
    }

    [Fact]
    public void Diff_cannot_compare_is_exit_2_never_1()
    {
        Assert.Equal(Exit.Connection, Run("diff", Path.Combine(_temp.Path, "missing"), "--env", Env).Code);
        Assert.Equal(Exit.Connection, Run("diff", _temp.Path, "--env", "http://contoso.crm.dynamics.com").Code);
        Directory.CreateDirectory(Path.Combine(_temp.Path, "broken"));
        File.WriteAllText(Path.Combine(_temp.Path, "broken", "manifest.json"), "<<<<<<< HEAD");
        Assert.Equal(Exit.Connection, Run("diff", _temp.Path, "--env", Env).Code);
    }

    [Fact]
    public void Diff_above_an_export_folder_finds_the_stocks_beside_the_templates()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", Path.Combine(_temp.Path, "templates")).Code);
        Assert.Equal(Exit.Ok, Run("diff", _temp.Path, "--env", Env).Code);
    }

    [Fact]
    public void Diff_and_import_take_label_stocks_kept_apart_and_import_names_an_unknown_template()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env, "--out", Path.Combine(_temp.Path, "templates")).Code);
        var stocks = Path.Combine(_temp.Path, "stocks");
        Directory.Move(Path.Combine(_temp.Path, "templates", "label-stocks"), stocks);
        Assert.Equal(Exit.Invalid, Run("diff", Path.Combine(_temp.Path, "templates"), "--env", Env).Code); // the stock is only in the environment
        Assert.Equal(Exit.Ok, Run("diff", Path.Combine(_temp.Path, "templates"), "--env", Env, "--label-stocks", stocks).Code);

        _dv.Calls.Clear();
        var (code, _, error) = Run("import", Path.Combine(_temp.Path, "templates"), "--env", Env, "--label-stocks", stocks, "--template", "contact-address", "quot");
        Assert.Equal(Exit.Invalid, code);
        Assert.Contains("No folder holds template quot", error);
        Assert.DoesNotContain(_dv.Calls, c => c.Path.EndsWith("brc_Import"));
    }

    [Fact]
    public void An_env_copied_from_the_app_keeps_only_its_host()
    {
        Assert.Equal(Exit.Ok, Run("export", "--env", Env + "/main.aspx?appid=00000000-0000-4000-8000-0000000000aa", "--out", _temp.Path).Code);
        Assert.All(_dv.Calls, c => Assert.StartsWith("/api/data/v9.2/", c.Path));
    }

    [Fact]
    public void An_env_that_is_not_https_is_refused()
    {
        var (code, _, error) = Run("export", "--env", "http://contoso.crm.dynamics.com", "--out", _temp.Path);
        Assert.Equal(Exit.Invalid, code);
        Assert.Contains("https URL", error);
    }
}

public class CredentialTests
{
    [Fact]
    public void Azure_cli_sign_in_needs_no_client_id_or_secret()
    {
        var env = new Dictionary<string, string> { ["BRC_AZURE_CLI"] = "1" };
        var credentials = Credentials.FromEnvironment(false, n => env.GetValueOrDefault(n));
        Assert.IsType<Azure.Identity.AzureCliCredential>(credentials.Credential);
    }

    [Fact]
    public void A_certificate_that_cannot_be_loaded_is_an_auth_failure()
    {
        var env = new Dictionary<string, string> { ["BRC_TENANT_ID"] = "t", ["BRC_CLIENT_ID"] = "c", ["BRC_CLIENT_CERTIFICATE"] = Path.Combine(Path.GetTempPath(), "brc-no-such-" + Guid.NewGuid() + ".pfx"), ["BRC_CLIENT_CERTIFICATE_PASSWORD"] = "x" };
        var e = Assert.Throws<AuthException>(() => Credentials.FromEnvironment(false, n => env.GetValueOrDefault(n)));
        Assert.Contains("BRC_CLIENT_CERTIFICATE couldn't be loaded", e.Message);
        Assert.DoesNotContain("x)", e.Message);
    }

    [Fact]
    public void Missing_credentials_name_the_variables_and_never_a_secret()
    {
        var e = Assert.Throws<AuthException>(() => Credentials.FromEnvironment(false, _ => null));
        Assert.Contains("BRC_TENANT_ID", e.Message);
        var env = new Dictionary<string, string> { ["BRC_TENANT_ID"] = "t", ["BRC_CLIENT_ID"] = "c" };
        var noSecret = Assert.Throws<AuthException>(() => Credentials.FromEnvironment(false, n => env.GetValueOrDefault(n)));
        Assert.Contains("BRC_CLIENT_SECRET", noSecret.Message);
        env["BRC_CLIENT_SECRET"] = "s3cr3t-value";
        Assert.NotNull(Credentials.FromEnvironment(false, n => env.GetValueOrDefault(n)));
    }
}

/// <summary>Against a real environment: only with BRC_CLI_INTEGRATION=1 and BRC_ENV_URL set, on dev, never in CI.</summary>
[Collection("Online")] // never at the same time as OnlineTests, which replace Online.Connect with a fake
public class IntegrationTests
{
    [Fact]
    public void Export_validate_and_a_dry_run_import_report_every_template_unchanged()
    {
        var url = Environment.GetEnvironmentVariable("BRC_ENV_URL");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("BRC_CLI_INTEGRATION") == "1" && !string.IsNullOrEmpty(url), "Set BRC_CLI_INTEGRATION=1 and BRC_ENV_URL to run against an environment.");
        using var temp = new Repo.Temp();
        var output = new StringWriter();
        var error = new StringWriter();
        // --drafts: each template's newest version is what import compares, published or not.
        Assert.Equal(Exit.Ok, Program.Run(["export", "--env", url!, "--out", temp.Path, "--drafts"], output, error));
        Assert.Equal(Exit.Ok, Program.Run(["validate", temp.Path], output, error));
        var json = new StringWriter();
        Assert.Equal(Exit.Ok, Program.Run(["import", temp.Path, "--env", url!, "--dry-run", "--json"], json, error));
        var report = (JObject)Canonical.Parse(json.ToString());
        foreach (var result in report["results"]!)
        {
            Assert.All(result["items"]!, i => Assert.Equal("unchanged", (string)i["action"]!));
        }
    }
}
