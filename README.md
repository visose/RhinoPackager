# RhinoPackager

[![License](https://img.shields.io/github/license/visose/rhinopackager?style=flat-square)](https://github.com/visose/RhinoPackager/blob/master/LICENSE)
[![Repo stars](https://img.shields.io/github/stars/visose/rhinopackager?style=flat-square)](https://github.com/visose/RhinoPackager)
[![NuGet package](https://img.shields.io/nuget/v/rhinopackager?style=flat-square)](https://www.nuget.org/packages/RhinoPackager)
[![Sponsor](https://img.shields.io/badge/sponsor-gray?style=flat-square&logo=GitHub-Sponsors)](https://github.com/sponsors/visose)

Build and publish Rhino and Grasshopper plug-ins from a .NET 10 console project.
Reference the `RhinoPackager` NuGet package and add the commands you need.

```csharp
using RhinoPackager;
using RhinoPackager.Commands;

var app = App.Create(args);
Props props = new("src/Package.props");
Github github = new("owner", "Example");

app.Add(
    new CheckVersion(props, github),
    new Test("tests/Example.Tests/Example.Tests.csproj"),
    new Build("src/Example/Example.csproj", arguments: ["--output", "artifacts/plugin"]),
    new Yak(props, "artifacts/plugin", ["rh8_21-any"], exclude: ["*.pdb", "*.deps.json"]),
    new Release(props, github, notesFile: "RELEASE"));

return await app.Run();
```

Run from the repository root. Commands run in order and stop at the first error.

```sh
dotnet run --project build/Example.Build
```

The default is a local Release build. Pass `-- --configuration Debug` for Debug or
`-- --publish` to publish. Both `--dry-run` and `--no-publish` explicitly disable publishing.

## Packaging

`Props` reads literal MSBuild properties, without evaluating imports or conditions.
Define each property once. Yak requires `Product`, `Version`, `Authors`, `Description`,
`PackageProjectUrl`, `PackageTags`, and `Icon` or `PackageIcon`. Separate authors and tags
with semicolons. Include the icon in the source folder with matching capitalization.

- `Yak` writes to `artifacts/yak`. It uses Rhino 8's Yak on Windows and downloads a
  checksum-verified CLI on Linux x64. Override with `YAK_PATH`. Exclusions accept globs
  and `regex:` patterns against paths with forward slashes.
- `Nuget` writes to `artifacts/Nuget`. The package version must match `Version`.
  Set `targets` to override the project's frameworks with a semicolon-separated list.
- `Zip` takes relative file names. Archive inputs cannot contain links or junctions.

For release notes, point `ReleaseNotes` (Yak) and `notesFile` (GitHub) at the same YAML
file. Each version needs one entry with at least one change.

```yaml
- version: 1.2.0
  changes:
    - Added support for Rhino 9.
```

## Publishing

Use `GITHUB_TOKEN` for GitHub, `NUGET_KEY` for NuGet, and `YAK_TOKEN` for Yak in CI.
Signing with `certPath` requires `CERTPASS` even locally. Outside CI, an untracked
`secrets.json` can supply missing GitHub, NuGet and signing credentials.

Set `publish: false` on `Yak` to build without pushing that package. GitHub releases
stay in draft until all assets upload. Failures do not roll back earlier commands.

## Building RhinoPackager

Run the tests and create a local NuGet package from this repository's root:

```sh
dotnet run --project build/RhinoPackager.Build
```

The standard tests use a stand-in for Yak. To also exercise the native CLI:

```sh
dotnet test tests/RhinoPackager.Tests --filter FullyQualifiedName~NativeYakBuild
```
