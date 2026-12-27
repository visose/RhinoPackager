using System.Text.Json;

namespace RhinoPackager;

public static class Util
{
    static bool IsCI => Environment.GetEnvironmentVariable("CI") is { } value
        && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    public static void Log(string? text)
    {
        if (text is not null)
            Console.WriteLine(text);
    }

    public static void AddDotnetDefaults(List<string> arguments, CommandContext context)
    {
        arguments.AddRange(["--configuration", context.Configuration, "--nologo"]);

        if (IsCI)
            arguments.Add("-p:ContinuousIntegrationBuild=true");
    }

    public static string GetSecret(string key)
    {
        const string localSecrets = "secrets.json";
        string? value = Environment.GetEnvironmentVariable(key);
        if (value is null && !IsCI && File.Exists(localSecrets))
        {
            using var file = File.OpenRead(localSecrets);
            using var doc = JsonDocument.Parse(file);
            if (doc.RootElement.TryGetProperty(key, out var property))
                value = property.GetString();
        }

        return !string.IsNullOrWhiteSpace(value) ? value
            : throw new InvalidOperationException($"Secret '{key}' is missing or empty. Set the {key} environment variable.");
    }

    internal static DirectoryInfo GetSourceFolder(string path)
    {
        DirectoryInfo folder = new(path);
        if (!folder.Exists)
            throw new DirectoryNotFoundException($"Source folder not found: {folder.FullName}");

        RejectLink(folder);
        return folder;
    }

    internal static void RejectLink(FileSystemInfo entry)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException($"Package input cannot be a symbolic link or junction: {entry.FullName}");
    }
}
