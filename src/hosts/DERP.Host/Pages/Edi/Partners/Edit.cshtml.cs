using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DERP.EDI;
using DERP.EdiIntegration;
using DERP.Vendors;
using DERP.Customers;
using DERP.Purchasing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Edi.Partners;

public sealed class EditModel(PartnerOperations operations, VendorsDbContext vendors, PurchasingDbContext purchasing, CustomersDbContext customers) : WritePageModel
{
    public Guid? Id { get; private set; }
    public PartnerEnrollment? Current { get; private set; }
    public string? VendorLabel { get; private set; }
    public IReadOnlyList<SelectListItem> Vendors { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Customers { get; private set; } = [];
    public string? CustomerLabel { get; private set; }
    [BindProperty] public Guid CustomerId { get; set; }
    [BindProperty] public string Role { get; set; } = "Vendor";
    [BindProperty] public Guid VendorId { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? OrderId { get; set; }
    [BindProperty(SupportsGet = true)] public bool ReturnToVendor { get; set; }
    [BindProperty] public PartnerInput Input { get; set; } = new();
    [TempData] public string? SavedMessage { get; set; }

    public sealed class PartnerInput
    {
        public Guid NewId { get; set; }
        public Guid Version { get; set; }
        [Required, StringLength(50)] public string Code { get; set; } = "";
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [Required, StringLength(2, MinimumLength = 2)] public string LocalQualifier { get; set; } = "ZZ";
        [Required, StringLength(15)] public string LocalInterchangeId { get; set; } = "";
        [Required, StringLength(15, MinimumLength = 2)] public string LocalApplicationId { get; set; } = "";
        [Required, StringLength(2, MinimumLength = 2)] public string RemoteQualifier { get; set; } = "ZZ";
        [Required, StringLength(15)] public string RemoteInterchangeId { get; set; } = "";
        [Required, StringLength(15, MinimumLength = 2)] public string RemoteApplicationId { get; set; } = "";
        [Required, RegularExpression("[0-9]{5}")] public string InterchangeVersion { get; set; } = "00501";
        [Required, StringLength(30)] public string GroupVersion { get; set; } = "005010";
        [Required, RegularExpression("T|P|I")] public string UsageIndicator { get; set; } = "T";
        [Required, StringLength(1000)] public string TransactionSets { get; set; } = "";
        public bool IsActive { get; set; } = true;
    }


    private async Task<bool> Load(Guid? id, CancellationToken ct)
    {
        Id = id;
        Current = id is null ? null : await operations.Get(id.Value, ct);
        if (id is not null && Current is null) return false;
        if (Current?.VendorId is { } linked) VendorId = linked;
        if (Current?.CustomerId is { } linkedCustomer) CustomerId = linkedCustomer;
        if (Current?.Role is "Customer" or "Vendor") Role = Current.Role;
        await operations.Require("ListCustomers", Guid.Empty, ct);
        var customerRows = await customers.Customers.AsNoTracking().Where(c => c.IsActive || c.Id == CustomerId)
            .OrderBy(c => c.Id == CustomerId ? 0 : 1).ThenBy(c => c.Number).Take(200).ToListAsync(ct);
        foreach (var c in customerRows) await operations.Require("ReadCustomer", c.Id, ct);
        Customers = customerRows.Select(c => new SelectListItem(c.Number + " · " + c.Name, c.Id.ToString())).ToArray();
        CustomerLabel = customerRows.SingleOrDefault(c => c.Id == CustomerId) is { } selected ? selected.Number + " · " + selected.Name : null;
        await operations.Require("ListVendors", Guid.Empty, ct);
        var rows = await vendors.Vendors.AsNoTracking().Where(v => v.IsActive || v.Id == VendorId)
            .OrderBy(v => v.Id == VendorId ? 0 : 1).ThenBy(v => v.Number).Take(200).ToListAsync(ct);
        foreach (var row in rows) await operations.Require("ReadVendor", row.Id, ct);
        Vendors = rows.Select(v => new SelectListItem($"{v.Number} · {v.Name}" + (v.IsActive ? "" : " (inactive)"), v.Id.ToString())).ToArray();
        VendorLabel = rows.SingleOrDefault(v => v.Id == VendorId) is { } vendor ? $"{vendor.Number} · {vendor.Name}" : null;
        if (OrderId is { } orderId)
        {
            await operations.Require("ReadPurchaseOrder", orderId, ct);
            if (!await purchasing.PurchaseOrders.AnyAsync(o => o.Id == orderId && o.VendorId == VendorId, ct)) return false;
        }
        return true;
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, Guid? vendorId, Guid? customerId, CancellationToken ct)
    {
        VendorId = vendorId ?? Guid.Empty;
        CustomerId = customerId ?? Guid.Empty;
        if (CustomerId != Guid.Empty) Role = "Customer";
        if (id is null && CustomerId != Guid.Empty && await operations.ForCustomer(CustomerId, ct) is { } customerProfile)
            return RedirectToPage("./Edit", new { id = customerProfile.Id });
        if (id is null && VendorId != Guid.Empty && await operations.ForVendor(VendorId, ct) is { } existing)
            return RedirectToPage("./Edit", new { id = existing.Id, OrderId, ReturnToVendor });
        if (!await Load(id, ct)) return NotFound();
        if (Current is null)
        {
            Input.NewId = Guid.NewGuid();
            if (CustomerId != Guid.Empty)
            {
                var customer = await customers.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == CustomerId, ct);
                if (customer is null) return NotFound();
                Input.Code = customer.Number; Input.Name = customer.Name; Input.TransactionSets = "850";
            }
            if (VendorId != Guid.Empty)
            {
                var vendor = await vendors.Vendors.AsNoTracking().SingleOrDefaultAsync(v => v.Id == VendorId, ct);
                if (vendor is null) return NotFound();
                Input.Code = vendor.Number; Input.Name = vendor.Name; Input.TransactionSets = "850";
            }
            return Page();
        }
        var p = Current.Profile();
        Input = new()
        {
            Version = Current.Version, Code = p.Code, Name = p.Name, IsActive = Current.IsActive,
            LocalQualifier = p.Local.Qualifier, LocalInterchangeId = p.Local.InterchangeId, LocalApplicationId = p.Local.ApplicationId,
            RemoteQualifier = p.Remote.Qualifier, RemoteInterchangeId = p.Remote.InterchangeId, RemoteApplicationId = p.Remote.ApplicationId,
            InterchangeVersion = p.InterchangeVersion, GroupVersion = p.GroupVersion, UsageIndicator = p.UsageIndicator,
            TransactionSets = string.Join(", ", p.TransactionSets)
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        // Do not accept a hidden-field attempt to reassign an existing vendor relationship.
        var requestedVendor = VendorId;
        var requestedCustomer = CustomerId;
        var requestedRole = Role;
        if (!await Load(id, ct)) return NotFound();
        if (Current?.VendorId is not null && requestedVendor != VendorId)
            ModelState.AddModelError("", "A linked vendor cannot be reassigned.");
        if (Current?.CustomerId is not null && requestedCustomer != CustomerId || Current?.Role is "Customer" or "Vendor" && requestedRole != Current.Role)
            ModelState.AddModelError("", "A linked business relationship cannot be reassigned.");
        if (Role is not ("Vendor" or "Customer")) ModelState.AddModelError(nameof(Role), "Choose Vendor or Customer.");
        if (Role == "Vendor" && VendorId == Guid.Empty) ModelState.AddModelError(nameof(VendorId), "Choose a vendor.");
        if (Role == "Customer" && CustomerId == Guid.Empty) ModelState.AddModelError(nameof(CustomerId), "Choose a customer.");
        if (!ModelState.IsValid) return Page();
        Guid savedId = Guid.Empty;
        try
        {
            var saved = await TryWriteAsync(async () =>
            {
                var p = new TradingPartner
                {
                    Id = id ?? Input.NewId, Code = Input.Code.Trim(), Name = Input.Name.Trim(),
                    Local = new() { Qualifier = Input.LocalQualifier, InterchangeId = Input.LocalInterchangeId, ApplicationId = Input.LocalApplicationId },
                    Remote = new() { Qualifier = Input.RemoteQualifier, InterchangeId = Input.RemoteInterchangeId, ApplicationId = Input.RemoteApplicationId },
                    InterchangeVersion = Input.InterchangeVersion, GroupVersion = Input.GroupVersion, UsageIndicator = Input.UsageIndicator,
                    TransactionSets = Input.TransactionSets.Split([',', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList()
                };
                savedId = (Role == "Customer"
                    ? await operations.SaveCustomer(p, Input.Version, CustomerId, Input.IsActive, customers, ct)
                    : await operations.Save(p, Input.Version, VendorId, Input.IsActive, ct)).Id;
            });
            if (!saved) return Page();
        }
        catch (X12Exception ex) { ModelState.AddModelError("", ex.Message); return Page(); }
        SavedMessage = "Partner profile saved. No connection or ERP processing was activated.";
        if (OrderId is { } orderId) return RedirectToPage("/ProcureToPay/Orders/Details", null, new { id = orderId }, "order-workspace");
        if (ReturnToVendor) return RedirectToPage("/MasterData/Vendors/Edit", new { id = VendorId });
        return RedirectToPage("./Edit", new { id = savedId });
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, CancellationToken ct)
    {
        var row = await operations.Get(id, ct);
        if (row is null) return NotFound();
        if (!row.IsActive) return BadRequest("Activate this profile before exporting it.");
        Response.Headers.CacheControl = "no-store";
        return File(JsonSerializer.SerializeToUtf8Bytes(row.Profile(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }),
            "application/json", $"{id:D}.partner.json");
    }
}
