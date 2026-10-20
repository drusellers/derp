using DERP.Customers;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.MasterData.Customers;

public sealed class AddressesModel(CustomerAddressOperations addresses) : WritePageModel
{
    public CustomerAddresses? Addresses { get; private set; }
    [BindProperty] public AddressInput Input { get; set; } = new();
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
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () => await addresses.Save(id, Input.ShipTo,
            new(Input.Id, Input.Code, new(Input.Name, Input.Line1, Input.Line2, Input.City, Input.Region, Input.PostalCode, Input.CountryCode), Input.IsActive, Input.Version), ct)))
            return RedirectToPage(new { id });
        await TryWriteAsync(async () => Addresses = await addresses.List(id, ct));
        return Page();
    }
}
