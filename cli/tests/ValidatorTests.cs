using Bracecast.Cli.Packages;
using Bracecast.Cli.Validate;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Tests;

public class ValidatorTests
{
    private static readonly string Stocks = Repo.File("gallery", "label-stocks");

    public static IEnumerable<object[]> Starters() =>
        PackageFolder.TemplateDirs(Repo.File("gallery", "starters")).Select(d => new object[] { Path.GetRelativePath(Repo.File("gallery", "starters"), d) });

    [Theory]
    [MemberData(nameof(Starters))]
    public void Every_gallery_starter_is_a_valid_package(string starter)
    {
        var problems = Validator.Folder(Repo.File("gallery", "starters", starter), [Stocks]);
        Assert.Empty(problems.Select(p => p.ToString()));
    }

    public static IEnumerable<object[]> Manifests(string kind) =>
        Directory.GetFiles(Repo.File("contracts", "examples", "template-package", kind), "*.json").Select(f => new object[] { Path.GetFileName(f) });

    [Theory]
    [MemberData(nameof(Manifests), "valid")]
    public void Valid_manifest_fixtures_pass(string name)
    {
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(Repo.File("contracts", "examples", "template-package", "valid", name)));
        Assert.Empty(Validator.Manifest(manifest).Select(p => p.ToString()));
    }

    [Theory]
    [MemberData(nameof(Manifests), "invalid")]
    public void Invalid_manifest_fixtures_fail(string name)
    {
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(Repo.File("contracts", "examples", "template-package", "invalid", name)));
        Assert.NotEmpty(Validator.Manifest(manifest));
    }

    private static string Copy(Repo.Temp temp, string starter = "contact-address")
    {
        var dir = Path.Combine(temp.Path, starter);
        Repo.CopyDir(Repo.File("gallery", "starters", "mailing-labels", starter), dir);
        return dir;
    }

    [Fact]
    public void Files_of_an_unexpected_shape_are_problems_not_crashes()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        var layoutPath = Path.Combine(dir, "layout.json");
        var layout = (JObject)Canonical.Parse(File.ReadAllText(layoutPath));
        layout["email"] = "x";
        File.WriteAllText(layoutPath, Canonical.Write(layout));
        Assert.Contains(Validator.Folder(dir, [Stocks]), p => p.File == "layout.json");

        File.WriteAllText(layoutPath, Canonical.Write(JObject.Parse(File.ReadAllText(Repo.File("gallery", "starters", "mailing-labels", "contact-address", "layout.json")))));
        var stocks = Path.Combine(temp.Path, "label-stocks");
        Directory.CreateDirectory(stocks);
        File.WriteAllText(Path.Combine(stocks, "avery-5160.json"), "[1, 2]");
        Assert.Contains(Validator.Folder(dir, []), p => p.File == "label-stocks/avery-5160.json");

        var manifestPath = Path.Combine(dir, "manifest.json");
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
        manifest["schemaVersion"] = new JObject();
        manifest["versions"]![0]!["version"] = "a";
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.NotEmpty(Validator.Folder(dir, [Stocks]));
    }

    [Fact]
    public void An_exported_template_folder_validated_alone_finds_the_stocks_beside_it()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        Repo.CopyDir(Stocks, Path.Combine(temp.Path, "label-stocks"));
        Assert.Empty(Validator.Folder(dir, []));
    }

    [Fact]
    public void Layout_rules_by_kind_and_translation_keys_are_checked()
    {
        var rules = LayoutRules.Check(JObject.Parse("""
            {"blocks":[{"id":"b1","kind":"table"},{"id":"b2","kind":"section","blocks":[{"id":"b3","kind":"typst"}]},{"id":"b4","kind":"text"}],
             "translations":{"EN-us":{"Total":"Total"},"fr":{"Total":"Total"}}}
            """));
        Assert.Contains("Block 'b1' (table) needs 'columns'.", rules);
        Assert.Contains("Block 'b3' (typst) needs 'source'.", rules);
        Assert.DoesNotContain(rules, r => r.Contains("b4"));
        Assert.Contains(rules, r => r.Contains("'EN-us'"));
        Assert.DoesNotContain(rules, r => r.Contains("'fr'"));
    }

    [Fact]
    public void Json_that_is_not_strict_is_reported()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        File.WriteAllText(Path.Combine(dir, "sample-data.json"), "{ \"fullname\": \"x\", // a note\n }");
        Assert.Contains(Validator.Folder(dir, [Stocks]), p => p.File == "sample-data.json" && p.Message.Contains("Not strict JSON"));
    }

    [Fact]
    public void Empty_sample_data_and_schema_files_are_valid_as_export_writes_them()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        File.WriteAllText(Path.Combine(dir, "sample-data.json"), "");
        File.WriteAllText(Path.Combine(dir, "schema.json"), "");
        Assert.Empty(Validator.Folder(dir, [Stocks]));
    }

    [Fact]
    public void A_body_edited_in_code_after_its_layout_is_valid()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        File.AppendAllText(Path.Combine(dir, "body.typ"), "// edited\n");
        Assert.Empty(Validator.Folder(dir, [Stocks]));
    }

    [Fact]
    public void A_content_hash_that_does_not_match_is_reported_and_a_matching_one_is_not()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        var manifestPath = Path.Combine(dir, "manifest.json");
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
        var version = (JObject)manifest["versions"]![0]!;
        version["contentHash"] = new string('0', 64);
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.Contains(Validator.Folder(dir, [Stocks]), p => p.Message.Contains("contentHash"));

        version["contentHash"] = Packaging.PackageHash.ContentHash(version, p => File.ReadAllText(Path.Combine(dir, p)), bound: true);
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.Empty(Validator.Folder(dir, [Stocks]));
    }

    [Fact]
    public void A_missing_file_a_missing_stock_and_a_bad_image_hash_are_reported()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        File.Delete(Path.Combine(dir, "sample-data.json"));
        var problems = Validator.Folder(dir, []);
        Assert.Contains(problems, p => p.File == "sample-data.json" && p.Message.Contains("missing"));
        Assert.Contains(problems, p => p.Message.Contains("avery-5160") && p.Message.Contains("label-stocks"));

        var manifestPath = Path.Combine(dir, "manifest.json");
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
        manifest["assets"] = new JArray(new JObject { ["key"] = "logo", ["file"] = "assets/logo.png", ["contentType"] = "image/png", ["sha256"] = new string('a', 64) });
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.Contains(Validator.Folder(dir, [Stocks]), p => p.File == "assets/logo.png" && p.Message.Contains("missing"));
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        File.WriteAllBytes(Path.Combine(dir, "assets", "logo.png"), [1, 2, 3]);
        Assert.Contains(Validator.Folder(dir, [Stocks]), p => p.File == "assets/logo.png" && p.Message.Contains("sha256"));
    }

    [Fact]
    public void A_newer_major_and_an_unsafe_path_are_reported_and_the_folder_name_is_free()
    {
        using var temp = new Repo.Temp();
        var dir = Copy(temp);
        var manifestPath = Path.Combine(dir, "manifest.json");
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
        manifest["schemaVersion"] = "2.0";
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.Contains(Validator.Folder(dir, [Stocks]), p => p.Message.Contains("schemaVersion"));

        manifest["schemaVersion"] = "1.4";
        manifest["versions"]![0]!["sampleData"] = "../sample-data.json";
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.NotEmpty(Validator.Folder(dir, [Stocks]));

        manifest["versions"]![0]!["sampleData"] = "sample-data.json";
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        var renamed = Path.Combine(temp.Path, "other-name"); // gallery starters live in <category>/<name> folders: the key is in the manifest
        Directory.Move(dir, renamed);
        Assert.Empty(Validator.Folder(renamed, [Stocks]));
    }
}

