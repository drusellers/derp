using DERP.Abstractions;

namespace DERP.Sales.Tests;

public sealed class OrderDecisionTests
{
    [Test]
    public void Definition_drives_execution_and_mermaid_with_unvisited_decisions_explicit()
    {
        var order = new SalesOrder(Guid.NewGuid(), new DateOnly(2026, 10, 20));
        var denied = order.Submit(true, false);
        Assert.That(denied.Outcome, Is.EqualTo("denied"));
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Draft));
        Assert.That(denied.Steps.Skip(1).Select(s => s.State), Is.All.EqualTo(DecisionState.NotEvaluated));
        var graph = SalesOrder.SubmissionGraph;
        foreach (var node in graph.Nodes)
        {
            Assert.That(graph.ToMermaid(), Does.Contain($"{node.Id} -->|Yes| {node.Yes}"));
            Assert.That(graph.ToMermaid(), Does.Contain($"{node.Id} -->|No| {node.No}"));
        }
    }

    [Test]
    public void Submission_waits_for_review_and_returned_orders_require_revision()
    {
        var order = new SalesOrder(Guid.NewGuid(), new DateOnly(2026, 10, 20));
        Assert.That(order.Submit(true, true).Outcome, Is.EqualTo("blocked"));
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Draft));
        var line = order.AddLine(Guid.NewGuid(), 1, 10);
        Assert.That(order.Submit(true, true).Outcome, Is.EqualTo("submitted"));
        Assert.That(order.Status, Is.EqualTo(OrderStatus.PendingApproval));
        Assert.Throws<InvalidOperationException>(() => order.ChangeLine(line.Id, 2, 12));
        order.ReturnForChanges();
        Assert.Throws<InvalidOperationException>(() => order.ChangeLine(line.Id, 2, 12));
        order.Revise();
        order.ChangeLine(line.Id, 2, 12);
        Assert.That(order.Submit(true, true).Outcome, Is.EqualTo("submitted"));
        Assert.That(order.EvaluateSubmission(true, true, approval: true).Outcome, Is.EqualTo("accepted"));
        order.Approve();
        Assert.Throws<InvalidOperationException>(() => order.ChangeLine(line.Id, 1, 10));
        Assert.Throws<InvalidOperationException>(() => order.AddLine(Guid.NewGuid(), 1, 10));
        Assert.That(order.Submit(true, true).Outcome, Is.EqualTo("blocked"));
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Accepted));
    }

    [Test]
    public void Decision_evaluation_errors_do_not_become_business_rejections()
    {
        var error = Assert.Throws<DecisionEvaluationException>(() => SalesOrder.SubmissionGraph.Evaluate(_ => throw new TimeoutException()));
        Assert.That(error!.InnerException, Is.TypeOf<TimeoutException>());
        Assert.That(error.Evaluation.Outcome, Is.EqualTo("error"));
        Assert.That(error.Evaluation.Steps.First().State, Is.EqualTo(DecisionState.Unknown));
        Assert.That(error.Evaluation.Steps.Skip(1).Select(s => s.State), Is.All.EqualTo(DecisionState.NotEvaluated));
    }
}
