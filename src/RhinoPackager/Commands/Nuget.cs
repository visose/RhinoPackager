using System.IO.Compression;
using System.Xml.Linq;
using NuGet.Versioning;
using static RhinoPackager.Util;

namespace RhinoPackager.Commands;

public class Nuget(Props props, string project, string? targets = null, string? certPath = null) : ICommand
{
    const string Output = "artifacts/Nuget";

    public Task Run(CommandContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        var version = NuGetVersion.Parse(props.GetVersion());
        if (certPath is not null && !File.Exists(certPath))
            throw new FileNotFoundException($"Signing certificate not found: {certPath}", certPath);

        var password = certPath is null ? null : GetSecret("CERTPASS");
        var key = context.Publish ? GetSecret("NUGET_KEY") : null;

        using StagingDirectory staging = new(Output);
        Pack(context, staging.Folder);
        string package = staging.GetPackage("*.nupkg", excludeSuffix: ".symbols.nupkg");
        ValidatePackage(package, version);

        if (certPath is not null && password is not null)
        {
            ProcessRunner.RunTool("dotnet",
                ["nuget", "sign", package, "--certificate-path", Path.GetFullPath(certPath),
                    "--certificate-password", password, "--timestamper", "http://timestamp.digicert.com"],
                secret: password);
        }

        // Commit local files first. Push from staging so the CLI only sees symbols from this build.
        foreach (var extension in new[] { ".snupkg", ".symbols.nupkg" })
        {
            var symbols = Path.ChangeExtension(package, extension);
            if (File.Exists(symbols))
                staging.Save(symbols, keepSource: context.Publish);
        }
        staging.Save(package, keepSource: context.Publish);

        if (key is not null)
        {
            ProcessRunner.RunTool("dotnet",
                ["nuget", "push", package, "--api-key", key, "--source", "https://api.nuget.org/v3/index.json"],
                secret: key);
        }

        return Task.CompletedTask;
    }

    void Pack(CommandContext context, string folder)
    {
        List<string> arguments = ["pack", project, "--output", folder];
        AddDotnetDefaults(arguments, context);

        if (targets is not null)
        {
            string[] frameworks = targets.Split(';', StringSplitOptions.TrimEntries);
            if (frameworks.Any(t => t.Length == 0 || t.IndexOfAny(['"', ',', '=']) >= 0))
                throw new ArgumentException("Expected a semicolon-separated list of target frameworks.");

            // Override both properties so build and pack agree regardless of the project's defaults.
            arguments.Add(frameworks.Length == 1 ? $"-p:TargetFramework={frameworks[0]}" : "-p:TargetFramework=");
            arguments.Add($"-p:TargetFrameworks=\"{string.Join(';', frameworks)}\"");
        }

        ProcessRunner.RunTool("dotnet", arguments);
    }

    static void ValidatePackage(string path, NuGetVersion expected)
    {
        using var archive = ZipFile.OpenRead(path);
        var spec = archive.Entries.Single(entry => entry.Name == entry.FullName
            && entry.Name.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        using var stream = spec.Open();
        var root = XElement.Load(stream);
        var ns = root.Name.Namespace;
        var version = root.Element(ns + "metadata")?.Element(ns + "version")?.Value;
        if (!NuGetVersion.TryParse(version, out var actual) || actual != expected)
            throw new InvalidDataException($"Expected version {expected}, found '{version}' in {spec.Name}.");
    }
}
