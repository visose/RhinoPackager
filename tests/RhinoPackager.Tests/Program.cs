using System.IO.Compression;

// When launched directly, the test executable stands in for a child process.
switch (args)
{
    case ["output", var text]:
        Console.Error.Write(new string('x', 1024 * 1024));
        Console.WriteLine(text);
        return 0;
    case ["fail", var text]:
        Console.Error.WriteLine($"Failed with {text}");
        return 3;
    case ["environment", var expected]:
        string[] keys = ["GITHUB_TOKEN", "NUGET_KEY", "CERTPASS", "YAK_TOKEN"];
        string actual = string.Join(',', keys.Where(key => Environment.GetEnvironmentVariable(key) is not null));
        return actual == expected ? 0 : 1;
    case ["build"]:
        using (MemoryStream archive = new())
        {
            ZipFile.CreateFromDirectory(".", archive);
            File.WriteAllBytes("Example-1.0.0-rh8_0-any.yak", archive.ToArray());
        }
        return 0;
    case ["push", var package] when File.Exists(package):
        File.AppendAllLines("../pushes.txt", [package]);
        return 0;
    default:
        throw new ArgumentException("Unexpected test command.");
}
