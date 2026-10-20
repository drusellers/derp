using System.Text.Json;
using DERP.EDI;

namespace DERP.EDI.Tests;

public class X12Tests
{
    private const string Sample = "ISA*00*          *00*          *ZZ*ACME           *ZZ*DERP           *261020*1200*^*00501*000000001*0*T*:~GS*PO*ACME*DERP*20261020*1200*1*X*005010~ST*850*0001~BEG*00*SA*PO123**20261020~PO1*1*2*EA*10.00**VP*PART1~CTT*1~SE*5*0001~GE*1*1~IEA*1*000000001~";

    [Test]
    public void ReadWritePreservesElementData()
    {
        var document = X12Codec.Read(Sample);
        Assert.That(document.Segments[0].Elements[5], Is.EqualTo("ACME           "));
        Assert.That(document.Segments[3].Elements[3], Is.Empty);
        Assert.That(X12Codec.Write(document), Is.EqualTo(Sample));
        var json = JsonSerializer.Serialize(document);
        Assert.That(X12Codec.Write(JsonSerializer.Deserialize<X12Document>(json)!), Is.EqualTo(Sample));
    }

    [Test]
    public void BodyCompositesRepetitionsAndTrailingEmptyElementsRoundTrip()
    {
        var text = Sample.Replace("CTT*1~", "REF*AA*A:B^C**~");
        var document = X12Codec.Read(text);
        Assert.That(document.Segments[5].Elements, Is.EqualTo(new[] { "AA", "A:B^C", "", "" }));
        Assert.That(X12Codec.Write(document), Is.EqualTo(text));
    }

    [Test]
    public void AlternateDelimitersAreDiscovered()
    {
        var text = Sample.Replace('*', '|').Replace('~', '!').Replace(':', '>').Replace('^', '?');
        var document = X12Codec.Read(text);
        Assert.That(document.Separators, Is.EqualTo(new X12Separators { Element = '|', Segment = '!', Component = '>', Repetition = '?' }));
        Assert.That(X12Codec.Write(document), Is.EqualTo(text));
    }

    [Test]
    public void Version4010DoesNotTreatIsa11AsRepetition()
    {
        var text = Sample.Replace("*^*00501*", "*U*00401*").Replace("*005010~", "*004010~");
        var document = X12Codec.Read(text);
        Assert.That(document.Separators.Repetition, Is.Null);
        Assert.That(X12Codec.Write(document), Is.EqualTo(text));
    }

    [Test]
    public void BomAndSegmentLineBreaksAreNormalized()
    {
        Assert.That(X12Codec.Write(X12Codec.Read("\uFEFF\r\n" + Sample.Replace("~", "~\r\n"))), Is.EqualTo(Sample));
    }

    [Test]
    public void MultipleGroupsAndTransactionsAreSupported()
    {
        var start = Sample.IndexOf("GS*", StringComparison.Ordinal);
        var end = Sample.IndexOf("IEA*", StringComparison.Ordinal);
        var group = Sample[start..end];
        var transactionStart = group.IndexOf("ST*", StringComparison.Ordinal);
        var transactionEnd = group.IndexOf("GE*", StringComparison.Ordinal);
        var transaction = group[transactionStart..transactionEnd].Replace("*0001~", "*0002~");
        var doubleGroup = group.Insert(transactionEnd, transaction).Replace("GE*1*1", "GE*2*1");
        var text = Sample[..start] + doubleGroup + group.Replace("*1*X*", "*2*X*").Replace("GE*1*1", "GE*1*2") + "IEA*2*000000001~";
        Assert.That(X12Codec.Write(X12Codec.Read(text)), Is.EqualTo(text));
    }

    [TestCase("SE*5*0001", "SE*4*0001")]
    [TestCase("SE*5*0001", "SE*5*0002")]
    [TestCase("GE*1*1", "GE*2*1")]
    [TestCase("GE*1*1", "GE*1*2")]
    [TestCase("IEA*1*000000001", "IEA*2*000000001")]
    [TestCase("IEA*1*000000001", "IEA*1*000000002")]
    [TestCase("ACME           ", "ACME")]
    [TestCase("ST*850*0001~", "")]
    [TestCase("GE*1*1~", "")]
    [TestCase("CTT*1~", "CTT*1~~")]
    [TestCase("BEG*00", "BEG*0\n0")]
    [TestCase("CTT*1", "BIN*1")]
    [TestCase("CTT*1", "BDS*1")]
    [TestCase("CTT*1", "CTT*é")]
    [TestCase("SE*5*0001", "SE*x*0001")]
    [TestCase("GE*1*1", "GE*9999999999999999999*1")]
    public void MalformedInputFailsWithAnX12Error(string before, string after)
    {
        Assert.Throws<X12Exception>(() => X12Codec.Read(Sample.Replace(before, after)));
    }

