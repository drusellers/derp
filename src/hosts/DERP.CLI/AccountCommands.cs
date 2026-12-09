using System.CommandLine;
using DERP.GL;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Accounts()
    {
        var group = new Command("account", "Chart of accounts and posted account inquiry.");
        var typeFilter = new Option<AccountType?>("--type") { Description = "Filter by account type." };
        var inactive = new Option<bool>("--inactive") { Description = "Include inactive accounts." };
        var list = new Command("list", "List active accounts by number.") { typeFilter, inactive };
        Bind(list, false, async (db, p, ct) => new(await AccountMasters(db).List(new(p.GetValue(inactive), p.GetValue(typeFilter)), ct)));
        group.Subcommands.Add(list);

        var number = new Argument<string>("number") { Description = "Exact account number (not UUID)." };
        var show = new Command("show", "Show an account and its audit metadata.") { number };
        Bind(show, false, async (db, p, ct) => new(await AccountAsync(db, p.GetValue(number)!, ct)));
        group.Subcommands.Add(show);

        var createNumber = new Argument<string>("number");
        var name = Required("--name", "Account name.");
        var accountType = new Option<AccountType>("--type") { Required = true, Description = "Asset, Liability, Equity, Revenue or Expense." };
        var create = new Command("create", "Create a posting account.") { createNumber, name, accountType };
        Bind(create, true, async (db, p, ct) => new(await AccountMasters(db).Create(new(Guid.NewGuid(),
            p.GetValue(createNumber)!, p.GetValue(name)!, p.GetValue(accountType)), ct)));
        group.Subcommands.Add(create);

        foreach (var verb in new[] { "update", "activate", "deactivate" })
        {
            var accountNumber = new Argument<string>("number");
            var newName = Required("--name", "New account name.");
            var command = new Command(verb, verb == "update" ? "Rename an account; number and type are retained." : $"{verb} an account.") { accountNumber };
            if (verb == "update") command.Options.Add(newName);
            Bind(command, true, async (db, p, ct) =>
            {
                var account = await AccountAsync(db, p.GetValue(accountNumber)!, ct);
                return new(await AccountMasters(db).Update(new(account.Id, Name: verb == "update" ? p.GetValue(newName) : null,
                    IsActive: verb == "update" ? null : verb == "activate"), ct));
            });
            group.Subcommands.Add(command);
        }

        var balanceNumber = new Argument<string>("number");
        var asOf = Required("--as-of", "Inclusive accounting date (yyyy-MM-dd).");
        var balance = new Command("balance", "Posted balance; positive signed balance means debit, negative means credit.") { balanceNumber, asOf };
        Bind(balance, false, async (db, p, ct) => new(await new GlReports(db)
            .BalanceAsync(p.GetValue(balanceNumber)!, Date(p.GetValue(asOf)!), ct)));
        group.Subcommands.Add(balance);

        var ledgerNumber = new Argument<string>("number");
        var from = Required("--from", "Inclusive start accounting date (yyyy-MM-dd).");
        var to = Required("--to", "Inclusive end accounting date (yyyy-MM-dd).");
        var ledger = new Command("ledger", "Posted movements and debit-minus-credit opening/running/closing balances.") { ledgerNumber, from, to };
        Bind(ledger, false, async (db, p, ct) => new(await new GlReports(db)
            .LedgerAsync(p.GetValue(ledgerNumber)!, Date(p.GetValue(from)!), Date(p.GetValue(to)!), ct)));
        group.Subcommands.Add(ledger);
        return group;
    }
}
