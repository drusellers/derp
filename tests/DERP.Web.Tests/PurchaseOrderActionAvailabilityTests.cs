using DERP.Abstractions;
using DERP.Purchasing;
using DERP.Web.Pages;

namespace DERP.Web.Tests;

public sealed class PurchaseOrderActionAvailabilityTests
{
    private static OperationAvailability State(string action, PurchaseOrderStatus status = PurchaseOrderStatus.Accepted,
        bool lines = true, bool outstanding = true, bool unreserved = false, bool release = true, bool payments = false,
        OperationPreview? preview = null) =>
        PurchaseOrderActions.Describe(action, status, lines, outstanding, unreserved, release, payments, preview);

    [TestCase("ChangeLine")]
    [TestCase("Receive")]
    [TestCase("PrepareInvoice")]
    [TestCase("Schedule")]
    [TestCase("PreviewSchedule")]
    [TestCase("AssignPayment")]
    public void Terminal_orders_do_not_offer_more_work(string action)
    {
        Assert.That(State(action, PurchaseOrderStatus.Closed, unreserved: true, payments: true).Available, Is.False);
        Assert.That(State(action, PurchaseOrderStatus.Cancelled, unreserved: true, payments: true).Available, Is.False);
    }

    [Test]
    public void Input_dependent_forms_are_not_blocked_just_because_inputs_are_not_yet_entered()
    {
        Assert.That(State("Receive").Available, Is.True);
        Assert.That(State("Schedule").Available, Is.True);
        Assert.That(State("PrepareInvoice", unreserved: true).Available, Is.True);
    }

    [Test]
    public void Known_prerequisites_control_forms()
    {
        Assert.Multiple(() =>
        {
            Assert.That(State("ChangeLine").Available, Is.False);
            Assert.That(State("ChangeLine", PurchaseOrderStatus.Draft).Available, Is.True);
            Assert.That(State("ChangeLine", PurchaseOrderStatus.Draft, lines: false).Available, Is.False);
            Assert.That(State("Schedule", lines: false).Available, Is.False);
            Assert.That(State("Receive", PurchaseOrderStatus.Draft).Available, Is.False);
            Assert.That(State("Receive", release: false).Available, Is.False);
            Assert.That(State("Receive", outstanding: false).Available, Is.False);
            Assert.That(State("PrepareInvoice", unreserved: false).Available, Is.False);
            Assert.That(State("PrepareInvoice", unreserved: true, release: false).Available, Is.True,
                "A receipt can be invoiced even if a later credit hold blocks more receiving.");
            Assert.That(State("AssignPayment", payments: false).Available, Is.False);
            Assert.That(State("AssignPayment", payments: true).Available, Is.True);
        });
    }

    [TestCase("accepted", true)]
    [TestCase("submitted", true)]
    [TestCase("rejected", false)]
    [TestCase("blocked", false)]
    [TestCase("denied", false)]
    public void Lifecycle_availability_uses_explicit_submission_and_review_outcomes(string outcome, bool expected)
    {
        var preview = new OperationPreview(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
            "SubmitPurchaseOrder", new DecisionEvaluation(outcome, [new("draft", DecisionState.Failed, "Question?")]));
        var state = State("Submit", preview: preview);
        Assert.That(state.Available, Is.EqualTo(expected));
        Assert.That(state.Preview, Is.SameAs(preview));
        Assert.That(state.Summary, Does.Not.Contain("?"));
    }
}
