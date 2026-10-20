using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Journals;

public sealed class NewModel(GlDbContext db, TimeProvider clock) : WritePageModel
{
    [BindProperty] public JournalInput Input { get; set; } = new();
    public sealed class JournalInput
    {
        public Guid Id { get; set; }
        [Required] public DateOnly? Date { get; set; }
        [Required, StringLength(500)] public string Description { get; set; } = "";
    }
    public void OnGet() => Input = new() { Id = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.Id == Guid.Empty) throw new ArgumentException("A journal ID is required. Reload the form.");
            var existing = await db.JournalEntries.AsNoTracking().SingleOrDefaultAsync(j => j.Id == Input.Id, ct);
            if (existing is not null)
            {
                if (existing.Description != Input.Description || existing.AccountingDate != Input.Date || existing.SourceModule is not null)
                    throw new ArgumentException("This journal ID belongs to another request.");
                return;
            }
            db.Add(new JournalEntry(Input.Date!.Value, Input.Description) { Id = Input.Id });
            await db.SaveChangesAsync(ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
