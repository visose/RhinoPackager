namespace RhinoPackager;

public sealed record AppOptions(bool Publish, string Configuration)
{
    public const string DefaultConfiguration = "Release";

    public static AppOptions Parse(string[] args)
    {
        bool? publish = null;
        string? configuration = null;

        int i = 0;
        while (i < args.Length)
        {
            var option = args[i++];
            switch (option)
            {
                case "--publish" or "--no-publish" or "--dry-run":
                    bool requested = option == "--publish";
                    if (publish is not null && publish != requested)
                        throw new ArgumentException("Cannot combine --publish with --dry-run or --no-publish.");

                    publish = requested;
                    break;

                case "-c" or "--configuration":
                    if (configuration is not null)
                        throw new ArgumentException("Specify the build configuration only once.");

                    if (i == args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith('-'))
                        throw new ArgumentException("Missing configuration name.");

                    configuration = args[i++];
                    if (configuration.IndexOfAny([';', ',', '=', '"', '\r', '\n']) >= 0)
                        throw new ArgumentException("Expected a single configuration name.");
                    break;

                default:
                    throw new ArgumentException(
                        $"Unknown argument '{option}'. Use --publish, --no-publish, --dry-run or --configuration <name>.");
            }
        }

        return new(publish ?? false, configuration ?? DefaultConfiguration);
    }
}
