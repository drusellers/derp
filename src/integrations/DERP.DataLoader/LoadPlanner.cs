using System.Collections.Immutable;
using DERP.Configuration;
using DERP.Customers;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.ProcureToPay;
using DERP.Vendors;

namespace DERP.DataLoader;

/// <summary>Plans from pre-resolved maps only. Mutations are tracked in a private session, never saved here.</summary>
internal sealed class LoadPlanner(LoadSession session, TargetSnapshot target, DataSet data, LoadOptions options, string environment)
{
    private readonly List<RecordChange> changes = [];
    public List<SupplierItemChange> SupplierWrites { get; } = [];
    public List<DerpConfigurationValue> ConfigurationWrites { get; } = [];
    private readonly Dictionary<string, (string Number, string Environment)> effectiveConfig = new(StringComparer.Ordinal);

    public LoadResult Plan()
    {
        // Honor dependency-valid manifest ordering; all lookups use the snapshot built before this method.
        foreach (var file in data.Files)
            switch (file.Type)
            {
                case "customers":
                    foreach (var row in data.Customers)
                        Master("customers", row.Number, row.Source, target.Customers,
                            () => new Customer(row.Number, row.Name), c => Contact(c, row),
                            c => session.Customers.Add(c));
                    CustomerTerms();
                    break;
                case "vendors":
                    foreach (var row in data.Vendors)
                        Master("vendors", row.Number, row.Source, target.Vendors,
                            () => new Vendor(row.Number, row.Name), v => Contact(v, row),
                            v => session.Vendors.Add(v));
                    VendorTerms();
                    break;
                case "items":
                    foreach (var row in data.Items)
                        Master("items", row.Number, row.Source, target.Items,
                            () => new Item(row.Number, row.Name, row.StandardPrice, stockingUnit: row.StockingUnit),
                            i => ItemValues(i, row), i => session.Items.Add(i));
                    break;
                case "warehouses":
                    foreach (var row in data.Warehouses) WarehouseValues(row);
                    break;
                case "accounts":
                    foreach (var row in data.Accounts)
                        Master("accounts", row.Number, row.Source, target.Accounts,
                            () => new Account(row.Number, row.Name, row.Type), a =>
                            {
                                if (a.Type != row.Type) Fail(row.Source, row.Number, "immutable", "Account type cannot be changed.");
                                var changed = a.Name != row.Name || a.IsActive != row.IsActive;
                                if (changed) { a.Rename(row.Name); if (row.IsActive) a.Activate(); else a.Deactivate(); }
                                return changed;
                            }, a => session.Gl.Add(a));
                    break;
                case "supplierItems": Suppliers(); break;
                case "postingAccounts": Configuration(); break;
            }
        var postings = EffectivePostings();
        var counts = changes.GroupBy(c => c.Type).Select(g => new TypeCounts(g.Key,
            g.Count(c => c.Kind == ChangeKind.Inserted), g.Count(c => c.Kind == ChangeKind.Updated),
            g.Count(c => c.Kind == ChangeKind.Unchanged), g.Count(c => c.Kind == ChangeKind.Skipped))).ToImmutableArray();
        return new(data.Company, options.Mode, environment, false, changes.ToImmutableArray(), counts, postings);
    }
    private void WarehouseValues(WarehouseInput row)
    {
        var facility = target.Warehouses.Find(row.Code);
        var parentKind = Eligibility(facility is not null, "warehouses", row.Code, row.Source);
        if (parentKind is null) return;
        var created = facility is null;
        facility ??= new WarehouseFacility(row.Code, row.Name);
        var address = row.AddressPresent ? row.Address?.Normalize() : facility.Address();
        var changed = facility.Name != row.Name || facility.IsActive != row.IsActive || facility.Address() != address;
        if (row.IsActive) facility.Activate();
        var states = new List<(Bin Bin, BinInput Input)>();
        foreach (var input in row.Bins.IsDefault ? [] : row.Bins)
        {
            var bin = facility.Bins.SingleOrDefault(b => b.Code == input.Code);
            var kind = Eligibility(!created && bin is not null, "bins", row.Code + "/" + input.Code, input.Source);
            if (kind is null) continue;
            var binChanged = bin is null || bin.Name != input.Name || bin.IsActive != input.IsActive;
            bin ??= facility.AddBin(input.Code, input.Name);
            bin.Rename(input.Name);
            if (input.IsActive) bin.Activate();
            states.Add((bin, input));
            changed |= binChanged;
            changes.Add(new("bins", row.Code + "/" + input.Code,
                kind == ChangeKind.Inserted ? ChangeKind.Inserted : binChanged ? ChangeKind.Updated : ChangeKind.Unchanged, null, input.Source));
        }
        if (row.DefaultBinCode is { } defaultCode)
        {
            var bin = facility.Bins.SingleOrDefault(b => b.Code == defaultCode);
            if (bin is null || !bin.IsActive || states.Any(s => s.Bin.Id == bin.Id && !s.Input.IsActive))
                Fail(row.Source, row.Code, "default-bin", "Choose an active owned default bin; define missing bins before selecting them.");
            changed |= facility.DefaultBinId != bin!.Id;
            facility.ChangeDefaultBin(bin!);
        }
        // Select the replacement first, then deactivate old bins. Omission never deletes existing bins.
        foreach (var state in states.Where(s => !s.Input.IsActive)) state.Bin.Deactivate(facility);
        if (facility.Name != row.Name) facility.Rename(row.Name);
        if (facility.Address() != address) facility.SetAddress(address);
        if (!row.IsActive) facility.Deactivate();
        if (created) { session.Warehouses.Add(facility); target.Warehouses.Add(row.Code, facility); }
        else if (changed) facility.Version = Guid.NewGuid();
        changes.Add(new("warehouses", row.Code, created ? ChangeKind.Inserted : changed ? ChangeKind.Updated : ChangeKind.Unchanged, null, row.Source));
    }

