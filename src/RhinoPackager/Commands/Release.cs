using static RhinoPackager.Util;

namespace RhinoPackager.Commands;

public class Release(
    Props props,
    Github github,
    string? notesFile = null,
    string? message = null,
    string? assetsFolder = null,
    string[]? assetsFiles = null) : ICommand
{
    public async Task Run(CommandContext context)
    {
        var version = props.GetVersion();
        var notes = ReleaseNotes.Load(notesFile, version);
        var body = string.Join(Environment.NewLine, new[] { notes, message }.OfType<string>());
        var request = github.PrepareRelease(version, body);
        var files = assetsFiles ?? [];
        if (assetsFolder is not null)
            files = [.. files.Select(file => Path.Combine(assetsFolder, file))];
        Github.ValidateAssets(files);

        if (!context.Publish)
            return;

        var release = await github.AddRelease(request, files);
        Log($"Created release id: {release.Id}");
    }
}
