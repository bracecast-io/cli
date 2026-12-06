namespace Bracecast.Cli.Tests;

/// <summary>Paths in the repository, found from the test binary's folder.</summary>
internal static class Repo
{
    public static readonly string Root = Find();

    public static string File(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(Path.Combine(dir.FullName, "contracts", "versions.json"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("The repository root (contracts/versions.json) wasn't found above " + AppContext.BaseDirectory);
    }

    /// <summary>A fresh temp folder, deleted when disposed.</summary>
    public sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("brc-cli-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    public static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = System.IO.Path.Combine(to, System.IO.Path.GetRelativePath(from, file));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            System.IO.File.Copy(file, target);
        }
    }
}
