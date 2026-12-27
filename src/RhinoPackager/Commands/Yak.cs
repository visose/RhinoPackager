using System.Text.RegularExpressions;
using static RhinoPackager.Util;

namespace RhinoPackager.Commands;

public partial class Yak(
    Props props, string sourceFolder, string[] tags, string[]? exclude = null, bool publish = true) : ICommand
{
    const string Output = "artifacts/yak";

    [GeneratedRegex(@"\A(?:rh[0-9]+(?:_[0-9]+)?|any)-(?:win|mac|any)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DistributionTag { get; }

    readonly Regex[] _exclusions = [.. (exclude ?? []).Select(CreateExclusion)];

    public async Task Run(CommandContext context)
    {
        var source = GetSourceFolder(sourceFolder);
        if (IsWithin(source.FullName, Output) || IsWithin(Output, source.FullName))
            throw new ArgumentException($"Yak source and output folders overlap: {source.FullName} and {Output}.");

        string[] packages = [.. tags.Select(tag => GetPackageFileName(props, tag))];
        if (packages.Length == 0 || packages.Distinct(StringComparer.Ordinal).Count() != packages.Length)
            throw new ArgumentException("Expected one or more distinct Yak distribution tags.");

        YakManifest manifest = new(props);
        var inputs = GetInputs(source);
        if (!inputs.Keys.Contains(manifest.Icon, StringComparer.Ordinal))
            throw new FileNotFoundException($"Yak icon is missing or excluded: {manifest.Icon}", manifest.Icon);

        string yak = await YakTool.GetPath();
        using StagingDirectory staging = new(Output);
        foreach (var (relative, file) in inputs)
        {
            string path = Path.Combine(staging.Folder, relative);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var copy = file.CopyTo(path);
            if (OperatingSystem.IsWindows() && copy.IsReadOnly)
                copy.IsReadOnly = false;
        }

        manifest.Save(staging.Folder);
        ProcessRunner.RunTool(yak, ["build"], staging.Folder);
        var built = staging.GetPackage("*.yak");

        for (int i = 0; i < packages.Length; i++)
            staging.Save(built, packages[i], keepSource: i < packages.Length - 1);

        if (publish && context.Publish)
        {
            var token = Environment.GetEnvironmentVariable("YAK_TOKEN");
            foreach (var file in packages)
                ProcessRunner.RunTool(yak, ["push", file], Output, yakToken: token);
        }
    }

    public static string GetPackageFileName(Props props, string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        if (!DistributionTag.IsMatch(tag))
            throw new ArgumentException($"Invalid Yak distribution tag: '{tag}'.", nameof(tag));

        string name = $"{props.GetName()}-{props.GetVersion()}-{tag}.yak".ToLowerInvariant();
        if (name.IndexOfAny(['/', '\\', ':']) >= 0 || name.StartsWith('-'))
            throw new ArgumentException($"Invalid Yak package filename: {name}.");

        return name;
    }

    static bool IsWithin(string parent, string path)
    {
        var relative = Path.GetRelativePath(parent, path);
        return !Path.IsPathRooted(relative) && relative != ".."
            && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
    }

    Dictionary<string, FileInfo> GetInputs(DirectoryInfo source)
    {
        Dictionary<string, FileInfo> inputs = new(StringComparer.OrdinalIgnoreCase);
        foreach (var item in source.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            RejectLink(item);
            if (item is not FileInfo file)
                continue;

            var relative = Path.GetRelativePath(source.FullName, file.FullName).Replace(Path.DirectorySeparatorChar, '/');
            if (_exclusions.Any(pattern => pattern.IsMatch(relative)))
                continue;

            if (relative.Equals("manifest.yml", StringComparison.OrdinalIgnoreCase)
                || relative.Equals("manifest.yaml", StringComparison.OrdinalIgnoreCase)
                || relative.EndsWith(".yak", StringComparison.OrdinalIgnoreCase)
                || relative.IndexOfAny(['\\', ':']) >= 0)
            {
                throw new InvalidDataException($"Unexpected Yak input '{relative}'. Exclude it from the package.");
            }

            if (!inputs.TryAdd(relative, file))
                throw new InvalidDataException($"Duplicate Yak input: {relative}");
        }

        return inputs;
    }

    static Regex CreateExclusion(string pattern)
    {
        const string prefix = "regex:";
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        pattern = pattern.Trim();
        var expression = pattern.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? pattern[prefix.Length..]
            : GlobToRegex(pattern.Replace('\\', '/'));
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        return new(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    }

    static string GlobToRegex(string pattern)
    {
        // A bare filename matches at any depth. **/ also matches zero directories.
        string start = pattern.Contains('/') ? @"\A" : @"(?:\A|/)";
        var glob = Regex.Escape(pattern)
            .Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal);
        return start + glob + @"\z";
    }
}
