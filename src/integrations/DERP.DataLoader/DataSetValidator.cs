namespace DERP.DataLoader;

/// <summary>Pure dataset reference checks; target-database resolution is a separate batched stage.</summary>
internal static class DataSetValidator
{
    public static void Validate(DataSet data)
    {
        var errors = new List<DataDiagnostic>();
        void Error(SourceRecord source, string code, string message, string key) => errors.Add(new(source.File, source.Path, code, message, key));
        void Unique<T>(IEnumerable<T> rows, Func<T, string> key, Func<T, SourceRecord> source)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows) if (!keys.Add(key(row))) Error(source(row), "duplicate", "Duplicate public key or supplier pair.", key(row));
        }
        Unique(data.Customers, r => r.Number, r => r.Source);
        Unique(data.Vendors, r => r.Number, r => r.Source);
        Unique(data.Items, r => r.Number, r => r.Source);
        Unique(data.Warehouses, r => r.Code, r => r.Source);
        foreach (var warehouse in data.Warehouses)
        {
            if (warehouse.AddressPresent) warehouse.Address?.Normalize();
            if (warehouse.Bins.IsDefault) continue;
            Unique(warehouse.Bins, b => b.Code, b => b.Source);
            if (warehouse.DefaultBinCode is { } code && warehouse.Bins.Any(b => b.Code == code && !b.IsActive))
                Error(warehouse.Source, "default-bin", "The selected default bin must be active.", warehouse.Code + "/" + code);
        }
        Unique(data.Accounts, r => r.Number, r => r.Source);
        Unique(data.SupplierItems, r => r.VendorNumber + "/" + r.ItemNumber, r => r.Source);
        foreach (var group in data.SupplierItems.Where(r => r.IsPreferred == true).GroupBy(r => r.ItemNumber).Where(g => g.Count() > 1))
            Error(group.First().Source, "preferred", "Only one preferred vendor per item is allowed.", group.Key);
        var vendors = data.Vendors.Select(v => v.Number).ToHashSet(StringComparer.Ordinal);
        var items = data.Items.Select(i => i.Number).ToHashSet(StringComparer.Ordinal);
        var accounts = data.Accounts.GroupBy(a => a.Number).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var row in data.SupplierItems)
            if (!vendors.Contains(row.VendorNumber) || !items.Contains(row.ItemNumber))
                Error(row.Source, "reference", "Supplier references must resolve within the dataset.", row.VendorNumber + "/" + row.ItemNumber);
        foreach (var row in data.PostingAccounts)
            if (!accounts.TryGetValue(row.AccountNumber, out var account) || !account.IsActive || account.Type != row.Type)
                Error(row.Source, "posting", "Posting role must reference an active dataset account of the required type.", row.Key);
        foreach (var prefix in new[] { "Sales:", "Purchasing:" })
        {
            var roles = data.PostingAccounts.Where(r => r.Key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (roles.Select(r => r.AccountNumber).Distinct(StringComparer.Ordinal).Count() != roles.Length)
                Error(roles[0].Source, "posting", "Each process requires distinct posting accounts.", prefix);
        }
        var cash = data.PostingAccounts.Where(r => r.Key.EndsWith(":Cash", StringComparison.Ordinal)).ToArray();
        if (cash[0].AccountNumber != cash[1].AccountNumber)
            Error(cash[1].Source, "posting", "Both processes must share the cash account.", cash[1].Key);
        if (errors.Count > 0) throw new DataLoadException(errors);
    }
}
