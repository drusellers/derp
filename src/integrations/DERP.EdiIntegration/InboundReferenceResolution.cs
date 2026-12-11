using DERP.Customers;
using DERP.EDI;
using DERP.Inventory;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

internal sealed record InboundReferences(IReadOnlyList<DraftOrderImportLine> Lines, IReadOnlyList<Guid> Versions,
    EdiResolvedAddresses? Addresses, IReadOnlyList<string> Notices, IReadOnlyList<EdiReferenceEvidence> Evidence);

internal static class InboundReferenceResolution
{
    internal static async Task<InboundReferences> Resolve(Guid partnerId, Guid customerId, Inbound850Order order,
        EdiDbContext edi, InventoryDbContext inventory, CustomersDbContext customers, PartnerOperations authorization,
        bool locked, bool structured, CancellationToken ct)
    {
        Exception Error(string code, string message, EdiReferenceContext? reference = null) => structured
            ? new EdiProcessingException(code, message) { Reference = reference } : new ArgumentException(message);
        var identifiers = order.Lines.SelectMany(l => l.ProductIdentifiers).Select(i => i.Identifier).Distinct().ToArray();
        var maps = await edi.ItemReferences.AsNoTracking().Where(x => x.PartnerId == partnerId && identifiers.Contains(x.ExternalIdentifier))
            .OrderBy(x => x.Qualifier).ThenBy(x => x.ExternalIdentifier).ToListAsync(ct);
        var supplied = order.Lines.SelectMany(l => l.ProductIdentifiers).Select(i => (i.Qualifier, i.Identifier)).ToHashSet();
        maps.RemoveAll(m => !supplied.Contains((m.Qualifier, m.ExternalIdentifier)));
        var byReference = maps.ToDictionary(x => (x.Qualifier, x.ExternalIdentifier));
        var vp = order.Lines.SelectMany(l => l.ProductIdentifiers).Where(i => i.Qualifier == "VP" && !byReference.ContainsKey((i.Qualifier, i.Identifier)))
            .Select(i => i.Identifier).Distinct().ToArray();
        var direct = locked
            ? await inventory.Items.FromSqlInterpolated($"SELECT * FROM inventory.items WHERE item_number = ANY({vp}) ORDER BY id FOR SHARE").AsNoTracking().ToDictionaryAsync(i => i.Number, ct)
            : await inventory.Items.AsNoTracking().Where(i => vp.Contains(i.Number)).ToDictionaryAsync(i => i.Number, ct);
        List<Guid> versions = maps.Select(x => x.Version).ToList();
        List<string> notices = [];
        List<Guid> selected = [];
        foreach (var line in order.Lines)
        {
            HashSet<Guid> candidates = [];
            List<X12ProductIdentifier> unresolved = [];
            foreach (var identifier in line.ProductIdentifiers)
            {
                if (identifier.Qualifier is not ("VP" or "BP" or "UP" or "VN")) { unresolved.Add(identifier); continue; }
                if (byReference.TryGetValue((identifier.Qualifier, identifier.Identifier), out var map))
                {
                    if (!map.IsActive) throw Error("inactive-item-reference", $"Line {line.Number}: the {identifier.Qualifier} mapping is inactive.",
                        new(identifier.Qualifier, identifier.Identifier, LineNumber: line.Number));
                    candidates.Add(map.ItemId);
                }
                else if (identifier.Qualifier == "VP" && direct.TryGetValue(identifier.Identifier, out var item)) candidates.Add(item.Id);
                else unresolved.Add(identifier);
            }
            if (candidates.Count > 1) throw Error("conflicting-item-references", $"Line {line.Number}: supplied identifiers resolve to different inventory items. Correct the mappings before processing.", new(null, null, LineNumber: line.Number));
            if (candidates.Count == 0)
            {
                var first = line.ProductIdentifiers.FirstOrDefault(i => i.Qualifier is "VP" or "BP" or "UP" or "VN");
                if (first is null) throw Error("unsupported-item-qualifier", $"Line {line.Number}: none of the supplied product qualifiers is supported for item resolution (VP/BP/UP/VN only).");
                throw Error("unknown-item-reference", $"Line {line.Number}: no supplied identifier resolves to an inventory item. Save an exact VP/BP/UP/VN mapping; no item will be invented.", new(first.Qualifier, first.Identifier, LineNumber: line.Number));
            }
            selected.Add(candidates.Single());
            if (unresolved.Count > 0) notices.Add($"Line {line.Number}: resolved by the known identifier(s). Unmapped secondary identifiers are retained: " + string.Join(", ", unresolved.Select(i => i.Qualifier + " " + i.Identifier)) + ".");
        }
        var items = new Dictionary<Guid, Item>();
        foreach (var id in selected.Distinct().Order())
        {
            await authorization.Require("ReadItem", id, ct);
            var item = locked
                ? await inventory.Items.FromSqlInterpolated($"SELECT * FROM inventory.items WHERE id = {id} FOR SHARE").AsNoTracking().SingleAsync(ct)
                : await inventory.Items.AsNoTracking().SingleAsync(i => i.Id == id, ct);
            items.Add(id, item); versions.Add(item.Version);
        }
        List<DraftOrderImportLine> lines = [];
        foreach (var (line, index) in order.Lines.Select((line, index) => (line, index)))
        {
            var item = items[selected[index]];
            var unit = item.StockingUnit switch { "M" => "MR", "L" => "LT", _ => item.StockingUnit };
            if (line.Unit != unit) throw Error("unit-of-measure-mismatch", $"Line {line.Number}: unit {line.Unit} does not match {item.Number}'s stocking unit {unit}. No conversions are supported.", new(null, null, LineNumber: line.Number));
            lines.Add(new(item.Id, item.Number, item.StockingUnit, line.Quantity, line.UnitPrice));
        }
        var evidence = maps.Select(m => new EdiReferenceEvidence("item-reference", m.Id, m.Version, m.Qualifier, m.ExternalIdentifier, m.ItemId, items[m.ItemId].Version)).ToList();
        foreach (var identifier in order.Lines.SelectMany(l => l.ProductIdentifiers).Where(i => i.Qualifier == "VP").Distinct())
            if (!byReference.ContainsKey((identifier.Qualifier, identifier.Identifier)) && direct.TryGetValue(identifier.Identifier, out var fallback))
            {
                var item = items[fallback.Id];
                evidence.Add(new("direct-vp", item.Id, item.Version, "VP", identifier.Identifier, item.Id, item.Version));
            }
        EdiResolvedAddress? ship = null, bill = null;
        foreach (var location in order.Locations.OrderBy(l => l.Role, StringComparer.Ordinal))
        {
            var code = location.Role == "ST" ? "unknown-ship-to-reference" : "unknown-bill-to-reference";
            var reference = new EdiReferenceContext(location.Qualifier, location.Identifier, location.Role);
            if (location.Qualifier.Length == 0 || location.Identifier.Length == 0)
                throw Error(code, "A ship-to/bill-to instruction needs a qualified external identifier mapped to an existing customer address; inline addresses are not invented.", reference);
            var map = await edi.LocationReferences.AsNoTracking().SingleOrDefaultAsync(x => x.PartnerId == partnerId
                && x.LocationRole == location.Role && x.Qualifier == location.Qualifier && x.ExternalIdentifier == location.Identifier, ct);
            if (map is null || !map.IsActive) throw Error(code, "Save an active exact location mapping to an existing address of the linked customer.", reference);
            versions.Add(map.Version);
            var addressId = (map.ShipToId ?? map.BillToId)!.Value;
            await authorization.Require("ReadCustomerAddresses", customerId, ct);
            await authorization.Require("ReadCustomerAddress", addressId, ct);
            EdiResolvedAddress resolved;
            if (location.Role == "ST")
            {
                var address = locked
                    ? await customers.ShipTos.FromSqlInterpolated($"SELECT * FROM customers.ship_tos WHERE id = {addressId} FOR SHARE").AsNoTracking().SingleAsync(ct)
                    : await customers.ShipTos.AsNoTracking().SingleAsync(x => x.Id == addressId, ct);
                if (map.CustomerId != customerId || address.CustomerId != customerId || !address.IsActive)
                    throw Error(code, "The mapped ship-to must be active and belong to the linked customer.", reference);
                resolved = new(address.Id, address.Code, address.Version, address.Address()); ship = resolved;
            }
            else
            {
                var address = locked
                    ? await customers.BillTos.FromSqlInterpolated($"SELECT * FROM customers.bill_tos WHERE id = {addressId} FOR SHARE").AsNoTracking().SingleAsync(ct)
                    : await customers.BillTos.AsNoTracking().SingleAsync(x => x.Id == addressId, ct);
                if (map.CustomerId != customerId || address.CustomerId != customerId || !address.IsActive)
                    throw Error(code, "The mapped bill-to must be active and belong to the linked customer.", reference);
                resolved = new(address.Id, address.Code, address.Version, address.Address()); bill = resolved;
            }
            versions.Add(resolved.Version);
            evidence.Add(new("location-reference", map.Id, map.Version, map.Qualifier, map.ExternalIdentifier, addressId, resolved.Version, map.LocationRole));
            ValidatePostal(location, resolved.Address, (message) => Error("conflicting-location-instructions", message, reference));
            if (location.Name.Length > 0 && location.Name != resolved.Address.Name)
                notices.Add($"{location.Role}: original party label '{location.Name}' is retained; the reviewed customer address name is '{resolved.Address.Name}'.");
        }
        return new(lines.AsReadOnly(), versions.AsReadOnly(), ship is null && bill is null ? null : new(ship, bill), notices.AsReadOnly(), evidence.AsReadOnly());
    }

