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
        BindCommand(list, false, async (db, p, ct) =>
        {
            var pageSize = p.GetValue(limit);
            var skip = p.GetValue(offset);
            if (pageSize is < 1 or > 1000 || skip < 0)
                throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
            var query = db.Customers.AsNoTracking().AsQueryable();
            if (!p.GetValue(inactive)) query = query.Where(e => e.IsActive);
            return new(await query.OrderBy(e => e.Number).ThenBy(e => e.Id).Skip(skip).Take(pageSize)
                .Select(e => new { e.Id, e.Number, e.Name, e.IsActive }).ToListAsync(ct));
        });
        group.Subcommands.Add(list);

        var searchText = new Argument<string>("text") { Description = "Plain-text tokens to match across customer number, name and contact fields." };
        var searchLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 20 };
        var searchOffset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var searchInactive = new Option<bool>("--inactive") { Description = "Include inactive customers." };
        var search = new Command("search", "Search customers by relevance (pg_search); ties sort by UUID.")
            { searchText, searchLimit, searchOffset, searchInactive };
        BindCommand(search, false, async (db, p, ct) =>
        {
            var pageSize = p.GetValue(searchLimit);
            var skip = p.GetValue(searchOffset);
            if (pageSize is < 1 or > 1000 || skip < 0)
                throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
            return new(await db.Customers.SearchCustomers(p.GetValue(searchText)!, p.GetValue(searchInactive))
                .Skip(skip).Take(pageSize).ToListAsync(ct));
        });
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
        BindCommand(create, true, async (db, p, ct) =>
        {
            var entity = new Customer(p.GetValue(name)!);
            if (p.GetValue(number) is { } explicitKey) entity.ChangeNumber(explicitKey);
            entity.UpdateContact(p.GetValue(contactName), p.GetValue(email), p.GetValue(phone));
            db.Customers.Add(entity);
            await db.SaveChangesAsync(ct);
            return new(entity);
        });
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
            if (p.GetValue(newKey) is null && p.GetValue(newName) is null && p.GetValue(newContactName) is null && p.GetValue(newEmail) is null && p.GetValue(newPhone) is null)
                throw new ArgumentException("Supply at least one field to update.");
            var entity = await CustomerAsync(db, p.GetValue(currentKey)!, ct);
            if (p.GetValue(newKey) is { } keyValue) entity.ChangeNumber(keyValue);
            if (p.GetValue(newName) is { } nameValue) entity.Rename(nameValue);
            entity.UpdateContact(p.GetValue(newContactName) ?? entity.ContactName,
                p.GetValue(newEmail) ?? entity.Email, p.GetValue(newPhone) ?? entity.Phone);
            await db.SaveChangesAsync(ct);
            return new(entity);
        });
        group.Subcommands.Add(update);

        foreach (var verb in new[] { "activate", "deactivate" })
        {
            var keyArgument = new Argument<string>("number");
            var command = new Command(verb, $"{verb} a customer; retain history.") { keyArgument };
            BindCommand(command, true, async (db, p, ct) =>
            {
                var entity = await CustomerAsync(db, p.GetValue(keyArgument)!, ct);
                if (verb == "activate") entity.Activate(); else entity.Deactivate();
                await db.SaveChangesAsync(ct);
                return new(entity);
            });
            group.Subcommands.Add(command);
        }

        return group;
    }

    private static async Task<Customer> CustomerAsync(CustomersDbContext db, string key, CancellationToken ct)
    {
        var normalized = Customer.NormalizeNumber(key);
        return await db.Customers.SingleOrDefaultAsync(e => e.Number == normalized, ct)
            ?? throw new KeyNotFoundException($"Customer '{normalized}' was not found.");
    }
}
