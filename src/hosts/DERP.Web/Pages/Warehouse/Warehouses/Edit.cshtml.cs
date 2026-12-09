using System.ComponentModel.DataAnnotations;
using DERP.Warehouse;
using DERP.Abstractions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Warehouses;

public sealed class EditModel(WarehouseMasterOperations masters, IOperationAuthorizer authorizer) : WritePageModel
{
    public Guid? Id { get; private set; }
    [BindProperty] public MasterInput Input { get; set; } = new();
    public sealed class MasterInput
    {
        public Guid NewId { get; set; }
        public Guid Version { get; set; }
        [StringLength(50)] public string? Number { get; set; }
        [Required, StringLength(200)] public string Name { get; set; } = "";
        public bool IsActive { get; set; } = true;
        public bool HasAddress { get; set; }
        public string? AddressName { get; set; }
        public string? Line1 { get; set; }
        public string? Line2 { get; set; }
        public string? City { get; set; }
        public string? Region { get; set; }
        public string? PostalCode { get; set; }
        public string? CountryCode { get; set; }
        public WarehouseAddressData? Address() => HasAddress
            ? new(AddressName ?? "", Line1 ?? "", Line2, City ?? "", Region ?? "", PostalCode ?? "", CountryCode ?? "") : null;
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (id is null)
        {
            Input.NewId = Guid.NewGuid();
            return await authorizer.IsAllowed("MaintainWarehouse", Input.NewId, ct) ? Page() : StatusCode(403);
        }
        if (!await authorizer.IsAllowed("ReadWarehouse", id.Value, ct)) return StatusCode(403);
        var row = await masters.Get(id.Value, ct);
        if (row is null) return NotFound();
        var address = row.Address();
        Input = new() { Number = row.Code, Name = row.Name, Version = row.Version, IsActive = row.IsActive,
            HasAddress = address is not null, AddressName = address?.Name ?? "", Line1 = address?.Line1 ?? "",
            Line2 = address?.Line2, City = address?.City ?? "", Region = address?.Region ?? "",
            PostalCode = address?.PostalCode ?? "", CountryCode = address?.CountryCode ?? "" };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (!await authorizer.IsAllowed("MaintainWarehouse", id ?? Input.NewId, ct)) return StatusCode(403);
        var row = id is null ? null : await masters.Get(id.Value, ct);
        if (id is not null && row is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            row = row is null
                ? await masters.Create(new(Input.NewId, Input.Name, string.IsNullOrWhiteSpace(Input.Number) ? null : Input.Number, Input.Address(), Input.IsActive), ct)
                : await masters.Update(new(row.Id, Input.Version, new(true, Input.Number), new(true, Input.Name), new(true, Input.Address()), Input.IsActive), ct);
        });
        return saved ? RedirectToPage("./Edit", new { id = row!.Id }) : Page();
    }
}
