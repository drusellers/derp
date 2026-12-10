using DERP.Web.Reference;

namespace DERP.Web.Tests;

public sealed class X12ReferenceCatalogTests
{
    [Test]
    public void Shipped_yaml_describes_common_segments_elements_and_qualified_codes()
    {
        var catalog = X12ReferenceCatalog.LoadFile(Path.Combine(AppContext.BaseDirectory, "Reference", "edi-x12.yaml"));
        Assert.Multiple(() =>
        {
            Assert.That(catalog.Segment("N1")?.Name, Is.EqualTo("Party Identification"));
            Assert.That(catalog.Segment("PO1")?.Name, Is.EqualTo("Baseline Item Data"));
            Assert.That(catalog.Element("PO1", 3)?.Name, Is.EqualTo("Unit or Basis for Measurement Code"));
            Assert.That(catalog.Element("PO1", 3)?.Codes["EA"], Is.EqualTo("Each"));
            Assert.That(catalog.Element("N1", 1)?.Codes["ST"], Is.EqualTo("Ship To"));
            Assert.That(catalog.Element("ST", 1)?.Codes["850"], Is.EqualTo("Purchase Order"));
            Assert.That(catalog.Element("BEG", 1)?.Codes["00"], Is.EqualTo("Original"));
            Assert.That(catalog.Element("PO1", 24)?.Codes["VP"], Is.EqualTo("Vendor's (Seller's) Part Number"));
            Assert.That(catalog.Segment("ZZZ"), Is.Null);
            Assert.That(catalog.Element("PO1", 99), Is.Null);
            Assert.That(catalog.Element("PO1", 3)?.Codes.GetValueOrDefault("UNKNOWN"), Is.Null);
        });
    }

    private const string SampleYaml = """
        formatVersion: 1
        description: Display labels only.
        segments:
          N1:
            name: Party Identification
            description: Identifies a party.
            elements:
              1:
                name: Entity Identifier Code
                description: Role of the party.
                codes:
                  "ST": Ship To
        """;

    [Test]
    public void Text_changes_are_loaded_from_yaml_without_code_changes()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, SampleYaml);
            Assert.That(X12ReferenceCatalog.LoadFile(path).Element("N1", 1)?.Codes["ST"], Is.EqualTo("Ship To"));
            File.WriteAllText(path, SampleYaml.Replace("Ship To", "Ship-to location"));
            Assert.That(X12ReferenceCatalog.LoadFile(path).Element("N1", 1)?.Codes["ST"], Is.EqualTo("Ship-to location"));
        }
        finally { File.Delete(path); }
    }

    [TestCase("formatVersion: 1", "formatVersion: 2")]
    [TestCase("name: Party Identification", "name: ''")]
    [TestCase("  N1:", "  invalid:")]
    [TestCase("      1:", "      0:")]
    [TestCase("description: Role of the party.", "description: ''")]
    [TestCase("\"ST\": Ship To", "\"ST\": ''")]
    public void Invalid_reference_data_is_rejected(string before, string after)
    {
        Assert.Throws<InvalidDataException>(() => X12ReferenceCatalog.Load(new StringReader(SampleYaml.Replace(before, after))));
    }

    [Test]
    public void Duplicate_keys_and_unknown_fields_are_rejected()
    {
        Assert.Catch<YamlDotNet.Core.YamlException>(() => X12ReferenceCatalog.Load(new StringReader(SampleYaml + "\nformatVersion: 1")));
        Assert.Catch<YamlDotNet.Core.YamlException>(() => X12ReferenceCatalog.Load(new StringReader(SampleYaml.Replace("name: Party", "typo: Party"))));
    }
}
