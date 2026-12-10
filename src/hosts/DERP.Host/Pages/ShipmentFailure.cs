using DERP.Abstractions;
using DERP.Sales;

namespace DERP.Web.Pages;

public static class ShipmentFailure
{
    public static OperationFailure Describe(DecisionEvaluation evaluation, DateOnly orderDate,
        DateOnly? shipmentDate, OrderStatus status, bool prepay, string operation = "ShipOrder") =>
        new("Shipment blocked", operation, evaluation.Steps.Where(s => s.State == DecisionState.Failed)
            .Select(s => new OperationFailureReason(operation + "." + s.Id, s.Id switch
            {
                "permitted" => "You do not have permission to ship this order. Ask an administrator to review access.",
                "state" => $"Only accepted orders can be shipped. This order is {status.ToString().ToLowerInvariant()}.",
                "selection" => "Choose an order line, a stock bin and a positive quantity with no more than four decimal places.",
                "allocations" => "Allocate enough unclaimed stock in the selected bin. Work-owned reservations must ship through their outbound shipment.",
                "execution" => "This warehouse requires picking or packing. Create an outbound shipment from allocations and complete the required work before dispatch.",
                "schedule" => "Schedule the order line to the selected bin’s warehouse before shipping.",
                "remaining" => "Reduce the shipment quantity to the quantity still to ship on this order line.",
                "date" => shipmentDate is { } date && date != default
                    ? $"Shipment date {date:yyyy-MM-dd} is before order date {orderDate:yyyy-MM-dd}. Enter the actual shipment date on or after {orderDate:yyyy-MM-dd}. The order date is when the sale was placed, not the requested delivery date."
                    : $"Enter the actual shipment date on or after order date {orderDate:yyyy-MM-dd}.",
                "stock" or "available" => "Choose an active bin with enough unallocated stock for the selected quantity.",
                "credit" when prepay => "Fully fund this PREPAY order with assigned posted customer cash before shipping.",
                "credit" => "Review customer credit, assigned funding and posted receipts. The current credit or funding checks do not allow shipment.",
                _ => "A required shipment check did not pass. Review the decision details before retrying."
            }, [])).ToArray());
}
