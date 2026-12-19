using DERP.Customers;

namespace DERP.Web.Pages;

public sealed class OrderDeliveryInput
{
    public Guid DeliveryCommandId { get; set; } = Guid.NewGuid();
    public Guid TaxCommandId { get; set; } = Guid.NewGuid();
    public Guid ShipToId { get; set; }
    public Guid? BillToId { get; set; }
    public string FreightMode { get; set; } = "simulated";
    public string ShipViaId { get; set; } = DERP.OrderToCash.ShipViaCatalog.DefaultId;
    public IReadOnlyList<DERP.OrderToCash.ShipViaPolicy> ShipViaOptions { get; set; } = [];
    public string? CarrierId { get; set; }
    public Guid OriginWarehouseId { get; set; }
    public string ServiceId { get; set; } = DERP.OrderToCash.SimulatedFreightProvider.DefaultService;
    public DateOnly PlannedShipDate { get; set; }
    public IReadOnlyList<DERP.OrderToCash.FreightCarrier> Carriers { get; set; } = DERP.OrderToCash.FreightCatalog.Defaults;
    public IReadOnlyList<DERP.OrderToCash.FreightWarehouseChoice> Origins { get; set; } = [];
}

public sealed record OrderDeliveryForm(Guid OrderId, string PageName, string Prefix,
    OrderDeliveryInput Input, CustomerAddresses Addresses, bool TaxOnly = false, bool Guided = true)
{
    public string Name(string field) => Prefix + field;
}

public sealed record SalesOrderDeliveryPanel(DERP.Sales.SalesOrder Order, OrderDeliveryInput Input,
    CustomerAddresses Addresses, bool CanEdit, bool CanCalculateTax, string? Confirmation)
{
    public string ShipToLabel => Addresses.ShipTos.SingleOrDefault(a => a.Id == Order.ShipToId) is { } shipTo
        ? shipTo.Code + " · " + shipTo.Address().City
        : Order.ShipToId is null ? "Not selected" : "Address unavailable";
    public string BillToLabel => Addresses.BillTos.SingleOrDefault(a => a.Id == Order.BillToId) is { } billTo
        ? billTo.Code + " · " + billTo.Address().City
        : Order.BillToId is null ? "Not selected" : "Address unavailable";
}
