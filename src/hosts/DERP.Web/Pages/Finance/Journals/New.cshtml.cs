using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Journals;

public sealed class NewModel(JournalMaintenance maintenance, TimeProvider clock) : WritePageModel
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
            await maintenance.Create(new(Input.Id, Input.Date!.Value, Input.Description), ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
