using NuGet.Versioning;
using Octokit;
using static RhinoPackager.Util;

namespace RhinoPackager;

public class Github(string owner, string repo)
{
    internal GitHubClient Client
    {
        get => field ??= new(new ProductHeaderValue(owner)) { Credentials = new(GetSecret("GITHUB_TOKEN")) };
        init;
    }

    public async Task<bool> TagExists(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        // An accessible repository returns an empty list for a missing tag. A 404 is an error.
        var path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}" +
            $"/git/matching-refs/tags/{Uri.EscapeDataString(tag)}";
        ApiConnection api = new(Client.Connection);
        var matches = await api.GetAll<Reference>(new(path, UriKind.Relative));
        return matches.Any(reference => reference.Ref == $"refs/tags/{tag}");
    }

    internal static NuGetVersion ParseVersion(string version) =>
        NuGetVersion.TryParse(version.StartsWith('v') ? version[1..] : version, out var parsed)
            ? parsed
            : throw new ArgumentException($"Invalid release version: '{version}'.", nameof(version));

    public Task<Release> AddRelease(string version, string body) => AddRelease(PrepareRelease(version, body), []);

    internal NewRelease PrepareRelease(string version, string body)
    {
        var repository = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY");
        return new(version)
        {
            Name = version,
            Body = body,
            Prerelease = ParseVersion(version).IsPrerelease,
            TargetCommitish = string.Equals(repository, $"{owner}/{repo}", StringComparison.OrdinalIgnoreCase)
                ? Environment.GetEnvironmentVariable("GITHUB_SHA") : null
        };
    }

    internal async Task<Release> AddRelease(NewRelease release, string[] files)
    {
        release.Draft = files.Length > 0;
        var releases = Client.Repository.Release;
        var created = await releases.Create(owner, repo, release);
        if (files.Length == 0)
            return created;

        await UploadAssets(created, files);
        return await releases.Edit(owner, repo, created.Id, new ReleaseUpdate { Draft = false });
    }

    internal static void ValidateAssets(string[] files)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            if (!File.Exists(file))
                throw new FileNotFoundException($"Release asset not found: {file}", file);
            var name = Path.GetFileName(file);
            if (!names.Add(name))
                throw new InvalidOperationException($"Duplicate release asset name: {name}");
        }
    }

    public Task AddReleaseAssets(Release release, string[] files)
    {
        ValidateAssets(files);
        return UploadAssets(release, files);
    }

    async Task UploadAssets(Release release, string[] files)
    {
        foreach (var file in files)
        {
            using var stream = File.OpenRead(file);
            ReleaseAssetUpload upload = new(Path.GetFileName(file), "application/octet-stream", stream, null);
            _ = await Client.Repository.Release.UploadAsset(release, upload);
        }
    }
}
