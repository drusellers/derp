using System.ComponentModel.DataAnnotations;
using DERP.Vendors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Vendors;

public sealed class EditModel(VendorMasterOperations masters, DERP.EdiIntegration.PartnerOperations edi) : WritePageModel
{
    public Guid? Id { get; private set; }
    public DERP.EdiIntegration.PartnerEnrollment? EdiPartner { get; private set; }
    [BindProperty] public MasterInput Input { get; set; } = new();
    public sealed class MasterInput
    {
        public Guid NewId { get; set; }
        public Guid Version { get; set; }
        [StringLength(50)] public string? Number { get; set; }
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [StringLength(200)] public string? ContactName { get; set; }
        [StringLength(320)] public string? Email { get; set; }
        [StringLength(50)] public string? Phone { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (id is null) { Input.NewId = Guid.NewGuid(); return Page(); }
        var row = await masters.Get(id.Value, ct);
        if (row is null) return NotFound();
        EdiPartner = await edi.ForVendor(row.Id, ct);
        Input = new() { Number = row.Number, Name = row.Name, Version = row.Version, ContactName = row.ContactName, Email = row.Email, Phone = row.Phone, IsActive = row.IsActive };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        var row = id is null ? null : await masters.Get(id.Value, ct);
        if (id is not null && row is null) return NotFound();
        if (id is { } vendorId) EdiPartner = await edi.ForVendor(vendorId, ct);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            row = row is null
                ? await masters.Create(new(Input.NewId, Input.Name, string.IsNullOrWhiteSpace(Input.Number) ? null : Input.Number,
                    Input.ContactName, Input.Email, Input.Phone, Input.IsActive), ct)
                : await masters.Update(new(row.Id, Input.Version, new(true, Input.Number), new(true, Input.Name),
                    new(true, Input.ContactName), new(true, Input.Email), new(true, Input.Phone), Input.IsActive), ct);
        });
        return saved ? RedirectToPage("./Edit", new { id = row!.Id }) : Page();
    }
}
