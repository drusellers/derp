using DERP.Abstractions;
using DERP.OrderToCash;
using DERP.Sales;
using DERP.Web.Pages;

namespace DERP.Web.Tests;

public sealed class ShipmentFailureTests
{
    [Test]
    public void Date_failure_names_both_dates_and_allows_same_day_shipping()
    {
        var evaluation = new DecisionEvaluation("blocked", [new("date", DecisionState.Failed, "Diagnostic question?")]);
        var reason = ShipmentFailure.Describe(evaluation, new(2026, 10, 30), new(2026, 10, 22), OrderStatus.Accepted, false).Reasons.Single();
        Assert.That(reason.Code, Is.EqualTo("ShipOrder.date"));
        Assert.That(reason.Message, Does.Contain("Shipment date 2026-10-22 is before order date 2026-10-30.")
            .And.Contain("on or after 2026-10-30").And.Contain("not the requested delivery date"));
    }

    [Test]
    public void Missing_date_requests_an_actual_shipment_date()
    {
        var evaluation = new DecisionEvaluation("blocked", [new("date", DecisionState.Failed, "Diagnostic question?")]);
        var reason = ShipmentFailure.Describe(evaluation, new(2026, 10, 30), null, OrderStatus.Accepted, false).Reasons.Single();
        Assert.That(reason.Message, Is.EqualTo("Enter the actual shipment date on or after order date 2026-10-30."));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Every_shipment_check_has_recovery_copy_instead_of_a_graph_question(bool prepay)
    {
        foreach (var node in SalesAccounting.OperationGraph("ShipOrder").Nodes)
        {
            var evaluation = new DecisionEvaluation("blocked", [new(node.Id, DecisionState.Failed, "Diagnostic question?")]);
            var reason = ShipmentFailure.Describe(evaluation, new(2026, 10, 30), new(2026, 10, 22), OrderStatus.Draft, prepay).Reasons.Single();
            Assert.That(reason.Message, Does.Not.Contain("?").And.Not.Contain("A required shipment check"), node.Id);
            Assert.That(reason.Code, Is.EqualTo("ShipOrder." + node.Id));
        }
    }
}
