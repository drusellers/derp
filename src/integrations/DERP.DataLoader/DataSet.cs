using System.Collections.Immutable;
using DERP.GL;

namespace DERP.DataLoader;

public sealed record DataDiagnostic(string File, string Path, string Code, string Message, string? Key = null);
public sealed class DataLoadException : InvalidOperationException
{
    public ImmutableArray<DataDiagnostic> Diagnostics { get; }
    public DataLoadException(DataDiagnostic diagnostic) : base(diagnostic.Message) => Diagnostics = [diagnostic];
    public DataLoadException(IEnumerable<DataDiagnostic> diagnostics) : base("Dataset validation failed.") => Diagnostics = diagnostics.ToImmutableArray();
}
public readonly record struct OptionalText(bool IsPresent, string? Value)
{
    public string? Or(string? existing) => IsPresent ? Value : existing;
}
public sealed record SourceRecord(string File, string Path);
public sealed record CompanyInput(string Code, string Name, string Description, string CurrencyCode);
public sealed record ContactInput(string Number, string Name, bool IsActive, OptionalText ContactName,
    OptionalText Email, OptionalText Phone, SourceRecord Source, string? PaymentTermCode = null, decimal? CreditLimit = null);
public sealed record ItemInput(string Number, string Name, string StockingUnit, decimal StandardPrice,
    OptionalText Description, SourceRecord Source);
public sealed record BinInput(string Code, string Name, bool IsActive, SourceRecord Source);
public sealed record WarehouseInput(string Code, string Name, bool IsActive, SourceRecord Source,
    bool AddressPresent = false, DERP.Warehouse.WarehouseAddressData? Address = null,
    ImmutableArray<BinInput> Bins = default, string? DefaultBinCode = null);
public sealed record AccountInput(string Number, string Name, AccountType Type, bool IsActive, SourceRecord Source);
public sealed record SupplierInput(string VendorNumber, string ItemNumber, int LeadTimeDays,
    decimal UnitPrice, string VendorItemNumber, SourceRecord Source, bool? IsPreferred = null);
public sealed record PostingInput(string Key, string AccountNumber, AccountType Type, SourceRecord Source);
public sealed record ManifestEntry(string Type, string Path);
public sealed record DataSet(CompanyInput Company, ImmutableArray<ManifestEntry> Files,
    ImmutableArray<ContactInput> Customers, ImmutableArray<ContactInput> Vendors, ImmutableArray<ItemInput> Items,
    ImmutableArray<WarehouseInput> Warehouses, ImmutableArray<AccountInput> Accounts,
    ImmutableArray<PostingInput> PostingAccounts, ImmutableArray<SupplierInput> SupplierItems);
