using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.GL;

namespace DERP.DataLoader;

/// <summary>Reads the v1 data/manifest contract documented in test-data/test-companies/README.md. Never fetches schemas.</summary>
public sealed class DataDirectoryReader
{
    private static readonly string[] Types = ["company", "customers", "vendors", "items", "warehouses", "accounts", "postingAccounts", "supplierItems"];

    public async Task<DataSet> ReadAsync(string directory = "data", CancellationToken ct = default)
    {
        var root = Path.GetFullPath(directory);
        var manifest = await ReadFile(root, "manifest.json", ct);
        Shape(manifest, "manifest.json", "$", ["formatVersion", "companyCode", "files"], []);
        if (Integer(manifest, "formatVersion", "manifest.json", "$") != 1) Fail("manifest.json", "$.formatVersion", "version", "Only format version 1 is supported.");
        var code = Text(manifest, "companyCode", "manifest.json", "$");
        Trimmed(code, int.MaxValue, "manifest.json", "$.companyCode");
        if (new DirectoryInfo(root).Parent?.Name != code)
            Fail("manifest.json", "$.companyCode", "company", "Company code must match the parent folder of the data directory.");
        var files = Array(manifest, "files", "manifest.json", "$");
        var entries = ImmutableArray.CreateBuilder<ManifestEntry>();
        var types = new HashSet<string>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var referencing = false;
        foreach (var (entry, i) in files.EnumerateArray().Select((e, i) => (e, i)))
        {
            var path = "$.files[" + i + "]";
            Shape(entry, "manifest.json", path, ["type", "path"], [], false);
            var type = Text(entry, "type", "manifest.json", path);
            var name = Text(entry, "path", "manifest.json", path);
            if (!Types.Contains(type) || !types.Add(type)) Fail("manifest.json", path + ".type", "manifest", "Unknown or duplicate document type.");
            if (!SafeName(name) || name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) || !paths.Add(name))
                Fail("manifest.json", path + ".path", "path", "Use unique .json filenames inside data/, without paths or manifest self-reference.");
            if ((i == 0) != (type == "company")) Fail("manifest.json", path, "order", "Company must be the first document.");
            if (type is "postingAccounts" or "supplierItems") referencing = true;
            else if (referencing) Fail("manifest.json", path, "order", "All independent masters/accounts must precede referencing setup.");
            entries.Add(new(type, name));
        }
        if (types.Count != Types.Length) Fail("manifest.json", "$.files", "manifest", "Include every known document type exactly once.");
        var documents = new Dictionary<string, (string File, JsonElement Json)>(StringComparer.Ordinal);
        foreach (var entry in entries) documents.Add(entry.Type, (entry.Path, await ReadFile(root, entry.Path, ct)));
        var company = documents["company"];
        Shape(company.Json, company.File, "$", ["code", "name", "description", "currencyCode"], []);
        var profile = new CompanyInput(Text(company.Json, "code", company.File, "$"), Name(company.Json, company.File, "$"),
            Text(company.Json, "description", company.File, "$"), Text(company.Json, "currencyCode", company.File, "$"));
        Trimmed(profile.Description, int.MaxValue, company.File, "$.description");
        if (profile.Code != code || !Regex.IsMatch(profile.CurrencyCode, "^[A-Z]{3}\\z"))
            Fail(company.File, "$", "company", "Profile code must agree with the manifest; currency must be three uppercase letters.");
        var customers = Contacts(documents["customers"]);
        var vendors = Contacts(documents["vendors"]);
        var items = Rows(documents["items"], (e, f, p) =>
        {
            Shape(e, f, p, ["number", "name", "stockingUnit", "standardPrice"], ["description"], false);
            var unit = Text(e, "stockingUnit", f, p);
            if (!Regex.IsMatch(unit, "^[A-Z0-9][A-Z0-9._-]{0,9}\\z")) Fail(f, p + ".stockingUnit", "unit", "Invalid stocking unit.");
            return new ItemInput(Key(e, "number", f, p), Name(e, f, p), unit, Money(e.GetProperty("standardPrice"), f, p + ".standardPrice"),
                Optional(e, "description", f, p), new(f, p));
        });
        var warehouses = Rows(documents["warehouses"], (e, f, p) =>
        {
            Shape(e, f, p, ["code", "name", "isActive"], ["address", "bins", "defaultBin"], false);
            var present = e.TryGetProperty("address", out var raw);
            DERP.Warehouse.WarehouseAddressData? address = null;
            if (present && raw.ValueKind != JsonValueKind.Null)
            {
                Shape(raw, f, p + ".address", ["name", "line1", "city", "region", "postalCode", "countryCode"], ["line2"], false);
                try
                {
                    address = new DERP.Warehouse.WarehouseAddressData(Text(raw, "name", f, p), Text(raw, "line1", f, p),
                        Optional(raw, "line2", f, p, 200).Value, Text(raw, "city", f, p), Text(raw, "region", f, p),
                        Text(raw, "postalCode", f, p), Text(raw, "countryCode", f, p)).Normalize();
                }
                catch (ArgumentException ex) { Fail(f, p + ".address", "address", ex.Message); }
            }
            var bins = e.TryGetProperty("bins", out _) ? Array(e, "bins", f, p).EnumerateArray().Select((b, i) =>
            {
                var path = p + ".bins[" + i + "]";
                Shape(b, f, path, ["code", "name", "isActive"], [], false);
                return new BinInput(Key(b, "code", f, path), Name(b, f, path), Boolean(b, "isActive", f, path), new(f, path));
            }).ToImmutableArray() : default;
            var defaultBin = e.TryGetProperty("defaultBin", out _) ? Key(e, "defaultBin", f, p) : null;
            return new WarehouseInput(Key(e, "code", f, p), Name(e, f, p), Boolean(e, "isActive", f, p), new(f, p), present, address, bins, defaultBin);
        });
        var accounts = Rows(documents["accounts"], (e, f, p) =>
        {
            Shape(e, f, p, ["number", "name", "type", "isActive"], [], false);
            var number = Text(e, "number", f, p); Trimmed(number, 50, f, p + ".number");
            var type = Text(e, "type", f, p);
            if (!Enum.GetNames<AccountType>().Contains(type)) Fail(f, p + ".type", "enum", "Unknown account type.");
            return new AccountInput(number, Name(e, f, p), Enum.Parse<AccountType>(type), Boolean(e, "isActive", f, p), new(f, p));
        });
        var suppliers = Rows(documents["supplierItems"], (e, f, p) =>
        {
            Shape(e, f, p, ["vendorNumber", "itemNumber", "leadTimeDays", "unitPrice", "vendorItemNumber"], ["isPreferred"], false);
            var days = Integer(e, "leadTimeDays", f, p);
            if (days is < 0 or > 3650) Fail(f, p + ".leadTimeDays", "range", "Lead time must be 0–3650 calendar days.");
            var sku = Text(e, "vendorItemNumber", f, p);
            Trimmed(sku, 100, f, p + ".vendorItemNumber");
            return new SupplierInput(Key(e, "vendorNumber", f, p), Key(e, "itemNumber", f, p), days,
                Money(e.GetProperty("unitPrice"), f, p + ".unitPrice"), sku, new(f, p),
                e.TryGetProperty("isPreferred", out _) ? Boolean(e, "isPreferred", f, p) : null);
        });
        var postings = Posting(documents["postingAccounts"]);
        var result = new DataSet(profile, entries.ToImmutable(), customers, vendors, items, warehouses, accounts, postings, suppliers);
        DataSetValidator.Validate(result);
        return result;
    }

    private static ImmutableArray<ContactInput> Contacts((string File, JsonElement Json) doc) => Rows(doc, (e, f, p) =>
    {
        Shape(e, f, p, ["number", "name", "isActive"], ["contactName", "email", "phone", "paymentTermCode", "creditLimit"], false);
        string? term = null;
        if (e.TryGetProperty("paymentTermCode", out _))
        {
            term = Text(e, "paymentTermCode", f, p);
            if (!Regex.IsMatch(term, "^[A-Z0-9][A-Z0-9_-]{0,49}\\z")) Fail(f, p + ".paymentTermCode", "term", "Use an uppercase normalized payment-term code.");
        }
        decimal? limit = null;
        if (e.TryGetProperty("creditLimit", out var raw))
        {
            if (raw.ValueKind != JsonValueKind.Number) Fail(f, p + ".creditLimit", "type", "Credit limit must be a number.");
            var scaled = ExactScaled(raw.GetRawText(), 2, f, p + ".creditLimit");
            if (scaled < 0 || scaled > BigInteger.Parse("9999999999999999999", CultureInfo.InvariantCulture))
                Fail(f, p + ".creditLimit", "range", "Credit limit must fit nonnegative numeric(19,2).");
            limit = (decimal)scaled / 100m;
        }
        return new ContactInput(Key(e, "number", f, p), Name(e, f, p), Boolean(e, "isActive", f, p),
            Optional(e, "contactName", f, p, 200), Optional(e, "email", f, p, 320), Optional(e, "phone", f, p, 50), new(f, p), term, limit);
    });
    private static ImmutableArray<T> Rows<T>((string File, JsonElement Json) doc, Func<JsonElement, string, string, T> read)
    {
        Shape(doc.Json, doc.File, "$", ["items"], []);
        return Array(doc.Json, "items", doc.File, "$").EnumerateArray()
            .Select((e, i) => read(e, doc.File, "$.items[" + i + "]")).ToImmutableArray();
    }
    private static ImmutableArray<PostingInput> Posting((string File, JsonElement Json) doc)
    {
        Shape(doc.Json, doc.File, "$", ["orderToCash", "procureToPay"], []);
        var result = ImmutableArray.CreateBuilder<PostingInput>();
        string[] optionalRoles = ["shippingRevenue", "taxPayable", "freightExpense", "purchaseTaxExpense"];
        void Group(string name, string prefix, (string Field, string Role, AccountType Type)[] roles)
        {
            var obj = doc.Json.GetProperty(name);
            Shape(obj, doc.File, "$." + name, roles.Where(r => !optionalRoles.Contains(r.Field)).Select(r => r.Field).ToArray(),
                roles.Where(r => optionalRoles.Contains(r.Field)).Select(r => r.Field).ToArray(), false);
            foreach (var role in roles)
            {
                if (!obj.TryGetProperty(role.Field, out _)) continue;
                var number = Text(obj, role.Field, doc.File, "$." + name);
                Trimmed(number, 50, doc.File, "$." + name + "." + role.Field);
                result.Add(new(prefix + ":Accounts:" + role.Role, number, role.Type, new(doc.File, "$." + name + "." + role.Field)));
            }
        }
        Group("orderToCash", "Sales", [("receivables", "Receivables", AccountType.Asset), ("revenue", "Revenue", AccountType.Revenue), ("cash", "Cash", AccountType.Asset), ("shippingRevenue", "ShippingRevenue", AccountType.Revenue), ("taxPayable", "TaxPayable", AccountType.Liability)]);
        Group("procureToPay", "Purchasing", [("inventory", "Inventory", AccountType.Asset), ("receivedNotInvoiced", "ReceivedNotInvoiced", AccountType.Liability), ("payables", "Payables", AccountType.Liability), ("cash", "Cash", AccountType.Asset), ("freightExpense", "FreightExpense", AccountType.Expense), ("purchaseTaxExpense", "PurchaseTaxExpense", AccountType.Expense)]);
        return result.ToImmutable();
    }
    private static bool SafeName(string name) => name.EndsWith(".json", StringComparison.Ordinal)
        && name.Length > 5 && !Path.IsPathRooted(name) && !name.Any(c => c is '/' or '\\' or ':' || char.IsControl(c))
        && name != "..";
    private static async Task<JsonElement> ReadFile(string root, string name, CancellationToken ct)
    {
        var file = Path.Combine(root, name);
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0)
                Fail(name, "$", "file", "A regular, non-symlinked JSON file is required.");
            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(file, ct));
            Duplicates(doc.RootElement, name, "$");
            return doc.RootElement.Clone();
        }
        catch (JsonException ex) { throw new DataLoadException(new DataDiagnostic(name, ex.Path ?? "$", "json", "Invalid JSON: " + ex.Message)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new DataLoadException(new DataDiagnostic(name, "$", "file", "Unable to read dataset file.")); }
    }
    private static void Duplicates(JsonElement value, string file, string path)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) Fail(file, path + "." + property.Name, "duplicate", "Duplicate JSON property.");
                Duplicates(property.Value, file, path + "." + property.Name);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var (element, i) in value.EnumerateArray().Select((e, i) => (e, i))) Duplicates(element, file, path + "[" + i + "]");
    }
    private static void Shape(JsonElement obj, string file, string path, string[] required, string[] optional, bool metadata = true)
    {
        if (obj.ValueKind != JsonValueKind.Object) Fail(file, path, "shape", "Expected an object.");
        foreach (var name in required) if (!obj.TryGetProperty(name, out _)) Fail(file, path + "." + name, "required", "Required property is missing.");
        foreach (var property in obj.EnumerateObject())
            if (!required.Contains(property.Name) && !optional.Contains(property.Name) && !(metadata && property.Name == "$schema"))
                Fail(file, path + "." + property.Name, "unknown", "Unknown property.");
        if (metadata && obj.TryGetProperty("$schema", out var schema) && (schema.ValueKind != JsonValueKind.String || schema.GetString()!.Length == 0))
            Fail(file, path + ".$schema", "schema", "$schema must be nonempty text.");
    }
    private static JsonElement Array(JsonElement obj, string name, string file, string path)
    {
        var value = obj.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Array) Fail(file, path + "." + name, "type", "Expected an array.");
        return value;
    }
    private static string Text(JsonElement obj, string name, string file, string path)
    {
        var value = obj.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String) Fail(file, path + "." + name, "type", "Expected text.");
        return value.GetString()!;
    }
    private static void Trimmed(string text, int max, string file, string path)
    {
        if (string.IsNullOrWhiteSpace(text) || text != text.Trim() || text.Length > max)
            Fail(file, path, "text", "Expected nonblank trimmed text within the field length limit.");
    }
    private static string Name(JsonElement obj, string file, string path)
    {
        var text = Text(obj, "name", file, path); Trimmed(text, 200, file, path + ".name"); return text;
    }
    private static string Key(JsonElement obj, string name, string file, string path)
    {
        var text = Text(obj, name, file, path);
        if (!Regex.IsMatch(text, "^[A-Z0-9][A-Z0-9._-]{0,49}\\z")) Fail(file, path + "." + name, "key", "Invalid uppercase public key.");
        return text;
    }
    private static OptionalText Optional(JsonElement obj, string name, string file, string path, int max = int.MaxValue)
    {
        if (!obj.TryGetProperty(name, out var value)) return default;
        if (value.ValueKind == JsonValueKind.Null) return new(true, null);
        if (value.ValueKind != JsonValueKind.String || value.GetString()!.Length > max) Fail(file, path + "." + name, "type", "Invalid optional text or length.");
        return new(true, value.GetString());
    }
    private static bool Boolean(JsonElement obj, string name, string file, string path)
    {
        var value = obj.GetProperty(name);
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) Fail(file, path + "." + name, "type", "Expected a boolean.");
        return value.GetBoolean();
    }
    private static int Integer(JsonElement obj, string name, string file, string path)
    {
        var value = obj.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number) Fail(file, path + "." + name, "type", "Expected an integer.");
        var number = ExactScaled(value.GetRawText(), 0, file, path + "." + name);
        if (number < int.MinValue || number > int.MaxValue) Fail(file, path + "." + name, "range", "Integer out of range.");
        return (int)number;
    }
    private static decimal Money(JsonElement value, string file, string path)
    {
        if (value.ValueKind != JsonValueKind.Number) Fail(file, path, "type", "Expected a numeric price.");
        var scaled = ExactScaled(value.GetRawText(), 4, file, path);
        if (scaled < 0 || scaled > BigInteger.Parse("9999999999999999999", CultureInfo.InvariantCulture))
            Fail(file, path, "range", "Price must fit nonnegative numeric(19,4) without rounding.");
        return (decimal)scaled / 10000m;
    }
    // Convert raw JSON number to an integer at the requested scale, without decimal/double rounding.
    private static BigInteger ExactScaled(string token, int scale, string file, string path)
    {
        var parts = token.ToLowerInvariant().Split('e');
        var coefficient = parts[0].Replace(".", "");
        var fraction = parts[0].Contains('.') ? parts[0].Length - parts[0].IndexOf('.') - 1 : 0;
        if (!int.TryParse(parts.Length == 2 ? parts[1] : "0", NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent)
            || exponent is < -10000 or > 10000 || coefficient.Length > 10000)
            Fail(file, path, "precision", "Number exponent/length exceeds supported bounds.");
        var integer = BigInteger.Parse(coefficient, CultureInfo.InvariantCulture);
        var shift = exponent - fraction + scale;
        if (shift >= 0) return integer * BigInteger.Pow(10, shift);
        var divisor = BigInteger.Pow(10, -shift);
        var quotient = BigInteger.DivRem(integer, divisor, out var remainder);
        if (remainder != 0) Fail(file, path, "precision", "Number cannot be represented exactly at the required scale.");
        return quotient;
    }
    internal static void Fail(string file, string path, string code, string message, string? key = null) =>
        throw new DataLoadException(new DataDiagnostic(file, path, code, message, key));
}
