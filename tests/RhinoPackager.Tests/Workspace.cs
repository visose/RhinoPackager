namespace RhinoPackager.Tests;

// Commands use the current directory and environment, both shared by the entire test process.
[NonParallelizable, FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public abstract class Workspace
{
    protected static readonly CommandContext DryRun = new(new(false, "Release"));
    protected static readonly CommandContext Publish = new(new(true, "Release"));
    protected static string ChildProcess => Path.Combine(AppContext.BaseDirectory,
        OperatingSystem.IsWindows() ? "RhinoPackager.Tests.exe" : "RhinoPackager.Tests");

    readonly Dictionary<string, string?> _environment = [];
    readonly string _previous = Environment.CurrentDirectory;
    readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("RhinoPackager-");

    [SetUp]
    public void SetUp() => Environment.CurrentDirectory = _root.FullName;

    [TearDown]
    public void TearDown()
    {
        foreach (var (key, value) in _environment)
            Environment.SetEnvironmentVariable(key, value);

        Environment.CurrentDirectory = _previous;
        _root.Delete(recursive: true);
    }

    protected void SetVariable(string name, string? value)
    {
        _ = _environment.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    protected static void WriteFile(string path, string contents)
    {
        FileInfo file = new(path);
        file.Directory!.Create();
        File.WriteAllText(file.FullName, contents);
    }

    protected static Props CreateProps(string extra = "")
    {
        File.WriteAllText("Package.props", $"""
            <Project>
              <PropertyGroup>
                <Product>Example</Product>
                <Version>1.0.0</Version>
                <Authors>One; Two</Authors>
                <Description>Example plug-in.</Description>
                <PackageProjectUrl>https://example.com</PackageProjectUrl>
                <PackageTags>Rhino;Grasshopper</PackageTags>
                <Icon>icon.png</Icon>
                {extra}
              </PropertyGroup>
            </Project>
            """);
        return new("Package.props");
    }
}
