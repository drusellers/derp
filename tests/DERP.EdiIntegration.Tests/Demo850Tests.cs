using DERP.EDI;

namespace DERP.EdiIntegration.Tests;

public sealed class Demo850Tests
{
    public static TradingPartner Profile() => new()
    {
        Id = Guid.NewGuid(), Code = "ACME", Name = "Acme",
        Local = new() { InterchangeId = "DERP", ApplicationId = "DERP" },
        Remote = new() { InterchangeId = "ACME", ApplicationId = "ACME" },
        TransactionSets = ["850"]
    };
    private static readonly DateOnly Date = new(2026, 11, 15);
    private static readonly DateTimeOffset At = new(2026, 11, 16, 12, 34, 0, TimeSpan.Zero);

    [TestCase("T")]
    [TestCase("P")]
    [TestCase("I")]
    public void Outbound_test_preview_preserves_numbers_costs_units_and_vendor_references(string usage)
    {
        var profile = Profile() with { UsageIndicator = usage };
        var output = Demo850.Build(profile, true, "PO-000123", Date,
            [new(2, 1m, 0m, "KG", null), new(1, 2.3456m, 10.1234m, "EA", "VP-123")], At);
        var document = X12Codec.Read(output);
        Assert.Multiple(() =>
        {
            Assert.That(output, Does.Contain("GS*PO*DERP*ACME*20261116*1234*1*X*005010~"));
            Assert.That(output, Does.Contain("BEG*00*SA*PO-000123**20261115~"));
            Assert.That(output, Does.Contain("PO1*1*2.3456*EA*10.1234**VP*VP-123~PO1*2*1*KG*0~"));
            Assert.That(output, Does.Contain("CTT*2~SE*6*0001~GE*1*1~IEA*1*000000001~"));
            Assert.That(document.Segments[0].Elements[14], Is.EqualTo("T"));
            Assert.That(profile.UsageIndicator, Is.EqualTo(usage));
            Assert.That(X12Codec.Write(document), Is.EqualTo(output));
        });
        Assert.DoesNotThrow(() => (profile with { UsageIndicator = "T" }).Validate(document, EdiDirection.Outbound));
    }

    [TestCase("*")]
    [TestCase("~")]
    [TestCase("^")]
    [TestCase(":")]
    [TestCase("é")]
    [TestCase("\n")]
    public void Unsafe_scalar_data_is_rejected_not_rewritten(string unsafeText)
    {
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, "PO1", Date,
            [new(1, 1m, 1m, "EA", "PART" + unsafeText)], At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, "PO" + unsafeText, Date,
            [new(1, 1m, 1m, "EA", null)], At));
    }

    [Test]
    public void Unsupported_setup_empty_orders_lengths_and_units_are_blocked()
    {
        Demo850Line[] lines = [new(1, 1, 1, "EA", "PART")];
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), false, "PO1", Date, lines, At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile() with { TransactionSets = ["810"] }, true, "PO1", Date, lines, At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile() with { GroupVersion = "004010" }, true, "PO1", Date, lines, At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, "PO1", Date, [], At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, new string('X', 23), Date, lines, At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, "PO1", Date, [lines[0] with { StockingUnit = "MYSTERY" }], At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, "PO1", Date, [lines[0] with { VendorItemNumber = new string('A', 49) }], At));
        Assert.Throws<ArgumentException>(() => Demo850.Build(Profile(), true, "PO1", Date, [lines[0] with { Quantity = 1.00001m }], At));
    }

    [TestCase("M", "MR")]
    [TestCase("L", "LT")]
    [TestCase("BX", "BX")]
    public void Units_are_explicitly_mapped_without_quantity_conversion(string from, string to)
    {
        Assert.That(Demo850.Build(Profile(), true, "PO1", Date, [new(1, 3, 2, from, null)], At),
            Does.Contain($"PO1*1*3*{to}*2~"));
    }
}
