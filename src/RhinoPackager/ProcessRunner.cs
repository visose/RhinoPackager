using System.Diagnostics;

namespace RhinoPackager;

public static class ProcessRunner
{
    public static int Run(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null,
        IEnumerable<string>? redacted = null)
    {
        using var process = CreateProcess(executable, arguments, workingDirectory);
        Run(process, GetSecrets(redacted));
        return process.ExitCode;
    }

    internal static void RunTool(string executable, IReadOnlyList<string> arguments, string? workingDirectory = null,
        string? secret = null, string? yakToken = null)
    {
        using var process = CreateProcess(executable, arguments, workingDirectory);
        var environment = process.StartInfo.Environment;
        foreach (var key in new[] { "GITHUB_TOKEN", "NUGET_KEY", "CERTPASS", "YAK_TOKEN" })
            _ = environment.Remove(key);
        if (yakToken is not null)
            environment["YAK_TOKEN"] = yakToken;

        Run(process, GetSecrets([secret, yakToken]));
    }

    static void Run(Process process, string[] secrets)
    {
        void LogLine(object sender, DataReceivedEventArgs line)
        {
            if (line.Data is not null)
                Util.Log(Redact(line.Data, secrets));
        }

        var command = Format(process.StartInfo.FileName, process.StartInfo.ArgumentList, secrets);
        Util.Log($"> {command}");
        process.OutputDataReceived += LogLine;
        process.ErrorDataReceived += LogLine;

        _ = process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Command failed ({process.ExitCode}): {command}");
    }

    public static string Capture(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null,
        IEnumerable<string>? redacted = null)
    {
        var secrets = GetSecrets(redacted);
        using var process = CreateProcess(executable, arguments, workingDirectory);
        _ = process.Start();
        // Drain both pipes concurrently so a full stderr buffer cannot block stdout.
        var errorTask = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        var error = errorTask.GetAwaiter().GetResult();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            var command = Format(executable, arguments, secrets);
            var message = Redact(string.IsNullOrWhiteSpace(error) ? output : error, secrets).Trim();
            throw new InvalidOperationException($"Command failed ({process.ExitCode}): {command}{Environment.NewLine}{message}");
        }

        return Redact(output, secrets).Trim();
    }

    public static string FormatCommand(string executable, IReadOnlyList<string> arguments,
        IEnumerable<string>? redacted = null) =>
        Format(executable, arguments, GetSecrets(redacted));

    static string Format(string executable, IReadOnlyList<string> arguments, string[] secrets)
    {
        var command = string.Join(' ', [Quote(executable), .. arguments.Select(Quote)]);
        return Redact(command, secrets);
    }

    static Process CreateProcess(string executable, IReadOnlyList<string> arguments, string? workingDirectory)
    {
        ProcessStartInfo start = new(executable, arguments)
        {
            WorkingDirectory = workingDirectory ?? "",
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // Reused MSBuild workers can keep redirected pipes open after dotnet exits.
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        return new() { StartInfo = start };
    }

    // Replace longer secrets first when one is a prefix of another.
    static string[] GetSecrets(IEnumerable<string?>? values) =>
        values?.OfType<string>().Where(s => s.Length > 0).OrderByDescending(s => s.Length).ToArray() ?? [];

    static string Redact(string text, string[] secrets)
    {
        foreach (var secret in secrets)
            text = text.Replace(secret, "...", StringComparison.Ordinal);

        return text;
    }

    static string Quote(string value) =>
        value.Length == 0 || value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value;
}
