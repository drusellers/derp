using DERP.Stock;

namespace DERP.Stock.Tests;

[TestFixture]
public sealed class MovingAverageCostTests
{
    [Test]
    public void Differently_priced_receipts_produce_a_weighted_issue_and_remaining_value()
    {
        var pool = MovingAverageCost.Receive(new(0, 0), 10, 100);
        pool = MovingAverageCost.Receive(pool, 10, 140);
        var issue = MovingAverageCost.Issue(pool, 5);
        Assert.Multiple(() =>
        {
            Assert.That(issue.Value, Is.EqualTo(60m));
            Assert.That(issue.Remaining, Is.EqualTo(new CostPoolBalance(15, 180)));
        });
    }

    [Test]
    public void Full_depletion_consumes_the_exact_remainder_after_rounded_issues()
    {
        var first = MovingAverageCost.Issue(new(3, 1), 1);
        var second = MovingAverageCost.Issue(first.Remaining, 1);
        var last = MovingAverageCost.Issue(second.Remaining, 1);
        Assert.Multiple(() =>
        {
            Assert.That(first.Value, Is.EqualTo(.33m));
            Assert.That(second.Value, Is.EqualTo(.34m));
            Assert.That(last.Value, Is.EqualTo(.33m));
            Assert.That(last.Remaining, Is.EqualTo(new CostPoolBalance(0, 0)));
            Assert.That(first.Value + second.Value + last.Value, Is.EqualTo(1m));
        });
    }

    [Test]
    public void Fractional_stock_uses_retained_value_not_a_rounded_display_average()
    {
        var issue = MovingAverageCost.Issue(new(.0003m, .01m), .0002m);
        Assert.That(issue, Is.EqualTo(new CostIssue(new(.0001m, 0), .01m)));
    }

    [Test]
    public void Half_cent_rounds_away_from_zero_and_zero_value_remaining_stock_is_valid()
    {
        var issue = MovingAverageCost.Issue(new(2, .01m), 1);
        var last = MovingAverageCost.Issue(issue.Remaining, 1);
        Assert.Multiple(() =>
        {
            Assert.That(issue.Value, Is.EqualTo(.01m));
            Assert.That(issue.Remaining, Is.EqualTo(new CostPoolBalance(1, 0)));
            Assert.That(last.Value, Is.Zero);
            Assert.That(last.Remaining, Is.EqualTo(new CostPoolBalance(0, 0)));
        });
    }

    [Test]
    public void Free_stock_is_explicit_and_blends_with_valued_stock()
    {
        var pool = MovingAverageCost.Receive(new(2, 10), 3, 0);
        Assert.That(MovingAverageCost.Issue(pool, 1).Value, Is.EqualTo(2m));
        Assert.That(MovingAverageCost.Issue(new(1, 0), 1).Value, Is.Zero);
    }

    [Test]
    public void Transfer_conserves_quantity_and_value_between_different_cost_pools()
    {
        var transfer = MovingAverageCost.Transfer(new(3, 1), new(2, 20), 2);
        Assert.Multiple(() =>
        {
            Assert.That(transfer.Value, Is.EqualTo(.67m));
            Assert.That(transfer.Source, Is.EqualTo(new CostPoolBalance(1, .33m)));
            Assert.That(transfer.Destination, Is.EqualTo(new CostPoolBalance(4, 20.67m)));
            Assert.That(transfer.Source.Value + transfer.Destination.Value, Is.EqualTo(21m));
            Assert.That(transfer.Source.Quantity + transfer.Destination.Quantity, Is.EqualTo(5m));
        });
    }

    [Test]
    public void Maximum_precision_inputs_do_not_overflow_intermediate_multiplication()
    {
        var pool = new CostPoolBalance(999999999999999.9999m, 99999999999999999.99m);
        var issue = MovingAverageCost.Issue(pool, 500000000000000m);
        Assert.Multiple(() =>
        {
            Assert.That(issue.Value, Is.EqualTo(50000000000000000m));
            Assert.That(issue.Remaining.Value + issue.Value, Is.EqualTo(pool.Value));
            Assert.That(MovingAverageCost.Issue(pool, pool.Quantity).Remaining, Is.EqualTo(new CostPoolBalance(0, 0)));
        });
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("0.00001")]
    [TestCase("1000000000000000")]
    public void Invalid_transaction_quantities_are_rejected(string input)
    {
        var quantity = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Issue(new(10, 10), quantity));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Receive(new(10, 10), quantity, 1));
        });
    }

    [TestCase("-0.01")]
    [TestCase("0.001")]
    [TestCase("100000000000000000")]
    public void Invalid_receipt_values_are_rejected_without_rounding(string input)
    {
        var value = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Receive(new(0, 0), 1, value));
    }

    [Test]
    public void Invalid_pool_shapes_and_negative_inventory_are_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => MovingAverageCost.Receive(new(0, 1), 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Issue(new(-1, 0), 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Issue(new(.00001m, 1), .0001m));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Issue(new(1, -1), 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Issue(new(1, .001m), 1));
            Assert.Throws<InvalidOperationException>(() => MovingAverageCost.Issue(new(1, 1), 2));
            Assert.Throws<InvalidOperationException>(() => MovingAverageCost.Issue(new(0, 0), 1));
        });
    }

    [Test]
    public void Receipts_and_transfers_reject_pool_overflow()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Receive(new(999999999999999.9999m, 0), .0001m, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Receive(new(1, 99999999999999999.99m), 1, .01m));
            Assert.Throws<ArgumentOutOfRangeException>(() => MovingAverageCost.Transfer(new(1, 1), new(1, 99999999999999999.99m), 1));
        });
    }

    [Test]
    public void Repeated_fractional_issues_conserve_the_original_receipt_value()
    {
        var pool = MovingAverageCost.Receive(new(0, 0), 1, 1.23m);
        decimal issued = 0;
        for (var i = 0; i < 100; i++)
        {
            var issue = MovingAverageCost.Issue(pool, .01m);
            issued += issue.Value;
            pool = issue.Remaining;
        }
        Assert.Multiple(() =>
        {
            Assert.That(issued, Is.EqualTo(1.23m));
            Assert.That(pool, Is.EqualTo(new CostPoolBalance(0, 0)));
        });
    }
}
