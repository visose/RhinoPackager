using System.IO.Compression;
using System.Runtime.InteropServices;
using RhinoPackager.Commands;

namespace RhinoPackager.Tests;

public class ArchiveTests : Workspace
{
    [Test]
    public async Task ZipNormalizesNestedEntriesAndPreservesAnExistingArchiveOnFailure()
    {
        WriteFile("src/lib/file.txt", "original");
        const string target = "out/package.zip";
        Zip zip = new(target, "src", [@"lib\file.txt"]);
        await zip.Run(DryRun);

        var previous = File.ReadAllBytes(target);
        Zip broken = new(target, "src", ["lib/file.txt", "missing"]);
        Assert.That(() => broken.Run(DryRun), Throws.TypeOf<FileNotFoundException>());
        Assert.That(File.ReadAllBytes(target), Is.EqualTo(previous));
        using var archive = ZipFile.OpenRead(target);
        Assert.That(archive.Entries.Single().FullName, Is.EqualTo("lib/file.txt"));
    }

    [TestCase("../private.txt")]
    [TestCase(@"..\private.txt")]
    [TestCase("/root/file")]
    [TestCase(@"C:\root\file")]
    [TestCase("nested/package.zip")]
    public void ZipRejectsUnsafeEntries(string entry)
    {
        const string target = "src/nested/package.zip";
        WriteFile(target, "previous");
        Zip zip = new(target, "src", [entry]);
        Assert.That(() => zip.Run(DryRun), Throws.ArgumentException);
        Assert.That(File.ReadAllText(target), Is.EqualTo("previous"));
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task YakBuildsTaggedPackagesAndRespectsBothPublishSwitches(bool publish, bool appPublish)
    {
        SetVariable("YAK_PATH", ChildProcess);
        var props = CreatePayload();
        string[] files = ["lib/Foo.PDB", "lib/item7.dll", "lib/itemA.dll", "lib/sub.txt",
            "root.txt", "lib/foo1.xml", "lib/foo12.xml"];
        foreach (var file in files)
            WriteFile($"payload/{file}", file);

        WriteFile("artifacts/yak/other.yak", "other package");
        string[] tags = ["rh8_0-any", "rh9_0-win"];
        Yak yak = new(props, "payload", tags,
            ["*.pdb", @"regex:^lib/item\d+\.dll$", "**/*.txt", @"lib\foo?.xml"], publish);
        await yak.Run(appPublish ? Publish : DryRun);

        string[] packages = [.. tags.Select(tag => Yak.GetPackageFileName(props, tag))];
        foreach (string file in packages)
        {
            using var archive = ZipFile.OpenRead(Path.Combine("artifacts/yak", file));
            Assert.That(archive.Entries.Select(e => e.FullName),
                Is.EquivalentTo(["icon.png", "manifest.yml", "lib/itemA.dll", "lib/foo12.xml"]));
        }

        Assert.That(File.ReadAllText("artifacts/yak/other.yak"), Is.EqualTo("other package"));
        const string pushes = "artifacts/pushes.txt";
        if (publish && appPublish)
            Assert.That(File.ReadAllLines(pushes), Is.EqualTo(packages));
        else
            Assert.That(File.Exists(pushes), Is.False);
    }

    [TestCase("artifacts/yak")]
    [TestCase("artifacts/yak/src")]
    [TestCase("artifacts")]
    [TestCase(".")]
    public void YakRejectsOverlappingFoldersWithoutDeletingData(string source)
    {
        const string file = "artifacts/yak/src/important.txt";
        WriteFile(file, "retain");
        Yak yak = new(CreateProps(), source, ["any-any"]);
        Assert.That(() => yak.Run(DryRun), Throws.ArgumentException);
        Assert.That(File.ReadAllText(file), Is.EqualTo("retain"));
    }

    [Test]
    public async Task YakCleansUpReadOnlyInputsWithoutChangingTheOriginal()
    {
        SetVariable("YAK_PATH", ChildProcess);
        Yak yak = new(CreatePayload(), "payload", ["rh8-mac"]);
        FileInfo file = new("payload/icon.png") { IsReadOnly = true };
        try
        {
            await yak.Run(DryRun);
            file.Refresh();
            Assert.That(file.IsReadOnly, Is.True);
            Assert.That(Directory.GetDirectories("artifacts/yak"), Is.Empty);
        }
        finally
        {
            file.IsReadOnly = false;
        }
    }

    [Test]
    public void YakRequiresTheExactIconFromThePayload()
    {
        Yak yak = new(CreatePayload(), "payload", ["any-any"], ["*.png"]);
        Assert.That(() => yak.Run(DryRun), Throws.TypeOf<FileNotFoundException>().With.Message.Contains("icon.png"));
        Assert.That(Directory.Exists("artifacts"), Is.False);
    }

    [TestCase("manifest.yml")]
    [TestCase("manifest.yaml")]
    [TestCase("lib/older.YAK")]
    public void YakRejectsExistingPackageMetadataAndArchives(string path)
    {
        var props = CreatePayload();
        WriteFile($"payload/{path}", "older build");
        Yak yak = new(props, "payload", ["any-any"]);
        Assert.That(() => yak.Run(DryRun), Throws.TypeOf<InvalidDataException>().With.Message.Contains(path));
    }

    [Test, Platform("Linux")]
    public void ArchivesDoNotFollowLinksOutsideThePayload()
    {
        var props = CreatePayload();
        WriteFile("private/file", "not a package input");
        _ = Directory.CreateSymbolicLink("payload/link", Path.GetFullPath("private"));
        Zip zip = new("package.zip", "payload", ["link/file"]);
        Yak yak = new(props, "payload", ["any-any"]);
        Assert.That(() => zip.Run(DryRun), Throws.TypeOf<InvalidDataException>().With.Message.Contains("link"));
        Assert.That(() => yak.Run(DryRun), Throws.TypeOf<InvalidDataException>().With.Message.Contains("link"));
    }

    [Test, Platform("Linux")]
    public void RejectsUnexpectedCachedYakExecutable()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            Assert.Ignore("The built-in download is Linux x64 only.");

        SetVariable("YAK_PATH", null);
        WriteFile(YakTool.LinuxPath, "truncated");
        Assert.That(YakTool.GetPath, Throws.TypeOf<InvalidDataException>().With.Message.Contains("checksum"));
    }

