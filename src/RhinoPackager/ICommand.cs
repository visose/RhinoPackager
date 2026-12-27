namespace RhinoPackager;

public interface ICommand
{
    Task Run(CommandContext context);
}

public sealed record CommandContext(AppOptions Options)
{
    public bool Publish => Options.Publish;
    public string Configuration => Options.Configuration;
}
