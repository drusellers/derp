using DERP.Customers;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.MasterData.Customers;

public sealed class AddressesModel(CustomerAddressOperations addresses) : WritePageModel
{
    public CustomerAddresses? Addresses { get; private set; }
    [BindProperty] public AddressInput Input { get; set; } = new();
    [BindProperty] public AddressInput Shipping { get; set; } = new();
    [BindProperty] public bool SameAsBilling { get; set; } = true;
    public bool Editing { get; private set; }
    public sealed class AddressInput
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid? Version { get; set; }
        public bool ShipTo { get; set; } = true;
        public bool IsActive { get; set; } = true;
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Line1 { get; set; } = "";
        public string? Line2 { get; set; }
        public string City { get; set; } = "";
        public string Region { get; set; } = "";
        public string PostalCode { get; set; } = "";
        public string CountryCode { get; set; } = "";
    }
    public async Task OnGetAsync(Guid id, Guid? addressId, bool shipTo = true, CancellationToken ct = default)
    {
        ModelState.Clear();
        await TryWriteAsync(async () =>
        {
            Addresses = await addresses.List(id, ct);
            if (addressId is null) return;
            Editing = true;
            CustomerAddressData data;
            if (shipTo)
            {
                var row = Addresses.ShipTos.Single(a => a.Id == addressId);
                Input = new() { Id = row.Id, Version = row.Version, ShipTo = true, Code = row.Code, IsActive = row.IsActive }; data = row.Address();
            }
            else
            {
                var row = Addresses.BillTos.Single(a => a.Id == addressId);
                Input = new() { Id = row.Id, Version = row.Version, ShipTo = false, Code = row.Code, IsActive = row.IsActive }; data = row.Address();
            }
            Input.Name = data.Name; Input.Line1 = data.Line1; Input.Line2 = data.Line2; Input.City = data.City;
            Input.Region = data.Region; Input.PostalCode = data.PostalCode; Input.CountryCode = data.CountryCode;
        });
    }
    public async Task<IActionResult> OnPostPairAsync(Guid id, CancellationToken ct)
    {
        if (SameAsBilling)
            foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Shipping.", StringComparison.Ordinal)).ToArray())
                ModelState.Remove(key);
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            var shipping = SameAsBilling ? Input : Shipping;
            await addresses.CreatePair(id, RequestFor(Input, Input.Id), RequestFor(shipping, Shipping.Id), ct);
        }))
        {
            if (Request.Headers["HX-Request"] == "true")
            {
                Response.Headers["HX-Redirect"] = Url.Page(null, new { id });
                return new EmptyResult();
            }
            return RedirectToPage(new { id });
        }
        await TryWriteAsync(async () => Addresses = await addresses.List(id, ct));
        return Page();
    }

    private static SaveCustomerAddress RequestFor(AddressInput input, Guid id) => new(id, input.Code,
        new(input.Name, input.Line1, input.Line2, input.City, input.Region, input.PostalCode, input.CountryCode), input.IsActive, input.Version);

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        Editing = true;
        foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Shipping.", StringComparison.Ordinal)).ToArray())
            ModelState.Remove(key);
        if (ModelState.IsValid && await TryWriteAsync(async () => await addresses.Save(id, Input.ShipTo,
            new(Input.Id, Input.Code, new(Input.Name, Input.Line1, Input.Line2, Input.City, Input.Region, Input.PostalCode, Input.CountryCode), Input.IsActive, Input.Version), ct)))
            return RedirectToPage(new { id });
        await TryWriteAsync(async () => Addresses = await addresses.List(id, ct));
        return Page();
    }
}
