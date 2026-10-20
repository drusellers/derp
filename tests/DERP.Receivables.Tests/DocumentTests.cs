using DERP.Receivables;

namespace DERP.Receivables.Tests;

public sealed class DocumentTests
{
    private static readonly DateOnly Date = new(2026, 10, 20);
    private static Invoice Invoice() => new(Guid.NewGuid(), Guid.NewGuid(), "Customer", Guid.NewGuid(), Date, Date.AddDays(30));

    [Test]
    public void Line_rounding_is_away_from_zero_and_total_is_sum_of_rounded_lines()
    {
        var invoice = Invoice();
        invoice.AddLine(Guid.NewGuid(), Guid.NewGuid(), "First", 1m, 1.005m);
        invoice.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Second", 1m, 1.005m);
        Assert.That(invoice.Total, Is.EqualTo(2.02m));
        Assert.That(invoice.Lines.Select(l => l.Amount), Is.All.EqualTo(1.01m));
    }

    [Test]
    public void Posting_preserves_identity_and_blocks_further_lines()
    {
        var invoice = Invoice();
        invoice.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Service", 2, 50);
        var journal = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);
        invoice.Post(journal, Date, at, "tester");
        Assert.Multiple(() =>
        {
            Assert.That(invoice.Total, Is.EqualTo(100));
            Assert.That(invoice.Status, Is.EqualTo(DocumentStatus.Posted));
            Assert.That(invoice.JournalEntryId, Is.EqualTo(journal));
            Assert.That(invoice.AccountingDate, Is.EqualTo(Date));
            Assert.That(invoice.PostedAt, Is.EqualTo(at));
            Assert.That(invoice.PostedBy, Is.EqualTo("tester"));
        });
        Assert.Throws<InvalidOperationException>(() => invoice.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Extra", 1, 1));
        Assert.Throws<InvalidOperationException>(() => invoice.Post(journal, Date, at, "tester"));
    }

    [Test]
    public void Empty_and_zero_total_invoices_cannot_post()
    {
        var invoice = Invoice();
        Assert.Throws<InvalidOperationException>(() => invoice.Post(Guid.NewGuid(), Date, DateTimeOffset.UtcNow, "tester"));
        invoice.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Free", 1, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => invoice.Post(Guid.NewGuid(), Date, DateTimeOffset.UtcNow, "tester"));
    }

    [TestCase(0, 1)]
    [TestCase(-1, 1)]
    [TestCase(1.00001, 1)]
    [TestCase(1, -1)]
    [TestCase(1, 1.00001)]
    public void Quantities_and_prices_are_validated(decimal quantity, decimal price)
    {
        var invoice = Invoice();
        Assert.Throws<ArgumentException>(() => invoice.AddLine(Guid.NewGuid(), Guid.NewGuid(), "Service", quantity, price));
        Assert.That(invoice.Total, Is.Zero);
        Assert.That(invoice.Lines, Is.Empty);
    }

    [Test]
    public void Duplicate_source_line_is_rejected()
    {
        var invoice = Invoice();
        var lineId = Guid.NewGuid();
        invoice.AddLine(lineId, Guid.NewGuid(), "Service", 1, 10);
        Assert.Throws<InvalidOperationException>(() => invoice.AddLine(lineId, Guid.NewGuid(), "Again", 1, 10));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(1.001)]
    public void Receipt_and_application_require_positive_two_decimal_amounts(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Receipt(Guid.NewGuid(), Guid.NewGuid(), Date, amount, "Bank"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReceiptApplication(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), amount, Date));
    }

    [Test]
    public void Receipt_posting_requires_audit_and_blocks_reposting()
    {
        var receipt = new Receipt(Guid.NewGuid(), Guid.NewGuid(), Date, 40, "Bank");
        Assert.Throws<ArgumentException>(() => receipt.Post(Guid.NewGuid(), Date, default, "tester"));
        Assert.That(receipt.Status, Is.EqualTo(DocumentStatus.Draft));
        receipt.Post(Guid.NewGuid(), Date, DateTimeOffset.UtcNow, "tester");
        Assert.Throws<InvalidOperationException>(() => receipt.Post(Guid.NewGuid(), Date, DateTimeOffset.UtcNow, "tester"));
    }

    [Test]
    public void Due_date_cannot_precede_invoice_date() =>
        Assert.Throws<ArgumentException>(() => new Invoice(Guid.NewGuid(), Guid.NewGuid(), "Customer", Guid.NewGuid(), Date, Date.AddDays(-1)));
}
