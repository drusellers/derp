using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Accounts;

public sealed class EditModel(AccountMasterOperations masters) : WritePageModel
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
        var account = await masters.Get(id.Value, ct);
        if (account is null) return NotFound();
        Input = new() { Number = account.Number, Name = account.Name, Type = account.Type,
            IsActive = account.IsActive, Version = account.Version };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        var account = id is null ? null : await masters.Get(id.Value, ct);
        if (id is not null && account is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            account = account is null
                ? await masters.Create(new(Guid.NewGuid(), Input.Number, Input.Name, Input.Type, Input.IsActive), ct)
                : await masters.Update(new(account.Id, Input.Version, Input.Name, Input.IsActive, Input.Number, Input.Type), ct);
        });
        return saved ? RedirectToPage("./Details", new { id = account!.Id }) : Page();
    }
}
