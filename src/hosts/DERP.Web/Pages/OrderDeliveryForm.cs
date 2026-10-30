using DERP.Customers;

namespace DERP.Web.Pages;

public sealed class OrderDeliveryInput
{
    public Guid DeliveryCommandId { get; set; } = Guid.NewGuid();
    public Guid TaxCommandId { get; set; } = Guid.NewGuid();
    public Guid ShipToId { get; set; }
    public Guid? BillToId { get; set; }
    public decimal? ShippingAmount { get; set; }
    public string FreightMode { get; set; } = "manual";
    public Guid OriginLocationId { get; set; }
    public string ServiceId { get; set; } = DERP.OrderToCash.SimulatedFreightProvider.DefaultService;
    public DateOnly PlannedShipDate { get; set; }
    public IReadOnlyList<DERP.OrderToCash.FreightLocationChoice> Origins { get; set; } = [];
}

public sealed record OrderDeliveryForm(Guid OrderId, string PageName, string Prefix,
    OrderDeliveryInput Input, CustomerAddresses Addresses, bool TaxOnly = false)
{
    public string? FreightValue { get; init; }
    public string Name(string field) => Prefix + field;
}
