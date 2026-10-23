using DERP.Abstractions;
using DERP.ProcureToPay;
using DERP.Purchasing;
using DERP.Web.Pages;

namespace DERP.Web.Tests;

public sealed class OperationFailureTests
{
    private static OperationFailure Failure(string operation, string check, PurchaseOrderStatus status = PurchaseOrderStatus.Accepted,
        bool prepay = false) =>
        PurchaseOrderFailure.Describe(operation,
            new DecisionEvaluation("blocked", [new(check, DecisionState.Failed, "Diagnostic question?")]),
            Guid.NewGuid(), Guid.NewGuid(), status, prepay, false);

    [Test]
    public void Resubmitting_an_accepted_order_explains_the_state_without_offering_revision()
    {
        var failure = Failure("SubmitPurchaseOrder", "draft");
        Assert.That(failure.Reasons.Single().Message, Does.Contain("Only draft").And.Contain("accepted").And.Not.Contain("?"));
        Assert.That(failure.Reasons.Single().Actions.Any(a => a.Operation == "Revise"), Is.False);
        Assert.That(failure.Reasons.Single().Code, Is.EqualTo("SubmitPurchaseOrder.draft"));
    }

    [Test]
    public void Rejected_order_can_navigate_to_revision()
    {
        var reason = Failure("SubmitPurchaseOrder", "draft", PurchaseOrderStatus.Rejected).Reasons.Single();
        Assert.That(reason.Actions.Single().Operation, Is.EqualTo("Revise"));
    }

    [Test]
    public void Funding_failure_has_payment_entry_and_assignment_destinations()
    {
        var reason = Failure("ReceivePurchaseOrder", "credit", prepay: true).Reasons.Single();
        Assert.That(reason.Actions.All(a => a.Page == "/ProcureToPay/Orders/Details"), Is.True);
        Assert.That(reason.Actions[0].Id, Is.Not.Null);
        Assert.That(reason.Actions[0].Fragment, Is.EqualTo("order-workspace"));
        Assert.That(reason.Actions[1].Operation, Is.EqualTo("AssignPayment"));
    }

    [Test]
    public void Permission_failure_does_not_offer_a_bypass()
    {
        var reason = Failure("SubmitPurchaseOrder", "permitted").Reasons.Single();
        Assert.That(reason.Actions, Is.Empty);
        Assert.That(reason.Message, Does.Contain("permission"));
    }

    [TestCase("AddPurchaseOrderLine")]
    [TestCase("ChangePurchaseOrderLine")]
    [TestCase("SubmitPurchaseOrder")]
    [TestCase("RevisePurchaseOrder")]
    [TestCase("CancelPurchaseOrder")]
    [TestCase("ClosePurchaseOrder")]
    [TestCase("SchedulePurchaseOrderLine")]
    [TestCase("ReceivePurchaseOrder")]
    [TestCase("AssignOrderPayment")]
    [TestCase("PrepareVendorInvoice")]
    public void Every_current_order_transition_check_has_declarative_recovery_copy(string operation)
    {
        foreach (var node in PurchasingAccounting.OperationGraph(operation).Nodes)
        {
            var reason = Failure(operation, node.Id).Reasons.Single();
            Assert.That(reason.Message, Does.Not.Contain("?").And.Not.Contain("A required business check"), node.Id);
            Assert.That(reason.Code, Is.EqualTo(operation + "." + node.Id));
        }
    }

    [Test]
    public void Unknown_checks_do_not_invent_actions_or_present_question_labels()
    {
        var reason = Failure("FutureOperation", "future").Reasons.Single();
        Assert.That(reason.Actions, Is.Empty);
        Assert.That(reason.Message, Does.Not.Contain("Diagnostic question"));
    }
}
