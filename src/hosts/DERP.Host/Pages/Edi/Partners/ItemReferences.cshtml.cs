using DERP.EdiIntegration;
using DERP.Inventory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Edi.Partners;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class ItemReferencesModel(PartnerReferenceOperations references, PartnerOperations partners,
    InventoryDbContext inventory, EdiDocumentOperations documents) : WritePageModel
{
    public Guid PartnerId { get; private set; }
    public Guid? EditingId { get; private set; }
    public string PartnerLabel { get; private set; } = "";
    public IReadOnlyList<PartnerItemReference> Rows { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Items { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> Labels { get; private set; } = new Dictionary<Guid, string>();
    [BindProperty] public Guid NewId { get; set; }
    [BindProperty] public Guid ExpectedVersion { get; set; }
    [BindProperty(SupportsGet = true)] public string Qualifier { get; set; } = "VP";
    [BindProperty(SupportsGet = true)] public string ExternalIdentifier { get; set; } = "";
    [BindProperty] public Guid ItemId { get; set; }
    [BindProperty] public bool IsActive { get; set; } = true;
    [BindProperty(SupportsGet = true)] public Guid? ReturnTransactionId { get; set; }

    private async Task<bool> Load(Guid partnerId, Guid? id, CancellationToken ct)
    {
        PartnerId = partnerId; EditingId = id;
        await partners.Require("MaintainEdiReferences", partnerId, ct);
        var partner = await partners.Get(partnerId, ct);
        if (partner?.CustomerId is null) return false;
        PartnerLabel = partner.Code + " · " + partner.Name;
        if (ReturnTransactionId is { } transaction)
        {
            var source = await documents.GetTransaction(transaction, ct);
            if (source?.Transaction.PartnerId != partnerId) return false;
        }
        Rows = await references.Items(partnerId, ct);
        var targets = await inventory.Items.AsNoTracking().OrderBy(i => i.Id == ItemId ? 0 : 1).ThenBy(i => i.Number).Take(1000).ToListAsync(ct);
        foreach (var target in targets) await partners.Require("ReadItem", target.Id, ct);
        Items = targets.Select(i => new SelectListItem(i.Number + " · " + i.Name, i.Id.ToString())).ToArray();
        var ids = Rows.Select(r => r.ItemId).ToArray();
        Labels = await inventory.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        return true;
    }
    public async Task<IActionResult> OnGetAsync([FromRoute] Guid partnerId, [FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is { } mapping)
        {
            var row = await references.GetItem(partnerId, mapping, ct);
            if (row is null) return NotFound();
            ExpectedVersion = row.Version; Qualifier = row.Qualifier; ExternalIdentifier = row.ExternalIdentifier;
            ItemId = row.ItemId; IsActive = row.IsActive;
        }
        else NewId = Guid.NewGuid();
        return await Load(partnerId, id, ct) ? Page() : NotFound();
    }
    public async Task<IActionResult> OnPostAsync([FromRoute] Guid partnerId, [FromRoute] Guid? id, CancellationToken ct)
    {
        if (!await Load(partnerId, id, ct)) return NotFound();
        if (id is { } existing && await references.GetItem(partnerId, existing, ct) is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        if (await TryWriteAsync(async () => await references.SaveItem(new(id ?? NewId, partnerId, Qualifier, ExternalIdentifier, ItemId, IsActive, ExpectedVersion), ct)))
            return ReturnTransactionId is { } transaction ? RedirectToPage("/Edi/Transaction", new { id = transaction }) : RedirectToPage(new { partnerId, id = (Guid?)null });
        return Page();
    }
}
