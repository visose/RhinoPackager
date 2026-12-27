using RhinoPackager;
using RhinoPackager.Commands;

var app = App.Create(args);
Props props = new("src/Package.props");
Github github = new("visose", "RhinoPackager");

app.Add(
    new CheckVersion(props, github),
    new Test("tests/RhinoPackager.Tests/RhinoPackager.Tests.csproj"),
    new Nuget(props, "src/RhinoPackager/RhinoPackager.csproj"),
    new Release(props, github, notesFile: "RELEASE"));

return await app.Run();
