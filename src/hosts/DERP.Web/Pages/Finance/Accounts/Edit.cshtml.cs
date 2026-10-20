using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Accounts;

public sealed class EditModel(GlDbContext db) : WritePageModel
{
    [BindProperty] public AccountInput Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public sealed class AccountInput
    {
        [Required, StringLength(50)] public string Number { get; set; } = "";
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [EnumDataType(typeof(AccountType))] public AccountType Type { get; set; }
        public bool IsActive { get; set; } = true;
        public Guid Version { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (id is null) return Page();
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
        if (account is null) return NotFound();
        Input = new() { Number = account.Number, Name = account.Name, Type = account.Type,
            IsActive = account.IsActive, Version = account.Version };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        var account = id is null ? null : await db.Accounts.SingleOrDefaultAsync(a => a.Id == id, ct);
        if (id is not null && account is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (account is null)
            {
                account = new Account(Input.Number, Input.Name, Input.Type);
                db.Add(account);
            }
            else
            {
                CheckVersion(account.Version, Input.Version);
                if (Input.Number != account.Number || Input.Type != account.Type)
                    throw new ArgumentException("An existing account's number and type cannot be changed.");
                account.Rename(Input.Name);
            }
            if (Input.IsActive) account.Activate(); else account.Deactivate();
            await db.SaveChangesAsync(ct);
        });
        return saved ? RedirectToPage("./Details", new { id = account!.Id }) : Page();
    }
}
