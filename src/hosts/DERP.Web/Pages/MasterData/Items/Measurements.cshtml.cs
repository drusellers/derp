using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Inventory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Items;

public sealed class MeasurementsModel(InventoryDbContext db, ItemMasterOperations masters, IOperationAuthorizer authorizer) : WritePageModel
{
    public Item Item { get; private set; } = null!;
    public IReadOnlyList<ItemMeasurementProfile> Profiles => Item.MeasurementProfiles.OrderBy(p => p.Quantity).ThenBy(p => p.Id).ToArray();
    public bool CanMaintain { get; private set; }
    public ItemMeasurementProfile? Selected { get; private set; }
    [BindProperty] public MeasurementInput Input { get; set; } = new();

    public sealed class MeasurementInput
    {
        public Guid? ProfileId { get; set; }
        public Guid Version { get; set; }
        public decimal Quantity { get; set; }
        public decimal Height { get; set; }
        public decimal Width { get; set; }
        public decimal Length { get; set; }
        [Required] public LengthUnit? DimensionUnit { get; set; }
        public decimal Weight { get; set; }
        [Required] public MassUnit? WeightUnit { get; set; }
    }

    private async Task<IActionResult?> Load(Guid id, bool writes, CancellationToken ct)
    {
        // Reads, writes and failed-post redisplay all authorize the owning item before loading it.
        if (!await authorizer.IsAllowed("ReadItem", id, ct)) return StatusCode(403);
        CanMaintain = await authorizer.IsAllowed("MaintainItem", id, ct);
        if (writes && !CanMaintain) return StatusCode(403);
        Item = (await masters.Get(id, ct))!;
        return Item is null ? NotFound() : null;
    }

    public async Task<IActionResult> OnGetAsync(Guid id, Guid? profileId, CancellationToken ct)
    {
        if (await Load(id, false, ct) is { } failure) return failure;
        if (profileId is { } selected)
        {
            Selected = Item.MeasurementProfiles.SingleOrDefault(p => p.Id == selected);
            if (Selected is null) return NotFound();
            Input = new() { ProfileId = Selected.Id, Version = Selected.Version, Quantity = Selected.Quantity,
                Height = Selected.Height, Width = Selected.Width, Length = Selected.Length, DimensionUnit = Selected.DimensionUnit,
                Weight = Selected.Weight, WeightUnit = Selected.WeightUnit };
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync(Guid id, CancellationToken ct)
    {
        if (await Load(id, true, ct) is { } failure) return failure;
        if (Input.ProfileId is { } profileId)
        {
            Selected = Item.MeasurementProfiles.SingleOrDefault(p => p.Id == profileId);
            if (Selected is null) return NotFound();
        }
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            await masters.SaveMeasurements(new(id, Selected?.Id, Selected is null ? null : Input.Version,
                Input.Quantity, Input.Height, Input.Width, Input.Length, Input.DimensionUnit!.Value,
                Input.Weight, Input.WeightUnit!.Value), ct);
        });
        if (saved) return RedirectToPage(new { id });
        db.ChangeTracker.Clear();
        if (await Load(id, true, ct) is { } reloadFailure) return reloadFailure;
        Selected = Item.MeasurementProfiles.SingleOrDefault(p => p.Id == Input.ProfileId);
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveAsync(Guid id, Guid profileId, Guid version, CancellationToken ct)
    {
        if (await Load(id, true, ct) is { } failure) return failure;
        var profile = Item.MeasurementProfiles.SingleOrDefault(p => p.Id == profileId);
        if (profile is null) return NotFound();
        // Removal is an independent form: measurement fields are neither required nor applied.
        ModelState.Clear();
        var saved = await TryWriteAsync(async () =>
        {
            await masters.RemoveMeasurements(new(id, profile.Id, version), ct);
        });
        if (saved) return RedirectToPage(new { id });
        db.ChangeTracker.Clear();
        if (await Load(id, true, ct) is { } reloadFailure) return reloadFailure;
        return Page();
    }
}
