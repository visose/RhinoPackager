using System.IO.Compression;
using static RhinoPackager.Util;

namespace RhinoPackager.Commands;

public class Zip(string targetPath, string sourceFolder, string[] files) : ICommand
{
    public Task Run(CommandContext context)
    {
        if (files.Length == 0)
            throw new ArgumentException("At least one ZIP entry is required.");

        FileInfo target = new(targetPath);
        var source = GetSourceFolder(sourceFolder);
        Dictionary<string, string> entries = new(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            string entry = file.Replace('\\', '/');
            string path = GetInput(source.FullName, entry);
            if (path.Equals(target.FullName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The ZIP output cannot also be an input.");
            if (!entries.TryAdd(entry, path))
                throw new ArgumentException($"Duplicate ZIP entry: {entry}");
        }

        using StagingDirectory staging = new(target.DirectoryName ?? throw new ArgumentException("Invalid ZIP output."));
        var temporary = Path.Combine(staging.Folder, target.Name);
        using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
        {
            foreach (var (entry, path) in entries)
                _ = archive.CreateEntryFromFile(path, entry);
        }

        staging.Save(temporary);
        return Task.CompletedTask;
    }

    static string GetInput(string path, string entry)
    {
        var parts = entry.Split('/');
        if (entry.Contains(':') || parts.Any(part => part is "" or "." or ".."))
            throw new ArgumentException($"Expected a relative ZIP entry: {entry}");

        foreach (var part in parts.AsSpan(..^1))
        {
            path = Path.Combine(path, part);
            _ = GetSourceFolder(path);
        }

        FileInfo file = new(Path.Combine(path, parts[^1]));
        if (!file.Exists)
            throw new FileNotFoundException($"ZIP input not found: {file.FullName}", file.FullName);
        RejectLink(file);
        return file.FullName;
    }
}
