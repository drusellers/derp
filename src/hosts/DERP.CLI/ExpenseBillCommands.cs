using System.CommandLine;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private sealed record ExpenseBillInput
    {
        public required string AccountNumber { get; init; }
        public required string Description { get; init; }
        public required decimal Amount { get; init; }
    }
    private void AddExpenseBillCreation(Command group, PurchasingCliOptions options)
    {
        var id = CallerId();
        var vendor = Required("--vendor", "Vendor public number.");
        var number = Required("--vendor-invoice", "External bill number, unique for this vendor among non-cancelled invoices.");
        var date = Required("--date", "Vendor invoice date, yyyy-MM-dd.");
        var due = new Option<string?>("--due") { Description = "Optional due-date override; omitted uses captured payment terms." };
        var term = new Option<string?>("--term") { Description = "Optional payment-term code override." };
        var file = Required("--file", "JSON expense-line array (accountNumber, description, amount); '-' reads stdin. 1–100 lines.");
        var create = new Command("create", "Enter a standalone expense bill DRAFT. No PO, receipt, journal or payment is created.")
            { id, vendor, number, date, due, term, file };
        BindPurchasing(create, options, true, async (s, p, ct) =>
        {
            var rows = await SelectionInput<ExpenseBillInput>(p.GetValue(file)!, ct);
            if (rows.Length > 100) throw new ArgumentException("A bill supports at most 100 expense lines.");
            if (rows.Any(r => string.IsNullOrWhiteSpace(r.AccountNumber) || string.IsNullOrWhiteSpace(r.Description)))
                throw new ArgumentException("Each expense line needs an account number and description.");
            var numbers = rows.Select(r => r.AccountNumber.Trim()).Distinct().ToArray();
            var accounts = await s.Gl.Accounts.AsNoTracking().Where(a => numbers.Contains(a.Number)).ToDictionaryAsync(a => a.Number, ct);
            var lines = rows.Select(r => new ExpenseBillLine(accounts.TryGetValue(r.AccountNumber.Trim(), out var a)
                ? a.Id : throw new KeyNotFoundException("Expense account number was not found."), r.Description, r.Amount)).ToArray();
            return new(await s.Workflow.PrepareExpenseBill(Nonempty(p.GetValue(id)), await s.Vendor(p.GetValue(vendor)!, ct),
                p.GetValue(number)!, Date(p.GetValue(date)!), lines, p.GetValue(due) is { } d ? Date(d) : null, p.GetValue(term), ct));
        });
        group.Subcommands.Add(create);

        var search = new Option<string?>("--account-search");
        var vendorSearch = new Option<string?>("--vendor-search");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 };
        var choices = new Command("bill-options", "Find active vendor and expense-account choices.") { search, vendorSearch, limit };
        BindPurchasing(choices, options, false, async (s, p, ct) => new(await s.Workflow.ExpenseBillSetup(
            p.GetValue(vendorSearch), p.GetValue(search), p.GetValue(limit), ct)));
        group.Subcommands.Add(choices);
    }
}
