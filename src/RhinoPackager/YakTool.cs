using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RhinoPackager;

static class YakTool
{
    const string WindowsPath = "C:/Program Files/Rhino 8/System/Yak.exe";
    const string Version = "0.20.0";
    const string LinuxUrl = $"https://files.mcneel.com/yak/tools/{Version}/linux-x64/yak.tar.gz";
    const string LinuxSha256 = "CC5AFAC197A065C15492AE86227BE3DAFA43174604041E8F5DE855F35D074ED7";
    internal const string LinuxPath = $"artifacts/tools/yak-{Version}";

    public static async Task<string> GetPath()
    {
        string? local = Environment.GetEnvironmentVariable("YAK_PATH");
        if (local is not null || OperatingSystem.IsWindows())
        {
            var path = Path.GetFullPath(local ?? WindowsPath);
            return File.Exists(path) ? path : throw new FileNotFoundException($"Yak executable not found: {path}", path);
        }

        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Set YAK_PATH to a local executable on this platform.");

        var executable = Path.GetFullPath(LinuxPath);
        if (File.Exists(executable))
        {
            Verify(executable);
            return executable;
        }

        using StagingDirectory staging = new("artifacts/tools");
        string download = Path.Combine(staging.Folder, "yak");
        using HttpClient http = new();
        await using var stream = await http.GetStreamAsync(LinuxUrl);
        await using GZipStream gzip = new(stream, CompressionMode.Decompress);
        await using TarReader archive = new(gzip);
        var entry = await archive.GetNextEntryAsync();
        if (entry is not { Name: "yak", EntryType: TarEntryType.RegularFile })
            throw new InvalidDataException($"Expected the Yak executable in {LinuxUrl}.");

        await entry.ExtractToFileAsync(download, overwrite: false);
        Verify(download);
        File.Move(download, executable);
        return executable;
    }

    static void Verify(string path)
    {
        using var file = File.OpenRead(path);
        if (Convert.ToHexString(SHA256.HashData(file)) != LinuxSha256)
            throw new InvalidDataException($"Unexpected checksum for Yak at {path}. Expected the Linux x64 build from {LinuxUrl}.");
    }
}