/// <summary>Email snippets, a layout and a template that uses them, written as package folders.</summary>
internal static class EmailParts
{
    public const string Button = "<mj-button href=\"{{ url }}\">{{ label }}</mj-button>";
    public const string Layout = "<mjml><mj-body>{{ content }}</mj-body></mjml>";
    public const string Host = "<mj-section><mj-column>{% render 'brand-button', label: 'Pay', url: data.link %}</mj-column></mj-section>";

    /// <summary>One unbound email package folder under root; role null for a template, which gets a subject.</summary>
    public static string Write(string root, string key, string? role, string body, string? frame = null, string[]? uses = null, JObject? schema = null)
    {
        var dir = Path.Combine(root, key);
        Directory.CreateDirectory(dir);
        var version = new JObject
        {
            ["version"] = 1,
            ["status"] = "published",
            ["body"] = "body.liquid",
            ["schema"] = "schema.json",
            ["sampleData"] = "sample-data.json",
            ["batchLayout"] = "perRecord",
            ["locale"] = new JObject { ["kind"] = "fixed", ["value"] = "en-US" },
            ["timeZone"] = new JObject { ["kind"] = "fixed", ["value"] = "America/Toronto" },
            ["engine"] = new JObject { ["typst"] = "0.15.1", ["brc"] = "1.2.0" },
        };
        if (role == null)
        {
            version["subject"] = "subject.liquid";
            File.WriteAllText(Path.Combine(dir, "subject.liquid"), "Your invoice");
        }
        if (frame != null) version["frame"] = frame;
        if (uses != null) version["uses"] = new JArray(uses);
        var manifest = new JObject
        {
            ["schemaVersion"] = "1.6",
            ["key"] = key,
            ["name"] = key,
            ["outputType"] = "email",
            ["binding"] = new JObject { ["mode"] = "unbound" },
            ["versions"] = new JArray(version),
        };
        if (role != null) manifest["role"] = role;
        File.WriteAllText(Path.Combine(dir, "manifest.json"), Canonical.Write(manifest));
        File.WriteAllText(Path.Combine(dir, "body.liquid"), body);
        File.WriteAllText(Path.Combine(dir, "schema.json"), Canonical.Write(schema ?? new JObject { ["type"] = "object" }));
        File.WriteAllText(Path.Combine(dir, "sample-data.json"), "{}");
        return dir;
    }

