using System.ComponentModel.DataAnnotations;
using DERP.Inventory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Items;

public sealed class EditModel(InventoryDbContext db) : WritePageModel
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
        var row = await db.Items.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
        if (row is null) return NotFound();
        Input = new() { Number = row.Number, Name = row.Name, Version = row.Version, StandardPrice = row.StandardPrice, Description = row.Description, StockingUnit = row.StockingUnit };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        var row = id is null ? null : await db.Items.SingleOrDefaultAsync(a => a.Id == id, ct);
        if (id is not null && row is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (row is null)
            {
                if (Input.NewId == Guid.Empty) throw new ArgumentException("Reload the new-record form.");
                row = new Item(Input.Name, Input.StandardPrice, Input.Description, Input.StockingUnit) { Id = Input.NewId };
                db.Add(row);
                if (!string.IsNullOrWhiteSpace(Input.Number)) row.ChangeNumber(Input.Number);
            }
            else
            {
                CheckVersion(row.Version, Input.Version);
                row.ChangeNumber(Input.Number ?? "");
                row.Rename(Input.Name);
                if (Input.StockingUnit != row.StockingUnit) throw new ArgumentException("Stocking unit cannot be changed.");
                row.ChangeDescription(Input.Description);
                row.ChangeStandardPrice(Input.StandardPrice);
            }
            await db.SaveChangesAsync(ct);
        });
        return saved ? RedirectToRoute("item.detail", new { id = row!.Id }) : Page();
    }
}
