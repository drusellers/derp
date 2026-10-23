using DERP.Abstractions;
using DERP.Sales;

namespace DERP.Web.Pages;

public static class ShipmentFailure
{
    public static OperationFailure Describe(DecisionEvaluation evaluation, DateOnly orderDate,
        DateOnly? shipmentDate, OrderStatus status, bool prepay) =>
        new("Shipment blocked", "ShipOrder", evaluation.Steps.Where(s => s.State == DecisionState.Failed)
            .Select(s => new OperationFailureReason("ShipOrder." + s.Id, s.Id switch
            {
                "permitted" => "You do not have permission to ship this order. Ask an administrator to review access.",
                "state" => $"Only accepted orders can be shipped. This order is {status.ToString().ToLowerInvariant()}.",
                "selection" => "Choose an order line, a stock location and a positive quantity with no more than four decimal places.",
                "remaining" => "Reduce the shipment quantity to the quantity still to ship on this order line.",
                "date" => shipmentDate is { } date && date != default
                    ? $"Shipment date {date:yyyy-MM-dd} is before order date {orderDate:yyyy-MM-dd}. Enter the actual shipment date on or after {orderDate:yyyy-MM-dd}. The order date is when the sale was placed, not the requested delivery date."
                    : $"Enter the actual shipment date on or after order date {orderDate:yyyy-MM-dd}.",
                "stock" => "Choose an existing stock location with enough on-hand inventory for the selected quantity.",
                "credit" when prepay => "Fully fund this PREPAY order with assigned posted customer cash before shipping.",
                "credit" => "Review customer credit and posted receipts. The current credit limit does not allow shipment.",
                _ => "A required shipment check did not pass. Review the decision details before retrying."
            }, [])).ToArray());
}
