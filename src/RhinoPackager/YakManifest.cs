using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace RhinoPackager;

sealed class YakManifest(Props props)
{
    public string Name { get; } = props.GetName();
    public string Version { get; } = props.GetVersion();
    public string[] Authors { get; } = props.GetList("Authors");

    [YamlMember(ScalarStyle = ScalarStyle.Literal)]
    public string Description { get; } = GetDescription(props);
    public string Url { get; } = props.Get("PackageProjectUrl");
    public string[] Keywords { get; } = props.GetList("PackageTags");
    public string Icon { get; } = (props.GetOrDefault("Icon") ?? props.Get("PackageIcon")).Replace('\\', '/');

    static string GetDescription(Props props)
    {
        var description = props.Get("Description") + Environment.NewLine;
        var notes = ReleaseNotes.Load(props.GetOrDefault("ReleaseNotes"), props.GetVersion());
        return notes is null ? description : description + Environment.NewLine + notes;
    }

    public void Save(string saveFolder)
    {
        var serializer = new SerializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .Build();

        File.WriteAllText(Path.Combine(saveFolder, "manifest.yml"), serializer.Serialize(this));
    }
}