    private void CustomerTerms()
    {
        foreach (var row in data.Customers.Where(r => r.PaymentTermCode is not null || r.CreditLimit is not null))
        {
            var parent = target.Customers.Find(row.Number);
            if (parent is null || changes.Any(c => c.Type == "customers" && c.Key == row.Number && c.Kind == ChangeKind.Skipped)) continue;
            var existing = target.CustomerSettings.GetValueOrDefault(parent.Id);
            var code = row.PaymentTermCode ?? target.Terms.Values.Single(t => t.Id == (existing?.DefaultTermId ?? DERP.PaymentTerms.PaymentTerm.PrepayId)).Code;
            if (!target.Terms.TryGetValue(code, out var term)) Fail(row.Source, row.Number, "term", "Define the shared payment term before loading financial settings.");
            var limit = row.CreditLimit ?? existing?.CreditLimit ?? 0;
            var changed = existing is null || existing.DefaultTermId != term!.Id || existing.CreditLimit != limit;
            if (existing is null) session.Receivables.Add(new DERP.Receivables.CustomerFinancialSettings(parent.Id, term!.Id, limit));
            else if (changed) existing.Change(term!.Id, limit);
            changes.Add(new("customerFinancialSettings", "customer:" + row.Number, existing is null ? ChangeKind.Inserted : changed ? ChangeKind.Updated : ChangeKind.Unchanged, null, row.Source));
        }
    }
    private void VendorTerms()
    {
        foreach (var row in data.Vendors.Where(r => r.PaymentTermCode is not null || r.CreditLimit is not null))
        {
            var parent = target.Vendors.Find(row.Number);
            if (parent is null || changes.Any(c => c.Type == "vendors" && c.Key == row.Number && c.Kind == ChangeKind.Skipped)) continue;
            var existing = target.VendorSettings.GetValueOrDefault(parent.Id);
            var code = row.PaymentTermCode ?? target.Terms.Values.Single(t => t.Id == (existing?.DefaultTermId ?? DERP.PaymentTerms.PaymentTerm.PrepayId)).Code;
            if (!target.Terms.TryGetValue(code, out var term)) Fail(row.Source, row.Number, "term", "Define the shared payment term before loading financial settings.");
            var limit = row.CreditLimit ?? existing?.CreditLimit ?? 0;
            var changed = existing is null || existing.DefaultTermId != term!.Id || existing.CreditLimit != limit;
            if (existing is null) session.Payables.Add(new DERP.Payables.VendorFinancialSettings(parent.Id, term!.Id, limit));
            else if (changed) existing.Change(term!.Id, limit);
            changes.Add(new("vendorFinancialSettings", "vendor:" + row.Number, existing is null ? ChangeKind.Inserted : changed ? ChangeKind.Updated : ChangeKind.Unchanged, null, row.Source));
        }
    }

