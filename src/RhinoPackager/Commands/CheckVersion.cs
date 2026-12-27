namespace RhinoPackager.Commands;

public class CheckVersion(Props props, Github github) : ICommand
{
    public async Task Run(CommandContext context)
    {
        string version = props.GetVersion();
        _ = Github.ParseVersion(version);
        if (context.Publish && await github.TagExists(version))
            throw new InvalidOperationException($"Tag {version} already exists. Update Version before publishing.");
    }
}
