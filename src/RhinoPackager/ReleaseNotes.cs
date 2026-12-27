using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace RhinoPackager;

sealed class ReleaseNotes
{
    public required string Version { get; init; }
    public required string[] Changes { get; init; }

    public static string? Load(string? releaseFile, string version)
    {
        if (releaseFile is null)
            return null;

        Dictionary<string, string[]> versions = new(StringComparer.Ordinal);
        foreach (var note in Read(releaseFile))
        {
            if (note is null || string.IsNullOrWhiteSpace(note.Version))
                throw new InvalidDataException($"Missing release version in {releaseFile}.");
            if (!versions.TryAdd(note.Version, note.Changes))
                throw new InvalidDataException($"Duplicate version '{note.Version}' in {releaseFile}.");
            if (note.Changes is not { Length: > 0 } || note.Changes.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException($"Missing or empty changes for version '{note.Version}' in {releaseFile}.");
        }

        if (!versions.TryGetValue(version, out var changes))
            throw new InvalidDataException($"Release notes for version '{version}' were not found in {releaseFile}.");

        var bullets = string.Join(Environment.NewLine, changes.Select(change => $" - {change}"));
        return $"Changes in {version}:{Environment.NewLine}{bullets}{Environment.NewLine}";
    }

    static ReleaseNotes[] Read(string releaseFile)
    {
        using var file = File.OpenText(releaseFile);
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .WithEnforceNullability()
            .WithEnforceRequiredMembers()
            .Build();

        try
        {
            return deserializer.Deserialize<ReleaseNotes[]>(file)
                ?? throw new InvalidDataException($"Empty release notes file: {releaseFile}.");
        }
        catch (YamlException ex)
        {
            throw new InvalidDataException($"Invalid YAML in {releaseFile} at {ex.Start}: {ex.Message}", ex);
        }
    }
}
