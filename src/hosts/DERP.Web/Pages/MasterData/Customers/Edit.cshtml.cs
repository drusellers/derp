using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Customers;
using DERP.PaymentTerms;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Customers;

public sealed class EditModel(CustomersDbContext db, CustomerAddressOperations addresses,
    PaymentTermOperations paymentTerms, WebBusinessOperations processes) : WritePageModel
{
    public Guid? Id { get; private set; }
    public MasterInput Input { get; set; } = new();
    public CustomerAddressInput Address { get; set; } = new();
    public CustomerAddresses Addresses { get; private set; } = new([], []);
    public string ActiveTab { get; private set; } = "details";
    public bool AddressAttempt { get; private set; }
    public bool TermsAttempt { get; private set; }
    public bool SaveAttempt => AddressAttempt || TermsAttempt;
    public CustomerFinancialSettingsInput TermsInput { get; set; } = new();
    public IReadOnlyList<PaymentTerm> Terms { get; private set; } = [];
    private bool addressShipTo;
    [TempData] public string? Confirmation { get; set; }

    public IReadOnlyList<CustomerAddressEditor> AddressEditors(bool shipTo)
    {
        var inputs = shipTo
            ? Addresses.ShipTos.Select(a => CustomerAddressInput.From(a.Id, a.Version, a.Code, a.IsActive, a.Address())).ToArray()
            : Addresses.BillTos.Select(a => CustomerAddressInput.From(a.Id, a.Version, a.Code, a.IsActive, a.Address())).ToArray();
        var editors = inputs.Select(input => new CustomerAddressEditor(Id!.Value, shipTo,
            AddressAttempt && addressShipTo == shipTo && Address.Id == input.Id ? Address : input,
            true, AddressAttempt && addressShipTo == shipTo && Address.Id == input.Id)).ToList();
        var failedNew = AddressAttempt && addressShipTo == shipTo && !inputs.Any(a => a.Id == Address.Id);
        editors.Add(new(Id!.Value, shipTo, failedNew ? Address : new(), false, inputs.Length == 0 || failedNew));
        return editors;
    }

    private async Task LoadRelatedSetup(CancellationToken ct)
    {
        if (Id is not { } id) return;
        await TryWriteAsync(async () =>
        {
            Addresses = await addresses.List(id, ct);
            Terms = await paymentTerms.List(ct);
            if (TermsAttempt) return; // Keep the attempted values and version after any failure.
            var workflow = await processes.Sales(false, ct);
            var settings = await workflow.GetCustomerFinancialSettings(id, ct);
            TermsInput = new()
            {
                TermCode = Terms.Single(t => t.Id == (settings?.DefaultTermId ?? PaymentTerm.PrepayId)).Code,
                CreditLimit = settings?.CreditLimit ?? 0, Version = settings?.Version
            };
        });
    }
    public sealed class MasterInput
    {
        public Guid NewId { get; set; }
        public Guid Version { get; set; }
        [StringLength(50)] public string? Number { get; set; }
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [StringLength(200)] public string? ContactName { get; set; }
        [StringLength(320)] public string? Email { get; set; }
        [StringLength(50)] public string? Phone { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Id = id;
        if (id is null) { Input.NewId = Guid.NewGuid(); return Page(); }
        var row = await db.Customers.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
        if (row is null) return NotFound();
        Input = new() { Number = row.Number, Name = row.Name, Version = row.Version, ContactName = row.ContactName, Email = row.Email, Phone = row.Phone, IsActive = row.IsActive };
        await LoadRelatedSetup(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAddressAsync(Guid id, bool shipTo,
        [Bind(Prefix = "Address")] CustomerAddressInput address, CancellationToken ct)
    {
        Id = id;
        Address = address;
        AddressAttempt = true;
        addressShipTo = shipTo;
        ActiveTab = shipTo ? "ship-to" : "bill-to";
        // Bind only this handler’s form; customer fields are neither validated nor saved here.
        var row = await db.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (row is null) return NotFound();
        Input = new() { Number = row.Number, Name = row.Name, Version = row.Version, ContactName = row.ContactName,
            Email = row.Email, Phone = row.Phone, IsActive = row.IsActive };
        if (ModelState.IsValid && await TryWriteAsync(async () => await addresses.Save(id, shipTo, Address.Request(), ct)))
        {
            Confirmation = shipTo ? "Ship-to address saved." : "Bill-to address saved.";
            return Redirect(Url.Content($"~/master-data/customers/{id}/edit") + $"#customer-{ActiveTab}");
        }
        await LoadRelatedSetup(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostTermsAsync(Guid id,
        [Bind(Prefix = "TermsInput")] CustomerFinancialSettingsInput termsInput, CancellationToken ct)
    {
        Id = id;
        TermsInput = termsInput;
        TermsAttempt = true;
        ActiveTab = "terms";
        var row = await db.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (row is null) return NotFound();
        Input = new() { Number = row.Number, Name = row.Name, Version = row.Version, ContactName = row.ContactName,
            Email = row.Email, Phone = row.Phone, IsActive = row.IsActive };
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            var workflow = await processes.Sales(false, ct);
            await workflow.SetCustomerFinancialSettings(id, TermsInput.TermCode, TermsInput.CreditLimit, TermsInput.Version, ct);
        }))
        {
            Confirmation = "Terms and credit saved.";
            return Redirect(Url.Content($"~/master-data/customers/{id}/edit") + "#customer-terms");
        }
        await LoadRelatedSetup(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, [Bind(Prefix = "Input")] MasterInput input, CancellationToken ct)
    {
        Id = id;
        Input = input;
        var row = id is null ? null : await db.Customers.SingleOrDefaultAsync(a => a.Id == id, ct);
        if (id is not null && row is null) return NotFound();
        if (!ModelState.IsValid) { await LoadRelatedSetup(ct); return Page(); }
        var saved = await TryWriteAsync(async () =>
        {
            if (row is null)
            {
                if (Input.NewId == Guid.Empty) throw new ArgumentException("Reload the new-record form.");
                row = new Customer(Input.Name) { Id = Input.NewId };
                db.Add(row);
                if (!string.IsNullOrWhiteSpace(Input.Number)) row.ChangeNumber(Input.Number);
            }
            else
            {
                CheckVersion(row.Version, Input.Version);
                row.ChangeNumber(Input.Number ?? "");
                row.Rename(Input.Name);
            }
            row.UpdateContact(Input.ContactName, Input.Email, Input.Phone);
            if (Input.IsActive) row.Activate(); else row.Deactivate();
            await db.SaveChangesAsync(ct);
        });
        if (saved) return RedirectToPage("./Edit", new { id = row!.Id });
        await LoadRelatedSetup(ct);
        return Page();
    }
}
