using System.Text.RegularExpressions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace DERP.Web.Reference;

/// <summary>Display guidance only; never participates in X12 parsing or business validation.</summary>
public sealed class X12ReferenceCatalog
{
    public int FormatVersion { get; init; }
    public string Description { get; init; } = "";
    public Dictionary<string, X12SegmentReference> Segments { get; init; } = new(StringComparer.Ordinal);

    public X12SegmentReference? Segment(string tag) => Segments.GetValueOrDefault(tag);
    public X12ElementReference? Element(string tag, int position) => Segment(tag)?.Elements.GetValueOrDefault(position);

    // Scoped loading makes YAML edits visible on the next request, without a rebuild or restart.
    public static X12ReferenceCatalog LoadFile(string path)
    {
        using var reader = File.OpenText(path);
        return Load(reader);
    }

    public static X12ReferenceCatalog Load(TextReader reader)
    {
        var catalog = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .Build().Deserialize<X12ReferenceCatalog>(reader);
        if (catalog is null || catalog.FormatVersion != 1 || string.IsNullOrWhiteSpace(catalog.Description)
            || catalog.Segments is null || catalog.Segments.Count == 0)
            throw new InvalidDataException("X12 reference YAML requires formatVersion: 1, a description and segments.");
        foreach (var (tag, segment) in catalog.Segments)
        {
            if (!Regex.IsMatch(tag, "^[A-Z0-9]{2,3}$") || segment is null
                || string.IsNullOrWhiteSpace(segment.Name) || string.IsNullOrWhiteSpace(segment.Description)
                || segment.Elements is null)
                throw new InvalidDataException($"Invalid X12 reference segment: {tag}.");
            foreach (var (position, element) in segment.Elements)
                if (position is < 1 or > 99 || element is null || string.IsNullOrWhiteSpace(element.Name)
                    || string.IsNullOrWhiteSpace(element.Description) || element.Codes is null
                    || element.Codes.Any(c => string.IsNullOrWhiteSpace(c.Key) || string.IsNullOrWhiteSpace(c.Value)))
                    throw new InvalidDataException($"Invalid X12 reference element: {tag}{position:00}.");
        }
        return catalog;
    }
}

public sealed class X12SegmentReference
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public Dictionary<int, X12ElementReference> Elements { get; init; } = [];
}

public sealed class X12ElementReference
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public Dictionary<string, string> Codes { get; init; } = new(StringComparer.Ordinal);
}
