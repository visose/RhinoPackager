namespace RhinoPackager;

// Build in an empty directory on the output volume. Only completed packages leave it.
sealed class StagingDirectory(string destination) : IDisposable
{
    readonly DirectoryInfo _directory = Directory.CreateDirectory(Path.Combine(destination, Path.GetRandomFileName()));

    public string Folder => _directory.FullName;

    public string GetPackage(string pattern, string? excludeSuffix = null)
    {
        var files = Directory.EnumerateFiles(Folder, pattern)
            .Where(file => excludeSuffix is null || !file.EndsWith(excludeSuffix, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        return files is [var package] ? package
            : throw new InvalidOperationException($"Expected one {pattern} package, found {files.Length}.");
    }

    public void Save(string source, string? name = null, bool keepSource = false)
    {
        string target = Path.Combine(destination, name ?? Path.GetFileName(source));
        if (keepSource)
        {
            var copy = Path.Combine(Folder, Path.GetRandomFileName());
            File.Copy(source, copy);
            source = copy;
        }

        File.Move(source, target, overwrite: true);
        Util.Log($"Created {target}");
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
