using DERP.Customers;
using DERP.OrderToCash;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.OrderToCash.Orders;

public sealed class ChargesModel(WebProcesses processes, CustomerAddressOperations addresses) : WritePageModel
{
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
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            var workflow = await processes.Sales(false, ct);
            if (calculate)
            {
                try { await workflow.CalculateOrderTax(TaxCommandId, id, ct); }
                catch (DERP.Tax.TaxProviderException ex) { throw new InvalidOperationException("Tax provider failed; no new calculation was applied. Check provider configuration and retry.", ex); }
            }
            else await workflow.SetOrderDelivery(DeliveryCommandId, id, ShipToId, BillToId,
                ShippingAmount ?? throw new ArgumentException("Enter the shipping charge explicitly, including zero."), ct);
        })) return RedirectToPage(new { id });
        await TryWriteAsync(async () => await Load(id, ct));
        return Page();
    }
    private async Task Load(Guid id, CancellationToken ct)
    {
        History = await (await processes.Sales(false, ct)).TaxHistory(id, ct);
        Addresses = await addresses.List(History.Order.CustomerId, ct);
    }
}