    private static void ValidatePostal(Inbound850Location location, CustomerAddressData address, Func<string, Exception> error)
    {
        static string E(X12Segment s, int n) => s.Elements.ElementAtOrDefault(n - 1) ?? "";
        if (location.Segments.Any(s => s.Tag == "N2" && s.Elements.Any(e => e.Length > 0))
            || location.Segments.Count(s => s.Tag == "N3") > 1 || location.Segments.Count(s => s.Tag == "N4") > 1)
            throw error("Additional party/delivery instructions are retained but cannot be represented by this mapped address. Correct or explicitly clarify the partner instructions; nothing is discarded.");
        var street = location.Segments.SingleOrDefault(s => s.Tag == "N3");
        var city = location.Segments.SingleOrDefault(s => s.Tag == "N4");
        if (street is not null && (E(street, 1) != address.Line1 || E(street, 2) != (address.Line2 ?? "") || street.Elements.Skip(2).Any(e => e.Length > 0))
            || city is not null && (E(city, 1) != address.City || E(city, 2) != address.Region || E(city, 3) != address.PostalCode
                || (E(city, 4) != "" && E(city, 4) != address.CountryCode) || city.Elements.Skip(4).Any(e => e.Length > 0)))
            throw error("Supplied postal instructions differ from the mapped customer address. Review and correct master data or the partner agreement; the original source is never edited.");
    }
}
