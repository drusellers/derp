using System.ComponentModel.DataAnnotations;
using DERP.Inventory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Items;

public sealed class EditModel(ItemMasterOperations masters) : WritePageModel
{
    public Guid? Id { get; private set; }
    [BindProperty] public MasterInput Input { get; set; } = new();
    public sealed class MasterInput
    {
        public Guid NewId { get; set; }
        public Guid Version { get; set; }
        [StringLength(50)] public string? Number { get; set; }
        [Required, StringLength(200)] public string Name { get; set; } = "";
        public decimal StandardPrice { get; set; }
        public string? Description { get; set; }
        [Required, StringLength(10)] public string StockingUnit { get; set; } = "EA";
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (id is null) { Input.NewId = Guid.NewGuid(); return Page(); }
        var row = await masters.Get(id.Value, ct);
        if (row is null) return NotFound();
        Input = new() { Number = row.Number, Name = row.Name, Version = row.Version, StandardPrice = row.StandardPrice, Description = row.Description, StockingUnit = row.StockingUnit };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        var row = id is null ? null : await masters.Get(id.Value, ct);
        if (id is not null && row is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            row = row is null
                ? await masters.Create(new(Input.NewId, Input.Name, string.IsNullOrWhiteSpace(Input.Number) ? null : Input.Number,
                    Input.StandardPrice, Input.Description, Input.StockingUnit), ct)
                : await masters.Update(new(row.Id, Input.Version, new(true, Input.Number), new(true, Input.Name),
                    new(true, Input.Description), Input.StandardPrice, Input.StockingUnit), ct);
        });
        return saved ? RedirectToRoute("item.detail", new { id = row!.Id }) : Page();
    }
}
