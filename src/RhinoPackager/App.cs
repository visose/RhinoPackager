using static RhinoPackager.Util;

namespace RhinoPackager;

public class App
{
    readonly CommandContext _context;
    readonly List<ICommand> _commands = [];

    private App(AppOptions options) => _context = new(options);

    public static App Create(string[] args) => new(AppOptions.Parse(args));

    public void Add(params ICommand[] commands) => _commands.AddRange(commands);

    public async Task<int> Run()
    {
        if (!_context.Publish)
            Log("Publishing disabled. Use --publish to push packages and create releases.");

        foreach (var command in _commands)
        {
            Log($"Starting {command.GetType().Name}...");
            await command.Run(_context);
        }

        Log("Finished with no errors.");
        return 0;
    }
}
