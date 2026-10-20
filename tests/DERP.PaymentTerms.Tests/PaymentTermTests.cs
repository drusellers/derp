namespace DERP.PaymentTerms.Tests;

public sealed class PaymentTermTests
{
    [Test]
    public void Terms_normalize_codes_and_use_calendar_days_without_confusing_prepay_with_net_zero()
    {
        var date = new DateOnly(2026, 1, 31);
        var net = new PaymentTerm(" net30 ", "Net 30", PaymentTermKind.NetDays, 30);
        Assert.That(net.Code, Is.EqualTo("NET30"));
        Assert.That(net.Snapshot().DueDate(date), Is.EqualTo(new DateOnly(2026, 3, 2)));
        Assert.That(PaymentTerm.Prepay.DueDate(date), Is.EqualTo(date));
        var netZero = new PaymentTerm("NET0", "Due on receipt", PaymentTermKind.NetDays);
        Assert.That(netZero.Kind, Is.Not.EqualTo(PaymentTerm.Prepay.Kind));
    }
    [TestCase("", PaymentTermKind.NetDays, 30)]
    [TestCase("-BAD", PaymentTermKind.NetDays, 30)]
    [TestCase("BAD CODE", PaymentTermKind.NetDays, 30)]
    [TestCase("NET", PaymentTermKind.NetDays, -1)]
    [TestCase("NET", PaymentTermKind.NetDays, 3651)]
    [TestCase("PREPAY", PaymentTermKind.Prepay, 1)]
    [TestCase("BAD", (PaymentTermKind)99, 0)]
    public void Invalid_definitions_are_rejected(string code, PaymentTermKind kind, int days) =>
        Assert.Throws<ArgumentException>(() => new PaymentTerm(code, "Description", kind, days));

    [Test]
    public void Credit_is_inclusive_at_the_limit_and_prepay_requires_full_document_funding()
    {
        Assert.That(new CreditCheck("NET30", 100, 100, 50, 0, false).ReleaseAllowed, Is.True);
        Assert.That(new CreditCheck("NET30", 100, 100.01m, 50, 0, false).CreditAllowed, Is.False);
        var prepay = new CreditCheck("PREPAY", 0, 500, 100, 99.99m, true);
        Assert.That(prepay.CreditAllowed, Is.True, "An unfunded prepay order may be accepted.");
        Assert.That(prepay.ReleaseAllowed, Is.False);
        Assert.That((prepay with { Funded = 100 }).ReleaseAllowed, Is.True);
        Assert.That(new CreditCheck("NET0", 0, 1, 1, 0, false).CreditAllowed, Is.False, "Zero is never unlimited.");
    }
}
