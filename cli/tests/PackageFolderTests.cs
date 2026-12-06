using Bracecast.Cli.Packages;
using Bracecast.Packaging;
using Newtonsoft.Json.Linq;

namespace Bracecast.Cli.Tests;

public class PackageFolderTests
{
    private static JObject Fixture(string name) =>
        (JObject)Canonical.Parse(File.ReadAllText(Repo.File("contracts", "examples", "gallery-package", "valid", name + ".json")));

    private static Dictionary<string, byte[]> Snapshot(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllBytes);

    [Fact]
    public void Writes_the_folder_and_reads_it_back_as_the_same_package()
    {
        using var temp = new Repo.Temp();
        var package = Fixture("exported-with-assets");
        var dir = PackageFolder.Write(temp.Path, package);
        Assert.Equal(Path.Combine(temp.Path, "account-summary"), dir);
        Assert.True(File.Exists(Path.Combine(dir, "manifest.json")));
        Assert.True(File.Exists(Path.Combine(dir, "body.typ")));
        Assert.True(File.Exists(Path.Combine(dir, "v4", "body.typ")));
        Assert.Equal(Convert.FromBase64String((string)package["assets"]!["assets/logo.png"]!), File.ReadAllBytes(Path.Combine(dir, "assets", "logo.png")));
        Assert.Equal("{\n  \"root\": {\n    \"columns\": [\n      \"name\"\n    ],\n    \"table\": \"account\"\n  },\n  \"schemaVersion\": \"1.2\"\n}\n", File.ReadAllText(Path.Combine(dir, "query.json")));

        var back = PackageFolder.Read(dir, []);
        Assert.True(JToken.DeepEquals(package["manifest"], back["manifest"]), back["manifest"]!.ToString());
        Assert.True(JToken.DeepEquals(package["assets"], back["assets"]));
        Assert.Empty((JArray)back["labelStocks"]!);
        foreach (var file in ((JObject)package["files"]!).Properties())
        {
            var text = (string)back["files"]![file.Name]!;
            // JSON goes back compact, as Dataverse stores it; the hash reads the same canonical form either way.
            if (file.Name.EndsWith(".json")) Assert.Equal(Canonical.Compact((string)file.Value!), text);
            else Assert.Equal((string)file.Value!, text);
        }
        // The hash the plug-in set still holds on disk: formatting doesn't enter it.
        var version = (JObject)back["manifest"]!["versions"]![0]!;
        Assert.Equal((string)package["manifest"]!["versions"]![0]!["contentHash"]!, (string)version["contentHash"]!);
    }

    [Fact]
    public void Writing_twice_is_byte_identical_and_removes_stale_files()
    {
        using var temp = new Repo.Temp();
        var package = Fixture("labels");
        PackageFolder.Write(temp.Path, package);
        File.WriteAllText(Path.Combine(temp.Path, "contact-address", "stale.txt"), "old");
        var first = Snapshot(temp.Path);
        PackageFolder.Write(temp.Path, package);
        var second = Snapshot(temp.Path);
        Assert.DoesNotContain(Path.Combine("contact-address", "stale.txt"), second.Keys);
        Assert.Equal(first.Keys.Where(k => !k.EndsWith("stale.txt")).OrderBy(k => k), second.Keys.OrderBy(k => k));
        foreach (var (name, bytes) in second) Assert.Equal(first[name], bytes);
        Assert.True(File.Exists(Path.Combine(temp.Path, "label-stocks", "avery-5160.json")));
        Assert.DoesNotContain((byte)'\r', File.ReadAllBytes(Path.Combine(temp.Path, "label-stocks", "avery-5160.json")));
    }

    [Fact]
    public void Reads_label_stocks_from_the_template_or_the_given_folders()
    {
        using var temp = new Repo.Temp();
        var dir = PackageFolder.Write(temp.Path, Fixture("labels"));
        // Beside the template folder, where export writes them.
        Assert.Equal("avery-5160", (string)PackageFolder.Read(dir, [])["labelStocks"]![0]!["key"]!);
        // Elsewhere: found only when named.
        var elsewhere = Path.Combine(temp.Path, "shared");
        Directory.Move(Path.Combine(temp.Path, "label-stocks"), elsewhere);
        Assert.Empty((JArray)PackageFolder.Read(dir, [])["labelStocks"]!);
        Assert.Single((JArray)PackageFolder.Read(dir, [elsewhere])["labelStocks"]!);
        // Inside the template folder, as a folder shared on its own carries them.
        Directory.Move(elsewhere, Path.Combine(dir, "label-stocks"));
        Assert.Single((JArray)PackageFolder.Read(dir, [])["labelStocks"]!);
    }

    [Fact]
    public void Refuses_unsafe_paths_and_bad_keys_before_writing()
    {
        using var temp = new Repo.Temp();
        var package = Fixture("labels");
        ((JObject)package["files"]!)["../escape.typ"] = "x";
        Assert.Throws<InvalidDataException>(() => PackageFolder.Write(temp.Path, package));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
        var badKey = Fixture("labels");
        badKey["manifest"]!["key"] = "Bad Key";
        Assert.Throws<InvalidDataException>(() => PackageFolder.Write(temp.Path, badKey));
        var reserved = Fixture("labels");
        reserved["manifest"]!["key"] = "label-stocks";
        Assert.Throws<InvalidDataException>(() => PackageFolder.Write(temp.Path, reserved));
    }

    [Fact]
    public void A_folder_named_like_the_key_that_is_not_a_template_folder_is_never_deleted()
    {
        using var temp = new Repo.Temp();
        var other = Path.Combine(temp.Path, "contact-address");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "notes.md"), "mine");
        Assert.Throws<InvalidDataException>(() => PackageFolder.Write(temp.Path, Fixture("labels")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(other, "notes.md")));
        File.Delete(Path.Combine(other, "notes.md"));
        PackageFolder.Write(temp.Path, Fixture("labels")); // an empty folder is fine
        Assert.True(File.Exists(Path.Combine(other, "manifest.json")));
    }

    [Fact]
    public void A_bad_stock_key_or_image_leaves_the_existing_folder_untouched()
    {
        using var temp = new Repo.Temp();
        PackageFolder.Write(temp.Path, Fixture("labels"));
        var before = Snapshot(temp.Path);
        var badStock = Fixture("labels");
        badStock["labelStocks"]![0]!["key"] = "Avery 5160";
        Assert.Throws<InvalidDataException>(() => PackageFolder.Write(temp.Path, badStock));
        var badImage = Fixture("labels");
        badImage["manifest"]!["assets"] = new JArray(new JObject { ["key"] = "logo", ["file"] = "assets/logo.png", ["contentType"] = "image/png" });
        badImage["assets"] = new JObject { ["assets/logo.png"] = "not base64!" };
        Assert.Throws<InvalidDataException>(() => PackageFolder.Write(temp.Path, badImage));
        var after = Snapshot(temp.Path);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (name, data) in before) Assert.Equal(data, after[name]);
    }

    [Fact]
    public void Finds_template_folders_under_a_root_and_a_root_that_is_one()
    {
        var starters = Repo.File("gallery", "starters");
        var dirs = PackageFolder.TemplateDirs(starters);
        Assert.Contains(Repo.File("gallery", "starters", "mailing-labels", "contact-address"), dirs);
        Assert.True(dirs.Count >= 3);
        Assert.Equal([Repo.File("gallery", "starters", "mailing-labels", "contact-address")], PackageFolder.TemplateDirs(Repo.File("gallery", "starters", "mailing-labels", "contact-address")));
    }
}
