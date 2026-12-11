using DERP.EdiIntegration;
using DERP.Customers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.Pages.Edi.Partners;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class LocationReferencesModel(PartnerReferenceOperations references, PartnerOperations partners,
    CustomerAddressOperations addresses, EdiDocumentOperations documents) : WritePageModel
{
    public Guid PartnerId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid? EditingId { get; private set; }
    public string PartnerLabel { get; private set; } = "";
    public IReadOnlyList<PartnerLocationReference> Rows { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Addresses { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> Labels { get; private set; } = new Dictionary<Guid, string>();
    [BindProperty] public Guid NewId { get; set; }
    [BindProperty] public Guid ExpectedVersion { get; set; }
    [BindProperty(SupportsGet = true)] public string LocationRole { get; set; } = "ST";
    [BindProperty(SupportsGet = true)] public string Qualifier { get; set; } = "92";
    [BindProperty(SupportsGet = true)] public string ExternalIdentifier { get; set; } = "";
    [BindProperty] public Guid AddressId { get; set; }
    [BindProperty] public bool IsActive { get; set; } = true;
    [BindProperty(SupportsGet = true)] public Guid? ReturnTransactionId { get; set; }
    private async Task<bool> Load(Guid partnerId, Guid? id, CancellationToken ct)
    {
        PartnerId = partnerId; EditingId = id;
        await partners.Require("MaintainEdiReferences", partnerId, ct);
        var partner = await partners.Get(partnerId, ct);
        if (partner?.CustomerId is not { } customerId) return false;
        CustomerId = customerId; PartnerLabel = partner.Code + " · " + partner.Name;
        if (ReturnTransactionId is { } transaction)
        {
            var source = await documents.GetTransaction(transaction, ct);
            if (source?.Transaction.PartnerId != partnerId) return false;
        }
        Rows = await references.Locations(partnerId, ct);
        var all = await addresses.List(customerId, ct);
        var labels = new Dictionary<Guid, string>();
        foreach (var row in all.ShipTos)
        { await partners.Require("ReadCustomerAddress", row.Id, ct); labels[row.Id] = "ST · " + row.Code + " · " + row.Address().Name + (row.IsActive ? "" : " (inactive)"); }
        foreach (var row in all.BillTos)
        { await partners.Require("ReadCustomerAddress", row.Id, ct); labels[row.Id] = "BT · " + row.Code + " · " + row.Address().Name + (row.IsActive ? "" : " (inactive)"); }
        Labels = labels; Addresses = labels.Select(x => new SelectListItem(x.Value, x.Key.ToString())).ToArray();
        return true;
    }
    public async Task<IActionResult> OnGetAsync([FromRoute] Guid partnerId, [FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is { } mapping)
        {
            var row = await references.GetLocation(partnerId, mapping, ct);
            if (row is null) return NotFound();
            ExpectedVersion = row.Version; LocationRole = row.LocationRole; Qualifier = row.Qualifier; ExternalIdentifier = row.ExternalIdentifier;
            AddressId = (row.ShipToId ?? row.BillToId)!.Value; IsActive = row.IsActive;
        }
        else NewId = Guid.NewGuid();
        return await Load(partnerId, id, ct) ? Page() : NotFound();
    }
    public async Task<IActionResult> OnPostAsync([FromRoute] Guid partnerId, [FromRoute] Guid? id, CancellationToken ct)
    {
        if (!await Load(partnerId, id, ct)) return NotFound();
        if (id is { } existing && await references.GetLocation(partnerId, existing, ct) is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        if (await TryWriteAsync(async () => await references.SaveLocation(new(id ?? NewId, partnerId, LocationRole, Qualifier, ExternalIdentifier, AddressId, IsActive, ExpectedVersion), ct)))
            return ReturnTransactionId is { } transaction ? RedirectToPage("/Edi/Transaction", new { id = transaction }) : RedirectToPage(new { partnerId, id = (Guid?)null });
        return Page();
    }
}