    [Test]
    public void TruncationAndConcatenationAreRejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<X12Exception>(() => X12Codec.Read(""));
            Assert.Throws<X12Exception>(() => X12Codec.Read(Sample[..^1]));
            Assert.Throws<X12Exception>(() => X12Codec.Read(Sample + Sample));
            Assert.Throws<X12Exception>(() => X12Codec.Read(Sample + "junk"));
        });
    }

    [Test]
    public void SeparatorsCannotCollide()
    {
        Assert.Throws<X12Exception>(() => X12Codec.Read(Sample.Replace("*:", "**")));
    }

    [Test]
    public void WriterRejectsDelimiterInjectionAndInconsistentMetadata()
    {
        var document = X12Codec.Read(Sample);
        document.Segments[3].Elements[2] = "PO*123";
        Assert.Throws<X12Exception>(() => X12Codec.Write(document));
        Assert.Throws<X12Exception>(() => X12Codec.Write(X12Codec.Read(Sample) with
        {
            Separators = new X12Separators { Component = '>' }
        }));
    }

    [TestCase("{\"Separators\":null}")]
    [TestCase("{\"Segments\":null}")]
    [TestCase("{\"Segments\":[null]}")]
    [TestCase("{\"Segments\":[{\"Tag\":null,\"Elements\":[]}]}")]
    [TestCase("{\"Segments\":[{\"Tag\":\"ST\",\"Elements\":[null]}]}")]
    public void NullJsonDataFailsWithControlledError(string json)
    {
        Assert.Throws<X12Exception>(() => X12Codec.Write(JsonSerializer.Deserialize<X12Document>(json)!));
    }

    private static TradingPartner Partner() => new()
    {
        Id = Guid.Parse("414b9c38-c0f6-4232-9495-b724f60c48cd"), Code = "ACME", Name = "Acme",
        Local = new() { InterchangeId = "DERP", ApplicationId = "DERP" },
        Remote = new() { InterchangeId = "ACME", ApplicationId = "ACME" },
        TransactionSets = ["850", "855"]
    };

    [Test]
    public void PartnerChecksDirectionIdentityVersionsUsageAndAllowlist()
    {
        var partner = Partner();
        var document = X12Codec.Read(Sample);
        Assert.DoesNotThrow(() => partner.Validate(document, EdiDirection.Inbound));
        Assert.Throws<X12Exception>(() => partner.Validate(document, EdiDirection.Outbound));
        Assert.Throws<X12Exception>(() => (partner with { UsageIndicator = "P" }).Validate(document, EdiDirection.Inbound));
        Assert.Throws<X12Exception>(() => (partner with { GroupVersion = "004010" }).Validate(document, EdiDirection.Inbound));
        Assert.Throws<X12Exception>(() => (partner with { InterchangeVersion = "00401" }).Validate(document, EdiDirection.Inbound));
        Assert.Throws<X12Exception>(() => (partner with { TransactionSets = ["810"] }).Validate(document, EdiDirection.Inbound));
        var reversed = partner with { Local = partner.Remote, Remote = partner.Local };
        Assert.DoesNotThrow(() => reversed.Validate(document, EdiDirection.Outbound));
    }

    [Test]
    public void PartnerRequiresValidExplicitConfiguration()
    {
        Assert.Throws<X12Exception>(() => new TradingPartner().Validate());
        Assert.Throws<X12Exception>(() => (Partner() with { TransactionSets = [] }).Validate());
        Assert.Throws<X12Exception>(() => (Partner() with { Local = null! }).Validate());
        Assert.Throws<X12Exception>(() => (Partner() with { Remote = new() { InterchangeId = new string('A', 16), ApplicationId = "ACME" } }).Validate());
    }
}