    /// <summary>brand-button (a snippet with a required and an optional parameter), brand-layout, and invoice-sent using both.</summary>
    public static void WriteAll(string root)
    {
        var buttonSchema = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["data"] = new JObject { ["type"] = "object" },
                ["lang"] = new JObject { ["type"] = "string" },
                ["label"] = new JObject { ["type"] = "string", ["description"] = "The button’s text." },
                ["url"] = new JObject { ["type"] = "string" },
            },
            ["required"] = new JArray("label"),
        };
        Write(root, "brand-button", "snippet", Button, schema: buttonSchema);
        Write(root, "brand-layout", "layout", Layout);
        Write(root, "invoice-sent", null, Host, "brand-layout", ["brand-button", "brand-layout"]);
    }
}

public class EmailPartsValidatorTests
{
    private static List<string> Problems(string dir) => Validator.Folder(dir, []).Select(p => p.ToString()).ToList();

    [Fact]
    public void Snippets_and_layouts_need_no_subject_and_a_host_lists_what_it_uses()
    {
        using var temp = new Repo.Temp();
        EmailParts.WriteAll(temp.Path);
        foreach (var key in new[] { "brand-button", "brand-layout", "invoice-sent" }) Assert.Empty(Problems(Path.Combine(temp.Path, key)));
    }

    [Fact]
    public void Uses_that_differ_from_the_body_and_frame_are_reported()
    {
        using var temp = new Repo.Temp();
        // Not sorted, then missing the frame, then missing a rendered snippet, then listing one nothing renders.
        Assert.Contains(Problems(EmailParts.Write(temp.Path, "a", null, EmailParts.Host, "brand-layout", ["brand-layout", "brand-button"])), p => p.Contains("uses is brand-layout, brand-button"));
        Assert.Contains(Problems(EmailParts.Write(temp.Path, "b", null, EmailParts.Host, "brand-layout", ["brand-button"])), p => p.Contains("must list its frame 'brand-layout'"));
        Assert.Contains(Problems(EmailParts.Write(temp.Path, "c", null, EmailParts.Host)), p => p.Contains("uses is none, but its body and frame use brand-button"));
        Assert.Contains(Problems(EmailParts.Write(temp.Path, "d", null, "<p>Hi</p>", uses: ["brand-button"])), p => p.Contains("its body and frame use none"));
        // A render inside a Liquid comment isn't used; one in a {% liquid %} tag is.
        Assert.Empty(Problems(EmailParts.Write(temp.Path, "e", null, "{% comment %}{% render 'old' %}{% endcomment %}{% liquid\n  render 'brand-button'\n%}", uses: ["brand-button"])));
        Assert.Contains(Problems(EmailParts.Write(temp.Path, "f", null, "{% render 'Bad_Key' %}")), p => p.Contains("'Bad_Key', which isn't a snippet key"));
    }

    [Fact]
    public void A_snippet_or_layout_is_an_unbound_email_without_a_frame()
    {
        using var temp = new Repo.Temp();
        Assert.Contains(Problems(EmailParts.Write(temp.Path, "a", "snippet", "x", "brand-layout", ["brand-layout"])), p => p.Contains("a snippet can't go into a layout"));
        var bound = EmailParts.Write(temp.Path, "b", "layout", EmailParts.Layout);
        var manifestPath = Path.Combine(bound, "manifest.json");
        var manifest = (JObject)Canonical.Parse(File.ReadAllText(manifestPath));
        manifest["binding"] = new JObject { ["mode"] = "bound", ["table"] = "account" };
        File.WriteAllText(manifestPath, Canonical.Write(manifest));
        Assert.Contains(Validator.Manifest(manifest), p => p.Message.Contains("A layout is an unbound email"));
        manifest["binding"] = new JObject { ["mode"] = "unbound" };
        manifest["outputType"] = "text";
        Assert.Contains(Validator.Manifest(manifest), p => p.Message.Contains("A layout is an unbound email"));
        manifest.Remove("role");
        manifest["versions"]![0]!["uses"] = new JArray("x");
        Assert.Contains(Validator.Manifest(manifest), p => p.Message.Contains("only an email can have"));
    }

    [Fact]
    public void Rendered_keys_are_read_as_the_plugins_read_them()
    {
        Assert.Equal(["a", "b", "c"], Validator.RenderedKeys("{% render 'a' %}{%- render \"b\", x: 1 -%}{% render 'a' %}{% # render 'z' %}{% liquid\nrender 'c'\n%}"));
    }
}