    private ChangeKind? Eligibility(bool exists, string type, string key, SourceRecord source)
    {
        if (exists && options.Mode == LoadMode.InsertOnly || !exists && options.Mode == LoadMode.UpdateOnly)
        {
            changes.Add(new(type, key, ChangeKind.Skipped, exists ? "already-exists" : "not-found", source));
            return null;
        }
        return exists ? ChangeKind.Updated : ChangeKind.Inserted;
    }
    private void Master<T>(string type, string key, SourceRecord source, RecordResolver<T> resolver,
        Func<T> create, Func<T, bool> update, Action<T> add) where T : class
    {
        var entity = resolver.Find(key);
        var kind = Eligibility(entity is not null, type, key, source);
        if (kind is null) return;
        if (entity is null)
        {
            entity = create(); update(entity); add(entity); resolver.Add(key, entity);
        }
        else if (!update(entity)) kind = ChangeKind.Unchanged;
        changes.Add(new(type, key, kind.Value, null, source));
    }
    private static string? Normal(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool Contact(Customer c, ContactInput row)
    {
        var name = Normal(row.ContactName.Or(c.ContactName)); var email = Normal(row.Email.Or(c.Email)); var phone = Normal(row.Phone.Or(c.Phone));
        var changed = c.Name != row.Name || c.IsActive != row.IsActive || c.ContactName != name || c.Email != email || c.Phone != phone;
        if (changed) { c.Rename(row.Name); c.UpdateContact(name, email, phone); if (row.IsActive) c.Activate(); else c.Deactivate(); }
        return changed;
    }
    private static bool Contact(Vendor v, ContactInput row)
    {
        var name = Normal(row.ContactName.Or(v.ContactName)); var email = Normal(row.Email.Or(v.Email)); var phone = Normal(row.Phone.Or(v.Phone));
        var changed = v.Name != row.Name || v.IsActive != row.IsActive || v.ContactName != name || v.Email != email || v.Phone != phone;
        if (changed) { v.Rename(row.Name); v.UpdateContact(name, email, phone); if (row.IsActive) v.Activate(); else v.Deactivate(); }
        return changed;
    }
    private static bool ItemValues(Item i, ItemInput row)
    {
        if (i.StockingUnit != row.StockingUnit) Fail(row.Source, row.Number, "immutable", "Stocking unit cannot be changed.");
        var description = Normal(row.Description.Or(i.Description));
        var changed = i.Name != row.Name || i.StandardPrice != row.StandardPrice || i.Description != description;
        if (changed) { i.Rename(row.Name); i.ChangeStandardPrice(row.StandardPrice); i.ChangeDescription(description); }
        return changed;
    }
    private void Suppliers()
    {
        bool WillApply(SupplierInput row)
        {
            var vendor = target.Vendors.Find(row.VendorNumber);
            var item = target.Items.Find(row.ItemNumber);
            var exists = vendor is not null && item is not null && target.Suppliers.ContainsKey((vendor.Id, item.Id));
            return options.Mode == LoadMode.Upsert || (options.Mode == LoadMode.InsertOnly ? !exists : exists);
        }
        var selectedPreferred = data.SupplierItems.Where(r => r.IsPreferred == true && WillApply(r))
            .ToDictionary(r => r.ItemNumber, r => r.VendorNumber);
        foreach (var row in data.SupplierItems)
        {
            var vendor = target.Vendors.Find(row.VendorNumber);
            var item = target.Items.Find(row.ItemNumber);
            var key = row.VendorNumber + "/" + row.ItemNumber;
            var existing = vendor is null || item is null ? null : target.Suppliers.GetValueOrDefault((vendor.Id, item.Id));
            var kind = Eligibility(existing is not null, "supplierItems", key, row.Source);
            if (kind is null) continue;
            if (vendor is null || item is null) Fail(row.Source, key, "reference", "A supplier parent is missing after applying the selected mode.");
            if (!vendor!.IsActive) Fail(row.Source, key, "supplier", "Supplier setup requires an active vendor.");
            var preferred = row.IsPreferred ?? (selectedPreferred.TryGetValue(row.ItemNumber, out var selected)
                && selected != row.VendorNumber ? false : existing?.IsPreferred ?? false);
            if (existing?.LeadTimeDays == row.LeadTimeDays && existing.UnitPrice == row.UnitPrice
                && existing.VendorItemNumber == row.VendorItemNumber && existing.IsPreferred == preferred) kind = ChangeKind.Unchanged;
            else SupplierWrites.Add(new(vendor.Id, item!.Id, row.LeadTimeDays, row.UnitPrice, row.VendorItemNumber, preferred));
            changes.Add(new("supplierItems", key, kind.Value, null, row.Source));
        }
    }
    private void Configuration()
    {
        foreach (var row in data.PostingAccounts)
        {
            var normalized = ConfigurationKeys.NormalizeKey(row.Key);
            var existing = target.Configuration.SingleOrDefault(c => c.NormalizedKey == normalized && c.EnvironmentName == environment);
            var kind = Eligibility(existing is not null, "postingAccounts", row.Key, row.Source);
            if (kind is not null)
            {
                if (existing is { IsActive: true, IsDeleted: false } && existing.Value == row.AccountNumber) kind = ChangeKind.Unchanged;
                else ConfigurationWrites.Add(new(row.Key, row.AccountNumber, environment,
                    existing?.ContentType ?? ConfigurationDataDefaults.DefaultContentType, existing?.Description));
                changes.Add(new("postingAccounts", row.Key, kind.Value, null, row.Source));
                effectiveConfig.Add(row.Key, (row.AccountNumber, environment));
            }
            else
            {
                var effective = target.Configuration.Where(c => c.NormalizedKey == normalized && c.IsActive && !c.IsDeleted)
                    .OrderByDescending(c => c.EnvironmentName == environment).FirstOrDefault();
                if (effective is not null) effectiveConfig.Add(row.Key, (effective.Value, effective.EnvironmentName));
            }
        }
    }
    private ImmutableArray<ResolvedPosting> EffectivePostings()
    {
        var result = ImmutableArray.CreateBuilder<ResolvedPosting>();
        foreach (var role in data.PostingAccounts)
        {
            if (!effectiveConfig.TryGetValue(role.Key, out var selected))
            { result.Add(new(role.Key, null, null, null)); continue; }
            var account = target.Accounts.Find(selected.Number);
            if (account is null || !account.IsActive || account.Type != role.Type)
                Fail(role.Source, role.Key, "posting", "Resulting posting configuration must resolve to an active account of the required type.");
            result.Add(new(role.Key, account!.Number, account.Id, selected.Environment));
        }
        var configured = result.Where(r => r.AccountId is not null).ToArray();
        foreach (var prefix in new[] { "Sales:", "Purchasing:" })
        {
            var group = configured.Where(r => r.Key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (group.Select(r => r.AccountId).Distinct().Count() != group.Length)
                Fail(data.PostingAccounts[0].Source, prefix, "posting", "Resulting process posting accounts must be distinct.");
        }
        var cash = configured.Where(r => r.Key.EndsWith(":Cash", StringComparison.Ordinal)).ToArray();
        if (cash.Length == 2 && cash[0].AccountId != cash[1].AccountId)
            Fail(data.PostingAccounts[0].Source, "Cash", "posting", "Both resulting cash roles must agree.");
        return result.ToImmutable();
    }
    private static void Fail(SourceRecord source, string key, string code, string message) =>
        DataDirectoryReader.Fail(source.File, source.Path, code, message, key);
}
