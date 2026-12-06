using Bracecast.Cli.Packages;
using Bracecast.Packaging;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Tests;

public class CanonicalTests
{
    [Fact]
    public void Writes_sorted_keys_two_spaces_lf_and_a_trailing_newline_keeping_non_ascii()
    {
        var text = Canonical.Write(Canonical.Parse("{\"b\": [ {\"z\": 1, \"a\": \"é\"} ], \"a\": null, \"effectiveFrom\": \"2026-11-01T00:00:00Z\"}"));
        Assert.Equal("{\n  \"a\": null,\n  \"b\": [\n    {\n      \"a\": \"é\",\n      \"z\": 1\n    }\n  ],\n  \"effectiveFrom\": \"2026-11-01T00:00:00Z\"\n}\n", text);
        Assert.DoesNotContain("\r", text);
        Assert.Equal(text, Canonical.Write(Canonical.Parse(text)));
    }

    [Fact]
    public void Long_decimals_survive_rewriting_and_compacting()
    {
        const string sample = "{\"amount\":922337203685477.5807,\"rate\":0.1}";
        Assert.Contains("922337203685477.5807", Canonical.Rewrite(sample));
        Assert.Equal(sample, Canonical.Compact(Canonical.Rewrite(sample)));
        // The hash reads both forms alike, so the import still sees the same content.
        Assert.Equal(PackageHash.CanonicalJson(sample), PackageHash.CanonicalJson(Canonical.Rewrite(sample)));
    }

    [Fact]
    public void Json_files_keep_their_numbers_exactly_as_written()
    {
        const string sample = "{\"e\":1e-30,\"d\":1.5e40,\"c\":10.00,\"b\":-0.0,\"a\":922337203685477.5807}";
        Assert.Equal("{\n  \"a\": 922337203685477.5807,\n  \"b\": -0.0,\n  \"c\": 10.00,\n  \"d\": 1.5e40,\n  \"e\": 1e-30\n}\n", Canonical.Rewrite(sample));
        Assert.Equal(PackageHash.CanonicalJson(sample), Canonical.Compact(Canonical.Rewrite(sample)));
        Assert.Equal(Canonical.Rewrite(sample), Canonical.Rewrite(Canonical.Rewrite(sample)));
    }

    [Fact]
    public void Rewrite_leaves_text_that_is_not_json_alone()
    {
        Assert.Equal("= Hi\n", Canonical.Rewrite("= Hi\n"));
        Assert.Equal("{\n  \"a\": 1\n}\n", Canonical.Rewrite("{\"a\":1}"));
    }

    [Fact]
    public void Content_hash_matches_the_plug_ins_vectors_and_ignores_formatting()
    {
        // The same vectors as dataverse/plugins.tests/PackagesTests.cs, computed in Python from the contract's rule.
        var version = (JObject)Canonical.Parse("""
            {"version":1,"status":"draft","body":"body.typ","query":"query.json","schema":"schema.json","sampleData":"sample-data.json",
             "batchLayout":"perRecord","locale":{"kind":"fixed","value":"en-US"},"timeZone":{"kind":"caller"},"engine":{"typst":"0.15.1","brc":"1.2.0"}}
            """);
        var files = new Dictionary<string, string>
        {
            ["body.typ"] = "= Hi\r\n",
            ["query.json"] = "{ \"a\": 1,\n \"b\": [1, 2] }\n",
            ["sample-data.json"] = "{}\n",
            ["schema.json"] = "{\"type\":\"object\"}\n",
        };
        Assert.Equal("7f86dcd8f03799d8141cec30dab40625287a4ae617c1a89582fd2b3860073461", PackageHash.ContentHash(version, p => files[p], bound: true));
        Assert.Equal("05a4564acf8a77c8f382f8adcbec457f5bd08cb22a01264077b8c13bc515f637", PackageHash.ContentHash(version, p => files[p], bound: false));
        files["query.json"] = Canonical.Rewrite(files["query.json"]);
        Assert.Equal("7f86dcd8f03799d8141cec30dab40625287a4ae617c1a89582fd2b3860073461", PackageHash.ContentHash(version, p => files[p], bound: true));
    }

    [Fact]
    public void Versions_accepts_the_current_and_previous_major_only()
    {
        Assert.True(Versions.Accepts("template-package", Versions.CurrentOf("template-package")));
        Assert.True(Versions.Accepts("template-package", "1.0"));
        Assert.False(Versions.Accepts("template-package", "2.0"));
        Assert.False(Versions.Accepts("template-package", "0.9"));
        Assert.False(Versions.Accepts("template-package", "1"));
        Assert.False(Versions.Accepts("template-package", null));
        Assert.Throws<ArgumentException>(() => Versions.CurrentOf("no-such-contract"));
    }
}
