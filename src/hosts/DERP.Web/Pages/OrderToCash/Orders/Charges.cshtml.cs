using DERP.Customers;
using DERP.OrderToCash;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.OrderToCash.Orders;

public sealed class ChargesModel(WebProcesses processes, CustomerAddressOperations addresses, OrderFreightForms freightForms) : WritePageModel
{
    public OrderDeliveryInput Delivery { get; set; } = new();
    [BindProperty] public string? FreightMode { get; set; } = "manual";
    [BindProperty] public Guid OriginLocationId { get; set; }
    [BindProperty] public string? ServiceId { get; set; } = SimulatedFreightProvider.DefaultService;
    [BindProperty] public DateOnly PlannedShipDate { get; set; }
    public OrderFreightHistory? FreightHistory { get; private set; }
    private bool preserveDelivery;
    public OrderTaxHistory? History { get; private set; }
    public CustomerAddresses? Addresses { get; private set; }
    [BindProperty] public Guid DeliveryCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid TaxCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid ShipToId { get; set; }
    [BindProperty] public Guid? BillToId { get; set; }
    [BindProperty] public decimal? ShippingAmount { get; set; }
    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        ModelState.Clear();
        await TryWriteAsync(async () => await Load(id, ct));
        if (History is { } history) { ShipToId = history.Order.ShipToId ?? Guid.Empty; BillToId = history.Order.BillToId; ShippingAmount = history.Order.ShippingAmount; }
    }
    public Task<IActionResult> OnPostDeliveryAsync(Guid id, CancellationToken ct) => Execute(id, false, ct);
    public Task<IActionResult> OnPostCalculateAsync(Guid id, CancellationToken ct) => Execute(id, true, ct);
    private async Task<IActionResult> Execute(Guid id, bool calculate, CancellationToken ct)
    {
        preserveDelivery = !calculate;
        Delivery = new() { DeliveryCommandId = DeliveryCommandId, TaxCommandId = TaxCommandId,
            ShipToId = ShipToId, BillToId = BillToId, ShippingAmount = ShippingAmount,
            FreightMode = FreightMode ?? "manual", OriginLocationId = OriginLocationId, ServiceId = ServiceId ?? SimulatedFreightProvider.DefaultService, PlannedShipDate = PlannedShipDate };
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            var workflow = await processes.Sales(false, ct);
            if (calculate)
            {
                try { await workflow.CalculateOrderTax(TaxCommandId, id, ct); }
                catch (DERP.Tax.TaxProviderException ex) { throw new InvalidOperationException("Tax provider failed; no new calculation was applied. Check provider configuration and retry.", ex); }
            }
            else await OrderFreightForms.Save(workflow, id, Delivery, ct);
        })) return RedirectToPage(new { id });
        await TryWriteAsync(async () => await Load(id, ct));
        return Page();
    }
    private async Task Load(Guid id, CancellationToken ct)
    {
        History = await (await processes.Sales(false, ct)).TaxHistory(id, ct);
        Addresses = await addresses.List(History.Order.CustomerId, ct);
        if (!preserveDelivery)
        {
            Delivery.ShipToId = History.Order.ShipToId ?? Guid.Empty;
            Delivery.BillToId = History.Order.BillToId;
            Delivery.ShippingAmount = History.Order.ShippingAmount;
        }
        FreightHistory = await freightForms.Load(await processes.Sales(false, ct), History.Order, Delivery, preserveDelivery, ct);
    }
}
