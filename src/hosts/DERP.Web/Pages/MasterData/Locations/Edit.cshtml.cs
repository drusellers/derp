using System.ComponentModel.DataAnnotations;
using DERP.Locations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Locations;

public sealed class EditModel(LocationsDbContext db) : WritePageModel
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
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (id is null) { Input.NewId = Guid.NewGuid(); return Page(); }
        var row = await db.Locations.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
        if (row is null) return NotFound();
        Input = new() { Number = row.Code, Name = row.Name, Version = row.Version, IsActive = row.IsActive };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        var row = id is null ? null : await db.Locations.SingleOrDefaultAsync(a => a.Id == id, ct);
        if (id is not null && row is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (row is null)
            {
                if (Input.NewId == Guid.Empty) throw new ArgumentException("Reload the new-record form.");
                row = new Location(Input.Name) { Id = Input.NewId };
                db.Add(row);
                if (!string.IsNullOrWhiteSpace(Input.Number)) row.ChangeCode(Input.Number);
            }
            else
            {
                CheckVersion(row.Version, Input.Version);
                row.ChangeCode(Input.Number ?? "");
                row.Rename(Input.Name);
            }
            if (Input.IsActive) row.Activate(); else row.Deactivate();
            await db.SaveChangesAsync(ct);
        });
        return saved ? RedirectToPage("./Edit", new { id = row!.Id }) : Page();
    }
}
