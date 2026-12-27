using System.Xml.Linq;

namespace RhinoPackager;

public class Props
{
    readonly ILookup<string, XElement> _properties;
    readonly string _propsFile;

    public Props(string propsFile = "Directory.Build.props")
    {
        _propsFile = propsFile;
        var project = XElement.Load(propsFile);
        if (project.Name.LocalName != "Project")
            throw new InvalidDataException($"Expected a Project root element in {propsFile}.");

        var ns = project.Name.Namespace;
        _properties = project.Elements(ns + "PropertyGroup").Elements()
            .Where(element => element.Name.Namespace == ns)
            .ToLookup(element => element.Name.LocalName);
    }

    public string GetVersion() => Get("Version");
    public string GetName() => Get("Product");

    public string Get(string name) => GetOrDefault(name) ?? throw MissingProperty(name);

    public string? GetOrDefault(string name)
    {
        string? value = GetProperty(name)?.Value.Trim();
        return value is "" ? throw new InvalidOperationException($"Property '{name}' is empty in {_propsFile}.") : value;
    }

    public string[] GetList(string name)
    {
        var values = Get(name).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (values.Length == 0)
            throw new InvalidOperationException($"Property '{name}' has no entries in {_propsFile}.");

        return values;
    }

    public void Set(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var element = GetProperty(key) ?? throw MissingProperty(key);
        element.Value = value;
    }

    InvalidOperationException MissingProperty(string name) => new($"Property '{name}' was not found in {_propsFile}.");

    XElement? GetProperty(string name)
    {
        var matches = _properties[name];
        return matches.Count() > 1
            ? throw new InvalidOperationException($"Property '{name}' is ambiguous in {_propsFile}.")
            : matches.FirstOrDefault();
    }
}
