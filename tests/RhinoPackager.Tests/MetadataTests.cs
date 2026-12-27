namespace RhinoPackager.Tests;

public class MetadataTests : Workspace
{
    [Test]
    public void PropsReadsNamespacedGroupsAndUpdatesInMemory()
    {
        File.WriteAllText("test.props", """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><Product>Example</Product></PropertyGroup>
              <PropertyGroup><Version> 1.2.3 </Version><Items>a; b; </Items></PropertyGroup>
              <PropertyGroup><Version xmlns="urn:other">9.0.0</Version></PropertyGroup>
            </Project>
            """);
        Props props = new("test.props");
        Assert.That(props.GetVersion(), Is.EqualTo("1.2.3"));
        Assert.That(props.GetList("Items"), Is.EqualTo(["a", "b"]));
        Assert.That(props.GetOrDefault("Optional"), Is.Null);
        props.Set("Version", "1.3.0");
        Assert.That(props.GetVersion(), Is.EqualTo("1.3.0"));
        Assert.That(new Props("test.props").GetVersion(), Is.EqualTo("1.2.3"));
    }

    [Test]
    public void PropsRejectsMissingEmptyAndAmbiguousValues()
    {
        var props = CreateProps("<Version>2.0.0</Version><Blank>  </Blank><Tags> ; </Tags>");
        Assert.That(props.GetName(), Is.EqualTo("Example"));
        Assert.That(props.GetVersion, Throws.InvalidOperationException.With.Message.Contains("Version"));
        Assert.That(() => props.Get("Missing"), Throws.InvalidOperationException.With.Message.Contains("Missing"));
        Assert.That(() => props.Get("Blank"), Throws.InvalidOperationException.With.Message.Contains("Blank"));
        Assert.That(() => props.GetList("Tags"), Throws.InvalidOperationException.With.Message.Contains("Tags"));
    }

    [Test]
    public void NotesAreOptionalAndPreserveChangeOrder()
    {
        Assert.That(ReleaseNotes.Load(null, "1.0.0"), Is.Null);
        Assert.That(() => ReleaseNotes.Load("RELEASE", "1.0.0"), Throws.TypeOf<FileNotFoundException>());
        File.WriteAllText("RELEASE", """
            - version: 1.0.0
              changes:
              - One
              - "Two: details"
            - version: 0.9.0
              changes: [Older]
            """);
        Assert.That(ReleaseNotes.Load("RELEASE", "1.0.0"),
            Is.EqualTo("Changes in 1.0.0:\n - One\n - Two: details\n".ReplaceLineEndings()));
    }

    [TestCase("")]
    [TestCase("[]")]
    [TestCase("- null")]
    [TestCase("- version: 1.0.0\n  changes: [")]
    [TestCase("- version: 1.0.0")]
    [TestCase("- version: 1.0.0\n  changes: []")]
    [TestCase("- version: 1.0.0\n  changes: [null]")]
    [TestCase("- version: 1.0.0\n  changes: ['  ']")]
    [TestCase("- version: 1.0.0\n  changes: [One]\n  changes: [Two]")]
    [TestCase("- version: 1.0.0\n  changes: [One]\n- version: 1.0.0\n  changes: [Two]")]
    [TestCase("- version: 1.0.1\n  changes: [Newer]")]
    public void InvalidNotesReportTheFile(string text)
    {
        File.WriteAllText("RELEASE", text);
        Assert.That(() => ReleaseNotes.Load("RELEASE", "1.0.0"),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains("RELEASE"));
    }
}
