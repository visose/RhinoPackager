using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Octokit.Internal;
using RhinoPackager.Commands;

namespace RhinoPackager.Tests;

public class GithubTests : Workspace
{
    [TestCase(false)]
    [TestCase(false, "1.0.01")]
    [TestCase(true, "1.0.0", "1.0.01")]
    public async Task ChecksTheExactTag(bool exists, params string[] tags)
    {
        using GitHubHandler handler = new() { Tags = tags };
        var github = handler.CreateClient();
        Assert.That(await github.TagExists("1.0.0"), Is.EqualTo(exists));
        Assert.That(handler.Calls.Single(), Is.EqualTo("GET /repos/owner/repo/git/matching-refs/tags/1.0.0"));
    }

    [Test]
    public async Task DryRunChecksReleaseMetadataWithoutRemoteCalls()
    {
        var props = CreateProps();
        using GitHubHandler handler = new();
        var github = handler.CreateClient();
        CheckVersion check = new(props, github);
        Release release = new(props, github);
        await check.Run(DryRun);
        await release.Run(DryRun);
        props.Set("Version", "invalid");
        Assert.That(() => check.Run(DryRun), Throws.ArgumentException);
        Assert.That(() => release.Run(DryRun), Throws.ArgumentException);
        Assert.That(handler.Calls, Is.Empty);
    }

    [Test]
    public void ExistingTagStopsTheRelease()
    {
        using GitHubHandler handler = new() { Tags = ["1.0.0"] };
        CheckVersion check = new(CreateProps(), handler.CreateClient());
        Assert.That(() => check.Run(Publish), Throws.InvalidOperationException.With.Message.Contains("1.0.0"));
    }

    [Test]
    public void InaccessibleRepositoryStopsPublishing()
    {
        using GitHubHandler handler = new() { Status = HttpStatusCode.NotFound };
        var github = handler.CreateClient();
        Assert.That(() => github.TagExists("1.0.0"), Throws.TypeOf<Octokit.NotFoundException>());
    }

    [TestCase("1.0.0", false)]
    [TestCase("1.2.3+alpha", false)]
    [TestCase("1.2.3-rc.1", true)]
    [TestCase("v1.2.3-preview", true)]
    public async Task ReleaseTargetsTheBuiltCommitAndUsesVersionSemantics(string version, bool prerelease)
    {
        SetVariable("GITHUB_REPOSITORY", "Owner/Repo");
        SetVariable("GITHUB_SHA", "abc123");
        using GitHubHandler handler = new();
        var result = await handler.CreateClient().AddRelease(version, "body");

        Assert.That(result.Id, Is.EqualTo(123));
        Assert.That(handler.Calls, Has.Count.EqualTo(1));
        var request = handler.Bodies.Single();
        Assert.That(request["prerelease"]?.GetValue<bool>(), Is.EqualTo(prerelease));
        Assert.That(request["target_commitish"]?.GetValue<string>(), Is.EqualTo("abc123"));
        Assert.That(request["draft"]?.GetValue<bool>(), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ValidatesAllAssetsBeforeMakingRequests(bool publish)
    {
        File.WriteAllText("asset.zip", "data");
        using GitHubHandler handler = new();
        var props = CreateProps();
        var github = handler.CreateClient();
        var context = publish ? Publish : DryRun;
        Release missing = new(props, github, assetsFiles: ["asset.zip", "missing.zip"]);
        Release duplicate = new(props, github, assetsFiles: ["asset.zip", "./asset.zip"]);
        Assert.That(() => missing.Run(context), Throws.TypeOf<FileNotFoundException>());
        Assert.That(() => duplicate.Run(context), Throws.InvalidOperationException);
        Assert.That(handler.Calls, Is.Empty);
    }

    [Test]
    public async Task PublishesOnlyAfterUploadingAssets()
    {
        File.WriteAllText("asset.zip", "data");
        using GitHubHandler handler = new();
        Release release = new(CreateProps(), handler.CreateClient(), assetsFiles: ["asset.zip"]);
        await release.Run(Publish);

        Assert.That(handler.Calls, Is.EqualTo([
            "POST /repos/owner/repo/releases", "POST /uploads", "PATCH /repos/owner/repo/releases/123"]));
        Assert.That(handler.Bodies.First()["draft"]?.GetValue<bool>(), Is.True);
        Assert.That(handler.Bodies.Last()["draft"]?.GetValue<bool>(), Is.False);
        Assert.That(handler.Bodies.Last().Select(pair => pair.Key), Is.EqualTo(["draft"]));
    }

    [Test]
    public void FailedUploadLeavesReleaseUnpublished()
    {
        File.WriteAllText("asset.zip", "data");
        using GitHubHandler handler = new() { FailUpload = true };
        Release release = new(CreateProps(), handler.CreateClient(), assetsFiles: ["asset.zip"]);
        Assert.That(() => release.Run(Publish), Throws.InstanceOf<Octokit.ApiException>());
        Assert.That(handler.Calls, Has.Count.EqualTo(2));
        Assert.That(handler.Bodies.Single()["draft"]?.GetValue<bool>(), Is.True);
    }

    sealed class GitHubHandler : HttpMessageHandler
    {
        public string[] Tags { get; init; } = [];
        public bool FailUpload { get; init; }
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public List<string> Calls { get; } = [];
        public List<JsonObject> Bodies { get; } = [];

        public Github CreateClient()
        {
            HttpClientAdapter adapter = new(() => this);
            Octokit.Connection connection = new(new Octokit.ProductHeaderValue("Tests"), adapter);
            return new("owner", "repo") { Client = new(connection) };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string? path = request.RequestUri?.AbsolutePath;
            Calls.Add($"{request.Method} {path}");
            if (request.Content is not null && path != "/uploads")
            {
                var body = await request.Content.ReadFromJsonAsync<JsonObject>(token);
                Bodies.Add(body ?? throw new InvalidDataException("Empty request"));
            }

            var status = FailUpload && path == "/uploads" ? HttpStatusCode.UnprocessableEntity : Status;
            return new(status)
            {
                Content = request.Method == HttpMethod.Get
                    ? JsonContent.Create(Tags.Select(tag => new { @ref = $"refs/tags/{tag}" }))
                    : JsonContent.Create(new { id = 123, upload_url = "https://example.com/uploads{?name,label}" }),
                RequestMessage = request
            };
        }
    }
}
