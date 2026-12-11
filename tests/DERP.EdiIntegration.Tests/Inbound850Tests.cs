using DERP.EDI;

namespace DERP.EdiIntegration.Tests;

public sealed class Inbound850Tests
{
    internal static string Example(string item = "ITEM-1", string po = "CUSTOMER-PO-1") =>
        Demo850.Build(Demo850Tests.Profile() with
        {
            Local = new() { InterchangeId = "ACME", ApplicationId = "ACME" },
            Remote = new() { InterchangeId = "DERP", ApplicationId = "DERP" }
        }, true, po, new(2026, 11, 15), [new(1, 2.3456m, 10.1234m, "EA", item)], new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero));

    [Test]
    public void Original_order_preserves_reference_date_and_exact_values()
    {
        var order = Inbound850.Read(X12Codec.Read(Example()));
        Assert.Multiple(() =>
        {
            Assert.That(order.PurchaseOrderNumber, Is.EqualTo("CUSTOMER-PO-1"));
            Assert.That(order.Date, Is.EqualTo(new DateOnly(2026, 11, 15)));
            var line = order.Lines.Single();
            Assert.That((line.Number, line.SellerItemNumber, line.Quantity, line.Unit, line.UnitPrice), Is.EqualTo(("1", "ITEM-1", 2.3456m, "EA", 10.1234m)));
            Assert.That(line.ProductIdentifiers, Is.EqualTo(new[] { new X12ProductIdentifier("VP", "ITEM-1") }));
            Assert.That(order.Notices, Is.Not.Empty);
        });
    }

    [TestCase("BEG*00*SA", "BEG*01*SA")]
    [TestCase("005010", "004010")]
    [TestCase("20261115", "20260230")]
    [TestCase("2.3456*EA", "0*EA")]
    [TestCase("2.3456*EA", "1.00001*EA")]
    [TestCase("*10.1234**VP", "*-1**VP")]
    [TestCase("**VP*ITEM-1", "*PE*VP*ITEM-1")]
    [TestCase("**VP*ITEM-1", "**B*ITEM-1")]
    [TestCase("CTT*1", "CTT*2")]
    public void Unsupported_or_invalid_orders_are_rejected(string from, string to)
    {
        Assert.Throws<X12Exception>(() => Inbound850.Read(X12Codec.Read(Example().Replace(from, to))));
    }

    [Test]
    public void Unsupported_terms_are_not_silently_dropped_and_missing_lines_block()
    {
        var doc = X12Codec.Read(Example());
        doc.Segments.Insert(4, new("SAC", ["C", "D240", "", "", "100"]));
        doc.Segments.Single(s => s.Tag == "SE").Elements[0] = "6";
        Assert.Throws<X12Exception>(() => Inbound850.Read(doc));
        doc = X12Codec.Read(Example());
        doc.Segments.RemoveAll(s => s.Tag == "PO1");
        doc.Segments.Single(s => s.Tag == "CTT").Elements[0] = "0";
        doc.Segments.Single(s => s.Tag == "SE").Elements[0] = "4";
        Assert.Throws<X12Exception>(() => Inbound850.Read(doc));
    }

    [Test]
    public void All_supplied_product_pairs_are_retained_without_requiring_a_seller_number()
    {
        var doc = X12Codec.Read(Example().Replace("**VP*ITEM-1", "**BP*BUYER-1*UP*123456789012*VN*VENDOR-1*VP*SELLER-1"));
        var line = Inbound850.Read(doc).Lines.Single();
        Assert.That(line.ProductIdentifiers, Is.EqualTo(new[] { new X12ProductIdentifier("BP", "BUYER-1"), new("UP", "123456789012"), new("VN", "VENDOR-1"), new("VP", "SELLER-1") }));
        var buyerOnly = Inbound850.Read(X12Codec.Read(Example().Replace("**VP*ITEM-1", "**BP*BUYER-1"))).Lines.Single();
        Assert.That(buyerOnly.SellerItemNumber, Is.Empty);
        Assert.That(buyerOnly.ProductIdentifiers.Single().Identifier, Is.EqualTo("BUYER-1"));
    }

    [Test]
    public void Imported_money_cannot_overflow_sales_totals()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => DERP.OrderToCash.SalesAccounting.ValidateImportedLines(
            [new(id, "ITEM", "EA", 999999999999999m, 999999999999999m)]));
    }

    [Test]
    public void Informational_addresses_remain_available_in_generic_document()
    {
        var doc = X12Codec.Read(Example());
        doc.Segments.Insert(4, new("N1", ["ST", "<script>Customer</script>"]));
        doc.Segments.Single(s => s.Tag == "SE").Elements[0] = "6";
        Assert.That(Inbound850.Read(doc).Lines, Has.Count.EqualTo(1));
        Assert.That(doc.Segments[4].Elements[1], Does.Contain("<script>"));
    }
}