    [Test]
    public void InvalidYakOverrideFailsWithoutReplacingPreviousPackages()
    {
        SetVariable("YAK_PATH", "missing");
        const string path = "artifacts/yak/example-1.0.0-rh8_0-any.yak";
        WriteFile(path, "original");
        Yak yak = new(CreatePayload(), "payload", ["rh8_0-any"]);
        Assert.That(() => yak.Run(DryRun), Throws.TypeOf<FileNotFoundException>());
        Assert.That(File.ReadAllText(path), Is.EqualTo("original"));
        Assert.That(Directory.GetDirectories("artifacts/yak"), Is.Empty);
    }

    [Test]
    public void YakRejectsInvalidPatternsAndDistributionNames()
    {
        var props = CreatePayload();
        Assert.That(() => new Yak(props, "payload", ["any-any"], ["regex:("]), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => new Yak(props, "payload", []).Run(DryRun), Throws.ArgumentException);
        Assert.That(() => new Yak(props, "payload", ["Any-any", "any-any"]).Run(DryRun), Throws.ArgumentException);
        Assert.That(() => Yak.GetPackageFileName(props, "../../outside"), Throws.ArgumentException);
        Assert.That(() => Yak.GetPackageFileName(props, "rh8_21-linux"), Throws.ArgumentException);
        Assert.That(() => Yak.GetPackageFileName(props, "rh-any"), Throws.ArgumentException);
    }

    [Test, Explicit("Requires the native Yak CLI or network access on Linux x64.")]
    public async Task NativeYakBuild()
    {
        Yak yak = new(CreatePayload(), "payload", ["any-any"]);
        await yak.Run(DryRun);
        await yak.Run(DryRun);
        using var archive = ZipFile.OpenRead("artifacts/yak/example-1.0.0-any-any.yak");
        Assert.That(archive.GetEntry("manifest.yml"), Is.Not.Null);
        Assert.That(archive.GetEntry("icon.png"), Is.Not.Null);
    }

    static Props CreatePayload()
    {
        WriteFile("payload/icon.png", "icon");
        File.WriteAllText("RELEASE", "- version: 1.0.0\n  changes: [First, Second]");
        return CreateProps("<ReleaseNotes>RELEASE</ReleaseNotes>");
    }
}
