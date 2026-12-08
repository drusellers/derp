using DERP.Abstractions;
using DERP.Processes;
using DERP.Web.Pages;
using DERP.Web.Processes;

namespace DERP.Web.Tests;

public sealed class OrderProcessEvaluationTests
{
    internal static OrderLearningFacts Facts(bool purchasing = false) => new(
        OrderId: Guid.NewGuid(), Number: "000001", Partner: "Partner", Lifecycle: "Accepted", Purchasing: purchasing,
        EntryCaptured: true, Lines: 2, ScheduledLines: 1, FullGoodsLines: 1, AnyGoods: true, AllocatedLines: 0, AnyAllocated: false,
        FullInvoicedLines: 1, AnyInvoiced: true, DraftInvoices: 0, PostedInvoices: 1, OpenInvoiceBalance: 50, CanPrepare: true, OrderTotal: 100,
        Credit: new("NET30", 1000, 0, 100, 0, false), Finance: new([], [], false, false), Previews: [],
        Permissions: new HashSet<string> { "edit", "schedule", "goods", "prepare", "cash", "apply", "assign", "allocate" }, Documents: []);

    [TestCase(false)]
    [TestCase(true)]
    public void Partial_physical_processing_billing_and_settlement_have_independent_available_activities(bool purchasing)
    {
        var facts = Facts(purchasing);
        var result = OrderProcessEvaluation.Evaluate(facts).ToDictionary(s => s.StepKey);
        Assert.That(result["goods"].Completion, Is.EqualTo(StepCompletion.Partial));
        Assert.That(result["invoice"].Completion, Is.EqualTo(StepCompletion.Partial));
        foreach (var key in new[] { "goods", "invoice", "cash", "apply", "schedule" })
            Assert.That(result[key].Readiness, Is.EqualTo(StepReadiness.Available), key);
        Assert.That(result["prepayment"].Readiness, Is.EqualTo(StepReadiness.NotApplicable));
        Assert.That(result["accounting"].Completion, Is.EqualTo(StepCompletion.NotStarted));
        Assert.That(result["goods"].CompletedQuantity, Is.EqualTo(1)); // Fully processed lines, never mixed item UOM totals.
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Closure_does_not_mark_open_invoices_as_settled_or_prevent_application(bool purchasing)
    {
        var result = OrderProcessEvaluation.Evaluate(Facts(purchasing) with { Lifecycle = "Closed", FullGoodsLines = 2, FullInvoicedLines = 2 }).ToDictionary(s => s.StepKey);
        Assert.That(result["close"].Completion, Is.EqualTo(StepCompletion.Completed));
        Assert.That(result["apply"].Readiness, Is.EqualTo(StepReadiness.Available));
        Assert.That(result["apply"].Completion, Is.EqualTo(StepCompletion.NotStarted));
        Assert.That(result["goods"].Completion, Is.EqualTo(StepCompletion.Completed));
        Assert.That(result["approval"].Readiness, Is.EqualTo(StepReadiness.NotApplicable));
    }

    [Test]
    public void Unrelated_partner_cash_is_not_order_progress_and_bounded_lists_do_not_prove_cash_completion()
    {
        var facts = Facts();
        var unrelated = new OrderCashRow(Guid.NewGuid(), "RC-1", "Posted", new(2026, 1, 15), 100, 100, Guid.NewGuid(), null, true, true, null, false);
        var result = OrderProcessEvaluation.Evaluate(facts with { Finance = new([unrelated], [], false, false) }).Single(s => s.StepKey == "cash");
        Assert.That(result.Completion, Is.EqualTo(StepCompletion.NotStarted));
        Assert.That(result.CompletedQuantity, Is.Zero);
        var related = unrelated with { SourceOrderId = facts.OrderId };
        Assert.That(OrderProcessEvaluation.Evaluate(facts with { Finance = new([related], [], false, false) }).Single(s => s.StepKey == "cash").Completion, Is.EqualTo(StepCompletion.Completed));
        Assert.That(OrderProcessEvaluation.Evaluate(facts with { Finance = new([related], [], true, false) }).Single(s => s.StepKey == "cash").Completion, Is.EqualTo(StepCompletion.Partial));
    }

    [Test]
    public void Prepayment_blocks_release_but_does_not_invent_a_billing_sequence_or_accounting_review()
    {
        var facts = Facts() with { Credit = new("PREPAY", 0, 0, 100, 25, true) };
        var result = OrderProcessEvaluation.Evaluate(facts).ToDictionary(s => s.StepKey);
        Assert.That(result["goods"].Readiness, Is.EqualTo(StepReadiness.Blocked));
        Assert.That(result["invoice"].Readiness, Is.EqualTo(StepReadiness.Available));
        Assert.That(result["prepayment"].Completion, Is.EqualTo(StepCompletion.Partial));
        Assert.That(result["prepayment"].CompletedQuantity, Is.EqualTo(25));
        var evidence = new ProcessDocumentLink("Invoice journal", "/Finance/Journals/Details", Guid.NewGuid(), "journal");
        Assert.That(OrderProcessEvaluation.Evaluate(facts with { Documents = [evidence] }).Single(s => s.StepKey == "accounting").Completion, Is.EqualTo(StepCompletion.NotStarted));
    }

    [Test]
    public void Definitions_cover_real_OTC_and_PTP_steps_and_RTR_has_no_fake_execution_destinations()
    {
        var registry = new ProcessRegistry([ProcessMap.OrderToCash, ProcessMap.ProcureToPay, ProcessMap.ReturnToRefund]);
        foreach (var key in new[] { "order-to-cash", "procure-to-pay" })
        {
            var definition = registry.Find(key)!;
            Assert.That(definition.Version, Is.EqualTo(2));
            Assert.That(definition.Steps!.Select(s => s.Key), Does.Contain("approval").And.Contain("goods").And.Contain("invoice").And.Contain("cash").And.Contain("apply"));
            Assert.That(definition.Steps!.Where(s => s.Key is "goods" or "invoice" or "cash" or "apply").All(s => s.Repeatable), Is.True);
        }
        var rtr = registry.Find("return-to-refund")!;
        Assert.That(rtr.Steps, Has.Count.EqualTo(7));
        Assert.That(rtr.Steps!.All(s => s.UnavailableReason is not null && s.DestinationId is null && s.Operation is null), Is.True);
        Assert.That(rtr.OrientationNote, Does.Contain("ReturnOrder").And.Contain("COGS"));
        Assert.Throws<ArgumentException>(() => new ProcessRegistry([rtr with { Steps = [rtr.Steps![0] with { DestinationId = "sales-process" }] }]));
    }
}
