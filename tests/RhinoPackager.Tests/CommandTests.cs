namespace RhinoPackager.Tests;

public class CommandTests : Workspace
{
    [Test]
    public void PublishingIsOptIn()
    {
        Assert.That(AppOptions.Parse([]), Is.EqualTo(new AppOptions(false, "Release")));
        Assert.That(AppOptions.Parse(["--no-publish", "-c", "Debug"]), Is.EqualTo(new AppOptions(false, "Debug")));
        Assert.That(AppOptions.Parse(["--publish"]), Is.EqualTo(new AppOptions(true, "Release")));
        Assert.That(AppOptions.Parse(["--configuration", "Local Build", "--dry-run"]),
            Is.EqualTo(new AppOptions(false, "Local Build")));
    }

    [TestCase("--publish -c --no-publish")]
    [TestCase("-c --publish")]
    [TestCase("--configuration")]
    [TestCase("--dry-run --publish")]
    [TestCase("--publish --no-publish")]
    [TestCase("-c Debug -c Release")]
    [TestCase("-c Debug;Other=Value")]
    [TestCase("-c Release,Other=Value")]
    [TestCase("--unknown")]
    public void InvalidArgumentsFailBeforeRunning(string args) =>
        Assert.That(() => AppOptions.Parse(args.Split(' ')), Throws.ArgumentException);

    [Test]
    public void OnlyLocalBuildsCanReadMissingSecretsFromDisk()
    {
        const string key = "RHINOPACKAGER_TEST";
        File.WriteAllText("secrets.json", /*lang=json,strict*/ """{"RHINOPACKAGER_TEST":"local"}""");
        SetVariable("CI", null);
        SetVariable(key, null);
        Assert.That(Util.GetSecret(key), Is.EqualTo("local"));
        SetVariable(key, " ");
        Assert.That(() => Util.GetSecret(key), Throws.InvalidOperationException);
        SetVariable(key, null);
        SetVariable("CI", "True");
        Assert.That(() => Util.GetSecret(key), Throws.InvalidOperationException.With.Message.Contains(key));
        SetVariable(key, "environment");
        Assert.That(Util.GetSecret(key), Is.EqualTo("environment"));
    }

    [Test]
    public void FailedCommandStopsThePipeline()
    {
        var app = App.Create([]);
        List<int> calls = [];
        app.Add(new Step(1, calls), new Step(2, calls), new Step(3, calls));

        Assert.That(app.Run, Throws.InvalidOperationException.With.Message.EqualTo("Stop"));
        Assert.That(calls, Is.EqualTo([1, 2]));
    }

    [Test]
    public async Task CaptureDrainsBothPipesAndPreservesArguments()
    {
        const string text = "ordinary text with spaces & quotes \"here\"";
        var capture = Task.Run(() => ProcessRunner.Capture(ChildProcess, ["output", text]));
        Assert.That(await capture.WaitAsync(TimeSpan.FromSeconds(20)), Is.EqualTo(text));
    }

    [Test]
    public void BuiltInToolsOnlyReceiveTheCredentialsTheyNeed()
    {
        foreach (var key in new[] { "GITHUB_TOKEN", "NUGET_KEY", "CERTPASS", "YAK_TOKEN" })
            SetVariable(key, "dummy");

        ProcessRunner.RunTool(ChildProcess, ["environment", ""]);
        ProcessRunner.RunTool(ChildProcess, ["environment", "YAK_TOKEN"], yakToken: "dummy");
        _ = ProcessRunner.Run(ChildProcess, ["environment", "GITHUB_TOKEN,NUGET_KEY,CERTPASS,YAK_TOKEN"]);
    }

    [Test]
    public void FailuresRedactOverlappingValuesInArgumentsAndOutput()
    {
        string[] secrets = ["key", "key-123"];
        Assert.That(() => ProcessRunner.Capture(ChildProcess, ["fail", "key-123"], redacted: secrets),
            Throws.InvalidOperationException.With.Message.Contains("Failed with ...")
                .And.Message.Not.Contains("key").And.Message.Not.Contains("123"));
        Assert.That(() => ProcessRunner.Run(ChildProcess, ["fail", "key-123"], redacted: secrets),
            Throws.InvalidOperationException.With.Message.Contains("(3)").And.Message.Not.Contains("123"));
    }

    sealed class Step(int number, List<int> calls) : ICommand
    {
        public async Task Run(CommandContext context)
        {
            await Task.Yield();
            calls.Add(number);
            if (number == 2)
                throw new InvalidOperationException("Stop");
        }
    }
}
