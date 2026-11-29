using DERP.Abstractions;

namespace DERP.Purchasing.Tests;

public sealed class PurchaseWorkflowTests
{
    [Test]
    public void Submission_waits_for_approval_and_preserves_non_mutating_previews()
    {
        var order = new PurchaseOrder(Guid.NewGuid(),new(2026,10,20));
        Assert.That(order.EvaluateSubmission(true).Outcome,Is.EqualTo("blocked"));
        Assert.That(order.Status,Is.EqualTo(PurchaseOrderStatus.Draft));
        Assert.That(order.Submit(true).Outcome,Is.EqualTo("blocked"));
        order.AddLine(Guid.NewGuid(),1,2);
        Assert.That(order.EvaluateSubmission(false).Steps.Single(s => s.Id == "lines").State,Is.EqualTo(DecisionState.NotEvaluated));
        Assert.That(order.Submit(true).Outcome,Is.EqualTo("submitted"));
        Assert.That(order.Status, Is.EqualTo(PurchaseOrderStatus.PendingApproval));
        Assert.That(order.Submit(true).Outcome,Is.EqualTo("blocked"));
        Assert.Throws<InvalidOperationException>(() => order.AddLine(Guid.NewGuid(),1,2));
        order.WithdrawSubmission();
        order.Submit(true);
        order.ReturnForChanges();
        Assert.Throws<InvalidOperationException>(() => order.AddLine(Guid.NewGuid(),1,2));
        order.Revise();
        order.Submit(true);
        Assert.That(order.EvaluateSubmission(true, approval: true).Outcome, Is.EqualTo("accepted"));
        order.Approve();
        order.Close();
        Assert.Throws<InvalidOperationException>(() => order.Cancel());
        Assert.That(PurchaseOrder.SubmissionGraph.ToMermaid(),Does.Contain("Submitted; awaiting approval"));
    }
    [Test]
    public void Receipt_line_value_rounding_is_retained_independently_from_selling_price()
    {
        var receipt = new PurchaseReceipt(Guid.NewGuid(),Guid.NewGuid(),new(2026,10,20),Guid.NewGuid());
        receipt.AddLine(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"Item","KG",3,0.3333m);
        Assert.That(receipt.Total,Is.EqualTo(1));
        Assert.That(receipt.Lines.Single().Amount,Is.EqualTo(1));
        Assert.That(receipt.Lines.Single().StockingUnit,Is.EqualTo("KG"));
    }
}
