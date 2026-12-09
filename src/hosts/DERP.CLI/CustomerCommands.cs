using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Customers;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Customers()
    {
        void BindCommand(Command command, bool writes,
            Func<CustomersDbContext, ParseResult, CancellationToken, Task<CommandResult>> action) =>
            Bind(command, writes, action, (services, configure) => services.AddDerpCustomers(configure));

        var group = new Command("customer", "Customer master data; no document posting or balances.");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var inactive = new Option<bool>("--inactive") { Description = "Include inactive records." };
        var list = new Command("list", "List by number, with stable pagination.") { limit, offset, inactive };
        BindCommand(list, false, async (db, p, ct) => new(await CustomerMasters(db).List(
            new(p.GetValue(inactive), p.GetValue(limit), p.GetValue(offset)), ct)));
        group.Subcommands.Add(list);

        var searchText = new Argument<string>("text") { Description = "Plain-text tokens to match across customer number, name and contact fields." };
        var searchLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 20 };
        var searchOffset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var searchInactive = new Option<bool>("--inactive") { Description = "Include inactive customers." };
        var search = new Command("search", "Search customers by relevance (pg_search); ties sort by UUID.")
            { searchText, searchLimit, searchOffset, searchInactive };
        BindCommand(search, false, async (db, p, ct) => new(await CustomerMasters(db).Search(
            new(p.GetValue(searchText)!, p.GetValue(searchInactive), p.GetValue(searchLimit), p.GetValue(searchOffset)), ct)));
        group.Subcommands.Add(search);

        var lookup = new Argument<string>("number") { Description = "Public number, normalized to uppercase; not UUID." };
        var show = new Command("show", "Show master data and audit metadata.") { lookup };
        BindCommand(show, false, async (db, p, ct) => new(await CustomerAsync(db, p.GetValue(lookup)!, ct)));
        group.Subcommands.Add(show);

        var number = new Option<string?>("--number") { Description = "Explicit public number; omitted means sequence-generated." };
        var name = Required("--name", "Customer name.");
        var contactName = new Option<string?>("--contact-name");
        var email = new Option<string?>("--email");
        var phone = new Option<string?>("--phone");
        var create = new Command("create", "Create a customer; never creates transactions.") { number, name, contactName, email, phone };
        BindCommand(create, true, async (db, p, ct) => new(await CustomerMasters(db).Create(new(
            Guid.NewGuid(), p.GetValue(name)!, p.GetValue(number), p.GetValue(contactName), p.GetValue(email), p.GetValue(phone)), ct)));
        group.Subcommands.Add(create);

        var currentKey = new Argument<string>("number");
        var newKey = new Option<string?>("--number") { Description = "New public number; UUID is retained. Old key is released." };
        var newName = new Option<string?>("--name");
        var newContactName = new Option<string?>("--contact-name");
        var newEmail = new Option<string?>("--email");
        var newPhone = new Option<string?>("--phone");
        var update = new Command("update", "Update supplied fields only; empty optional text clears it.") { currentKey, newKey, newName, newContactName, newEmail, newPhone };
        BindCommand(update, true, async (db, p, ct) =>
        {
            var entity = await CustomerAsync(db, p.GetValue(currentKey)!, ct);
            return new(await CustomerMasters(db).Update(new(entity.Id, Number: Change(p.GetValue(newKey)),
                Name: Change(p.GetValue(newName)), ContactName: Change(p.GetValue(newContactName)),
                Email: Change(p.GetValue(newEmail)), Phone: Change(p.GetValue(newPhone))), ct));
        });
        group.Subcommands.Add(update);

        foreach (var verb in new[] { "activate", "deactivate" })
        {
            var keyArgument = new Argument<string>("number");
            var command = new Command(verb, $"{verb} a customer; retain history.") { keyArgument };
            BindCommand(command, true, async (db, p, ct) =>
            {
                var entity = await CustomerAsync(db, p.GetValue(keyArgument)!, ct);
                return new(await CustomerMasters(db).Update(new(entity.Id, IsActive: verb == "activate"), ct));
            });
            group.Subcommands.Add(command);
        }

        return group;
    }

    private static Task<Customer> CustomerAsync(CustomersDbContext db, string key, CancellationToken ct) =>
        CustomerMasters(db).GetByNumber(key, ct);
}
