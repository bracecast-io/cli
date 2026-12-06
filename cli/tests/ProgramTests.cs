using Bracecast.Cli.Commands;
using Bracecast.Cli.Packages;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Tests;

[Collection("Online")] // shares the static Renderer and Connect hooks with OnlineTests
public class ProgramTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = Program.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public void Validate_passes_every_gallery_starter_and_exits_0()
    {
        var (code, output, error) = Run("validate", Repo.File("gallery", "starters"), "--label-stocks", Repo.File("gallery", "label-stocks"));
        Assert.Equal(Exit.Ok, code);
        Assert.Contains("mailing-labels/contact-address: ok", output.Replace('\\', '/'));
        Assert.Contains(", 0 problems.", output);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void Validate_reports_problems_and_exits_1_and_json_lists_them()
    {
        using var temp = new Repo.Temp();
        var dir = Path.Combine(temp.Path, "contact-address");
        Repo.CopyDir(Repo.File("gallery", "starters", "mailing-labels", "contact-address"), dir);
        File.Delete(Path.Combine(dir, "sample-data.json"));

        var (code, output, _) = Run("validate", temp.Path, "--label-stocks", Repo.File("gallery", "label-stocks"));
        Assert.Equal(Exit.Invalid, code);
        Assert.Contains("contact-address/sample-data.json: Named by version", output.Replace('\\', '/'));
        Assert.Contains("1 template, 1 problem.", output);

        var (jsonCode, jsonOut, _) = Run("validate", temp.Path, "--label-stocks", Repo.File("gallery", "label-stocks"), "--json");
        Assert.Equal(Exit.Invalid, jsonCode);
        var report = (JObject)Canonical.Parse(jsonOut);
        Assert.Equal(1, (int)report["problems"]!);
        Assert.Equal("sample-data.json", (string)report["templates"]![0]!["problems"]![0]!["file"]!);
    }

    [Fact]
    public void Renderer_url_needs_its_key_and_org_and_reports_compile_errors_by_file_and_line()
    {
        Assert.Throws<ArgumentException>(() => Validate.RendererCheck.FromEnvironment("https://renderer.test", TextWriter.Null, _ => null));
        Assert.Throws<ArgumentException>(() => Validate.RendererCheck.FromEnvironment("http://renderer.test", TextWriter.Null, _ => "x"));
        Assert.Null(Validate.RendererCheck.FromEnvironment(null, TextWriter.Null));

        var renderer = new ScriptedRenderer();
        var check = new Validate.RendererCheck(new HttpClient(renderer), new Uri("https://renderer.test/"), "brc_test_key", Guid.Parse("6d1f3b2a-8c4e-4f7a-9b2d-1e5c7a9f0b34"));
        var original = Commands.ValidateCommand.Renderer;
        Commands.ValidateCommand.Renderer = (url, _) => url == null ? null : check; // tests in this class run one at a time, but stay safe without the flag
        try
        {
            var labels = Repo.File("gallery", "starters", "mailing-labels", "contact-address");
            var output = new StringWriter();
            Assert.Equal(Exit.Invalid, Program.Run(["validate", labels, "--label-stocks", Repo.File("gallery", "label-stocks"), "--renderer-url", "https://renderer.test"], output, new StringWriter()));
            Assert.Contains("body.typ: line 3:5: unknown variable: nmae (did you mean name?)", output.ToString());
            var sent = (JObject)Canonical.Parse(renderer.Body!);
            Assert.Equal("contact-address", (string)sent["templateKey"]!);
            Assert.Equal("labelSheet", (string)sent["layout"]!["mode"]!);
            Assert.Equal(3, (int)sent["layout"]!["labelStock"]!["columns"]!);
            Assert.Equal("6d1f3b2a-8c4e-4f7a-9b2d-1e5c7a9f0b34", (string)sent["environment"]!["orgId"]!);
            Assert.Equal("brc_test_key", renderer.Key);
            Assert.Equal("/validate", renderer.Path);

            // A record set sends one sample record, as validate-request allows, and its run-time parameters.
            using var temp = new Repo.Temp();
            var list = Path.Combine(temp.Path, "contact-list");
            Repo.CopyDir(Repo.File("gallery", "starters", "statement", "contact-list"), list);
            var schemaPath = Path.Combine(list, "schema.json");
            var schema = (JObject)Canonical.Parse(File.ReadAllText(schemaPath));
            schema["properties"]!["parameters"] = new JObject { ["type"] = "object", ["properties"] = new JObject { ["region"] = new JObject { ["type"] = "string" } } };
            File.WriteAllText(schemaPath, Canonical.Write(schema));
            var samplePath = Path.Combine(list, "sample-data.json");
            var sample = (JObject)Canonical.Parse(File.ReadAllText(samplePath));
            sample["parameters"] = new JObject { ["region"] = "East" };
            File.WriteAllText(samplePath, Canonical.Write(sample));
            Program.Run(["validate", list, "--renderer-url", "https://renderer.test"], new StringWriter(), new StringWriter());
            var set = (JObject)Canonical.Parse(renderer.Body!);
            Assert.Equal("set", (string)set["scope"]!);
            Assert.Single((JArray)set["records"]!);
            Assert.Equal("East", (string)set["parameters"]!["region"]!);
            Assert.Equal("string", (string)set["dataSchema"]!["properties"]!["parameters"]!["properties"]!["region"]!["type"]!);

            // Images go with the check.
            var withImage = Path.Combine(temp.Path, "contact-address");
            Repo.CopyDir(Repo.File("gallery", "starters", "mailing-labels", "contact-address"), withImage);
            byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
            Directory.CreateDirectory(Path.Combine(withImage, "assets"));
            File.WriteAllBytes(Path.Combine(withImage, "assets", "logo.png"), png);
            var labelsManifest = (JObject)Canonical.Parse(File.ReadAllText(Path.Combine(withImage, "manifest.json")));
            labelsManifest["assets"] = new JArray(new JObject { ["key"] = "logo", ["file"] = "assets/logo.png", ["contentType"] = "image/png", ["sha256"] = Packaging.PackageHash.Sha256(png) });
            File.WriteAllText(Path.Combine(withImage, "manifest.json"), Canonical.Write(labelsManifest));
            Program.Run(["validate", withImage, "--label-stocks", Repo.File("gallery", "label-stocks"), "--renderer-url", "https://renderer.test"], new StringWriter(), new StringWriter());
            var sentImage = (JObject)((JArray)Canonical.Parse(renderer.Body!)["assets"]!)[0]!;
            Assert.Equal("logo", (string)sentImage["key"]!);
            Assert.Equal(Convert.ToBase64String(png), (string)sentImage["base64"]!);

            // A refused key or a renderer outage is about the renderer, not the template: exit 2.
            foreach (var status in new[] { System.Net.HttpStatusCode.Unauthorized, System.Net.HttpStatusCode.ServiceUnavailable })
            {
                renderer.Status = status;
                Assert.Equal(Exit.Connection, Program.Run(["validate", Repo.File("gallery", "starters", "mailing-labels", "contact-address"), "--label-stocks", Repo.File("gallery", "label-stocks"), "--renderer-url", "https://renderer.test"], new StringWriter(), new StringWriter()));
            }
        }
        finally
        {
            Commands.ValidateCommand.Renderer = original;
        }
    }

    [Fact]
    public void Renderer_check_sends_the_snippets_and_layout_beside_a_template_and_skips_parts_on_their_own()
    {
        var renderer = new ScriptedRenderer();
        var check = new Validate.RendererCheck(new HttpClient(renderer), new Uri("https://renderer.test/"), "brc_test_key", Guid.NewGuid());
        var original = Commands.ValidateCommand.Renderer;
        Commands.ValidateCommand.Renderer = (url, _) => url == null ? null : check;
        try
        {
            using var temp = new Repo.Temp();
            EmailParts.WriteAll(temp.Path);
            var error = new StringWriter();
            Program.Run(["validate", temp.Path, "--renderer-url", "https://renderer.test"], new StringWriter(), error);
            Assert.Contains("brand-button: a snippet isn't compiled on its own", error.ToString());
            Assert.Contains("brand-layout: a layout isn't compiled on its own", error.ToString());
            var sent = (JObject)Canonical.Parse(renderer.Body!); // the only request: invoice-sent's
            Assert.Equal("invoice-sent", (string)sent["templateKey"]!);
            Assert.Equal("1.3", (string)sent["schemaVersion"]!);
            Assert.Equal("brand-layout", (string)sent["template"]!["frame"]!);
            var components = ((JArray)sent["template"]!["components"]!).ToDictionary(c => (string)c["key"]!);
            Assert.Equal(["brand-button", "brand-layout"], components.Keys.Order());
            Assert.Equal(EmailParts.Layout, (string)components["brand-layout"]["body"]!);
            Assert.Empty((JArray)components["brand-layout"]["parameters"]!);
            var parameters = (JArray)components["brand-button"]["parameters"]!;
            Assert.Equal("""[{"name":"label","required":true,"description":"The button’s text."},{"name":"url","required":false}]""", parameters.ToString(Newtonsoft.Json.Formatting.None));

            // A template whose parts aren't beside it isn't sent, and says so; it isn't a problem.
            renderer.Body = null;
            Directory.Delete(Path.Combine(temp.Path, "brand-button"), recursive: true);
            var alone = new StringWriter();
            Assert.Equal(Exit.Ok, Program.Run(["validate", Path.Combine(temp.Path, "invoice-sent"), "--renderer-url", "https://renderer.test"], new StringWriter(), alone));
            Assert.Null(renderer.Body);
            Assert.Contains("invoice-sent: not compiled: it uses 'brand-button'", alone.ToString());
        }
        finally
        {
            Commands.ValidateCommand.Renderer = original;
        }
    }

    private sealed class ScriptedRenderer : HttpMessageHandler
    {
        public string? Body;
        public string? Key;
        public string? Path;
        public System.Net.HttpStatusCode Status = System.Net.HttpStatusCode.OK;

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancel)
        {
            Body = request.Content!.ReadAsStringAsync(cancel).GetAwaiter().GetResult();
            Key = request.Headers.GetValues("X-Api-Key").Single();
            Path = request.RequestUri!.AbsolutePath;
            if (Status != System.Net.HttpStatusCode.OK) return new HttpResponseMessage(Status) { Content = new StringContent("""{"schemaVersion":"1.0","requestId":"r","status":"error","diagnostics":[],"error":{"code":"unauthorized","message":"Bad key."}}""") };
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"schemaVersion":"1.0","requestId":"r","status":"ok","diagnostics":[{"severity":"error","message":"unknown variable: nmae","file":"body","line":3,"column":5,"hint":"did you mean name?"},{"severity":"warning","message":"unused"}]}"""),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => Task.FromResult(Send(request, cancel));
    }

    [Fact]
    public void Validate_reads_a_folder_of_package_files_as_the_gallery_build_writes_them()
    {
        using var temp = new Repo.Temp();
        var labels = PackageFolder.Read(Repo.File("gallery", "starters", "mailing-labels", "contact-address"), [Repo.File("gallery", "label-stocks")]);
        File.WriteAllText(Path.Combine(temp.Path, "contact-address.json"), Canonical.Write(labels));
        var output = new StringWriter();
        Assert.Equal(Exit.Ok, Program.Run(["validate", temp.Path], output, new StringWriter()));
        Assert.Contains("contact-address: ok", output.ToString());

        File.Copy(Path.Combine(temp.Path, "contact-address.json"), Path.Combine(temp.Path, "contact-address-test.json"));
        var duplicate = new StringWriter();
        Assert.Equal(Exit.Invalid, Program.Run(["validate", temp.Path], new StringWriter(), duplicate));
        Assert.Contains("another package file holds template 'contact-address'", duplicate.ToString());
        File.Delete(Path.Combine(temp.Path, "contact-address-test.json"));

        File.WriteAllText(Path.Combine(temp.Path, "broken.json"), "{\"manifest\": {}, \"files\": 1}");
        Assert.Equal(Exit.Invalid, Program.Run(["validate", temp.Path], new StringWriter(), new StringWriter()));
        File.WriteAllText(Path.Combine(temp.Path, "broken.json"), "{ truncated");
        var notJson = new StringWriter();
        Assert.Equal(Exit.Invalid, Program.Run(["validate", temp.Path], new StringWriter(), notJson));
        Assert.Contains("broken.json: isn't JSON", notJson.ToString());
    }

    [Fact]
    public void A_missing_folder_or_an_unknown_command_fails()
    {
        var (code, _, error) = Run("validate", Path.Combine(Path.GetTempPath(), "brc-no-such-" + Guid.NewGuid()));
        Assert.Equal(Exit.Invalid, code);
        Assert.Contains("No such folder", error);
        Assert.NotEqual(Exit.Ok, Run("frobnicate").Code);
    }
}

public class ReferenceTests
{
    [Fact]
    public void The_websites_cli_reference_is_current()
    {
        var expected = ReferenceCommand.Json(Program.Root());
        var actual = File.ReadAllText(Repo.File("website", "src", "data", "cli-reference.json")).ReplaceLineEndings("\n");
        Assert.True(expected == actual, "website/src/data/cli-reference.json is stale: run pwsh ./cli/scripts/reference.ps1");
    }

    [Fact]
    public void The_reference_lists_every_visible_command_with_its_options_and_the_exit_codes()
    {
        var json = JObject.Parse(ReferenceCommand.Json(Program.Root()));
        Assert.Equal(["validate", "export", "import", "diff"], json["commands"]!.Select(c => (string)c["name"]!));
        Assert.Contains(json["commands"]![2]!["options"]!, o => (string)o["name"]! == "--dry-run" && (bool)o["flag"]!);
        Assert.Equal([0, 1, 2, 3], json["exitCodes"]!.Select(c => (int)c["code"]!));
    }

    [Fact]
    public void Import_puts_a_snippet_after_the_snippets_it_renders_then_layouts_then_templates()
    {
        var items = new[] { ("a-card", 0, new[] { "z-icon" }), ("z-icon", 0, new string[0]), ("brand", 1, new[] { "a-card" }), ("invoice", 2, new[] { "a-card", "brand" }), ("loop-a", 0, new[] { "loop-b" }), ("loop-b", 0, new[] { "loop-a" }) };
        var order = Bracecast.Cli.Commands.ImportCommand.ImportOrder(items, i => i.Item1, i => i.Item2, i => i.Item3).Select(i => i.Item1);
        Assert.Equal(new[] { "z-icon", "a-card", "loop-b", "loop-a", "brand", "invoice" }, order);
    }
}
