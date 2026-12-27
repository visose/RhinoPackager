using System.IO.Compression;
using RhinoPackager.Commands;

namespace RhinoPackager.Tests;

public class NugetTests : Workspace
{
    const string Project = "plugin/Plugin.csproj";
    const string Package = "artifacts/Nuget/Custom.Name.1.0.0.nupkg";

    [TestCase("TargetFramework", "snupkg")]
    [TestCase("TargetFrameworks", "symbols.nupkg")]
    public async Task PacksMultipleFrameworksAndSymbolsFromTheCurrentBuildOnly(string property, string format)
    {
        var props = CreateProject(version: "1.0.0+build.5", property: property, symbolFormat: format);
        WriteFile("artifacts/Nuget/Other.1.0.0.nupkg", "other");
        WriteFile("artifacts/Nuget/Other.1.0.0.snupkg", "unrelated");
        File.WriteAllText("Directory.Build.targets", """
            <Project>
              <Target Name="ExtraOutput" AfterTargets="Pack">
                <WriteLinesToFile File="$(PackageOutputPath)/Other.1.0.0.snupkg" Lines="unexpected" />
              </Target>
            </Project>
            """);

        Nuget command = new(props, Project, targets: "net10.0-windows; net10.0");
        await command.Run(DryRun);

        using var package = ZipFile.OpenRead(Package);
        Assert.That(package.GetEntry("lib/net10.0-windows7.0/Plugin.dll"), Is.Not.Null);
        Assert.That(package.GetEntry("lib/net10.0/Plugin.dll"), Is.Not.Null);
        Assert.That(File.Exists(Path.ChangeExtension(Package, format)), Is.True);
        Assert.That(File.ReadAllText("artifacts/Nuget/Other.1.0.0.nupkg"), Is.EqualTo("other"));
        Assert.That(File.ReadAllText("artifacts/Nuget/Other.1.0.0.snupkg"), Is.EqualTo("unrelated"));
        Assert.That(Directory.GetDirectories("artifacts/Nuget"), Is.Empty);
    }

    [TestCase("TargetFramework", "net10.0-windows")]
    [TestCase("TargetFrameworks", "net10.0;net10.0-windows")]
    public async Task PacksOnlyTheRequestedFramework(string property, string targets)
    {
        var props = CreateProject(property: property, targets: targets);
        Nuget command = new(props, Project, targets: "net10.0");
        await command.Run(DryRun);

        using var package = ZipFile.OpenRead(Package);
        Assert.That(package.Entries.Where(e => e.Name == "Plugin.dll").Select(e => e.FullName),
            Is.EqualTo(["lib/net10.0/Plugin.dll"]));
    }

    [Test]
    public void FailedSigningRedactsThePasswordAndDoesNotLeaveAnUnsignedPackage()
    {
        const string password = "test certificate password";
        SetVariable("CERTPASS", password);
        File.WriteAllText("invalid.pfx", "not a certificate");
        Nuget command = new(CreateProject(), Project, certPath: "invalid.pfx");

        var previous = Console.Out;
        using StringWriter log = new();
        try
        {
            Console.SetOut(log);
            Assert.That(() => command.Run(DryRun), Throws.InvalidOperationException
                .With.Message.Contains("nuget sign").And.Message.Not.Contains(password));
        }
        finally
        {
            Console.SetOut(previous);
        }

        Assert.That(log.ToString(), Does.Contain("--certificate-password \"...\"").And.Not.Contain(password));
        Assert.That(Directory.EnumerateFileSystemEntries("artifacts/Nuget"), Is.Empty);
    }

    [Test]
    public void MissingPublishKeyFailsBeforePack()
    {
        SetVariable("NUGET_KEY", null);
        Nuget command = new(CreateProps(), "missing.csproj");
        Assert.That(() => command.Run(Publish), Throws.InvalidOperationException.With.Message.Contains("NUGET_KEY"));
        Assert.That(Directory.Exists("artifacts"), Is.False);
    }

    [Test]
    public void WrongVersionLeavesPreviousPackagesUntouched()
    {
        var props = CreateProject(version: "2.0.0");
        props.Set("Version", "1.0.0");
        WriteFile(Package, "previous");

        Nuget command = new(props, Project);
        Assert.That(() => command.Run(DryRun), Throws.TypeOf<InvalidDataException>().With.Message.Contains("2.0.0"));
        Assert.That(File.ReadAllText(Package), Is.EqualTo("previous"));
        Assert.That(Directory.GetFiles("artifacts/Nuget"), Has.Length.EqualTo(1));
    }

    [Test]
    public void NonPackableProjectCannotReuseAnOldPackage()
    {
        var props = CreateProject(packable: false);
        WriteFile(Package, "previous");

        Nuget command = new(props, Project);
        Assert.That(() => command.Run(DryRun), Throws.InvalidOperationException.With.Message.Contains("found 0"));
    }

    static Props CreateProject(string version = "1.0.0", bool packable = true,
        string property = "TargetFramework", string targets = "net10.0", string symbolFormat = "snupkg")
    {
        File.WriteAllText("Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <PackageId>Custom.Name</PackageId>
                <NuGetAudit>false</NuGetAudit>
                <RestoreSources>$(MSBuildThisFileDirectory)</RestoreSources>
              </PropertyGroup>
            </Project>
            """);
        WriteFile(Project, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <Version>{version}</Version>
                <{property}>{targets}</{property}>
                <IsPackable>{packable}</IsPackable>
                <IncludeSymbols>true</IncludeSymbols>
                <SymbolPackageFormat>{symbolFormat}</SymbolPackageFormat>
              </PropertyGroup>
            </Project>
            """);
        WriteFile("plugin/Plugin.cs", "public class Plugin { }");
        return new(Project);
    }
}
