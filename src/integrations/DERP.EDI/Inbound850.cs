using System.Globalization;

namespace DERP.EDI;

public sealed record X12ProductIdentifier(string Qualifier, string Identifier);
public sealed record Inbound850Line(string Number, string SellerItemNumber, decimal Quantity, string Unit, decimal UnitPrice)
{
    public IReadOnlyList<X12ProductIdentifier> ProductIdentifiers { get; init; } = [];
}
public sealed record Inbound850Location(string Role, string Name, string Qualifier, string Identifier,
    IReadOnlyList<X12Segment> Segments);
public sealed record Inbound850Order(string PurchaseOrderNumber, DateOnly Date, IReadOnlyList<Inbound850Line> Lines,
    IReadOnlyList<string> Notices)
{
    public IReadOnlyList<Inbound850Location> Locations { get; init; } = [];
}

/// <summary>A deliberately bounded original, stand-alone 005010 PO. Not implementation-guide certification.</summary>
public static class Inbound850
{
    public static Inbound850Order Read(X12Document document)
    {
        _ = X12Codec.Write(document);
        var segments = document.Segments;
        static string E(X12Segment s, int n) => s.Elements.ElementAtOrDefault(n - 1) ?? "";
        void Require(bool condition, string message)
        { if (!condition) throw new X12Exception(message); }
        Require(segments.Count(s => s.Tag == "GS") == 1 && segments.Count(s => s.Tag == "ST") == 1,
            "Upload exactly one group containing one 850 purchase order.");
        var gs = segments.Single(s => s.Tag == "GS");
        var st = segments.Single(s => s.Tag == "ST");
        Require(E(segments[0], 12) == "00501" && E(gs, 8) == "005010" && E(gs, 1) == "PO"
            && E(gs, 7) == "X" && E(st, 1) == "850" && (E(st, 3) is "" or "005010"),
            "Sales-order import supports only X12 005010 purchase orders (850 / PO).");
        // These segments carry informational data, not executable pricing/delivery policy.
        var supported = new HashSet<string>(["ISA", "GS", "ST", "BEG", "REF", "PER", "N1", "N2", "N3", "N4",
            "PO1", "PID", "CTT", "SE", "GE", "IEA"], StringComparer.Ordinal);
        var unsupported = segments.Where(s => !supported.Contains(s.Tag)).Select(s => s.Tag).Distinct().ToArray();
        Require(unsupported.Length == 0, "Not imported yet: " + string.Join(", ", unsupported)
            + ". Use the generic viewer; no order was created.");
        Require(segments.Count(s => s.Tag == "BEG") == 1, "Exactly one BEG header is required.");
        var beg = segments.Single(s => s.Tag == "BEG");
        Require(segments.IndexOf(beg) == segments.IndexOf(st) + 1, "BEG must follow ST.");
        Require(E(beg, 1) == "00" && E(beg, 2) == "SA" && E(beg, 4) == ""
            && beg.Elements.Skip(5).All(string.IsNullOrEmpty), "Only original (00), stand-alone (SA) orders without release/extra BEG terms are supported.");
        var po = E(beg, 3);
        Require(po.Length is >= 1 and <= 22 && po == po.Trim(), "BEG03 requires a trimmed PO number of 1–22 characters.");
        Require(DateOnly.TryParseExact(E(beg, 5), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date != default, "BEG05 requires a valid YYYYMMDD order date.");
        List<Inbound850Line> lines = [];
        foreach (var s in segments.Where(s => s.Tag == "PO1"))
        {
            Require(segments.IndexOf(s) > segments.IndexOf(beg)
                && !segments.Take(segments.IndexOf(s)).Any(x => x.Tag == "CTT"), "PO1 must follow BEG and precede CTT.");
            var number = E(s, 1);
            Require(number.Length is >= 1 and <= 20 && !lines.Any(l => l.Number == number), "PO1 line identifiers must be present and unique.");
            Require(E(s, 5) == "", $"Line {number}: price basis is not supported; supply a per-stocking-unit price.");
            decimal Number(int n, bool positive)
            {
                var value = E(s, n);
                Require(value.Length > 0 && value.All(c => char.IsAsciiDigit(c) || c == '.')
                    && decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _),
                    $"Line {number}: PO1{n:00} must be an explicit unsigned decimal.");
                var parsed = decimal.Parse(value, CultureInfo.InvariantCulture);
                Require((positive ? parsed > 0 : parsed >= 0) && parsed <= 999999999999999.9999m
                    && decimal.Round(parsed, 4) == parsed, $"Line {number}: value must fit numeric(19,4) without rounding.");
                return parsed;
            }
            var quantity = Number(2, true);
            var price = Number(4, false);
            Require(s.Elements.Count <= 25, $"Line {number}: too many PO1 elements.");
            List<X12ProductIdentifier> identifiers = [];
            for (var n = 6; n <= s.Elements.Count; n += 2)
            {
                var qualifier = E(s, n); var id = E(s, n + 1);
                Require((qualifier == "" && id == "") || (qualifier != "" && id != ""), $"Line {number}: incomplete product identifier pair.");
                if (qualifier != "")
                {
                    Require(qualifier.Length == 2 && id.Length <= 48, $"Line {number}: product identifiers require a two-character qualifier and at most 48 characters.");
                    identifiers.Add(new(qualifier, id));
                }
            }
            Require(identifiers.Count > 0, $"Line {number}: provide at least one product identifier.");
            Require(E(s, 3).Length == 2, $"Line {number}: provide a stocking-unit code.");
            // Compatibility display field only. Integration resolves ALL supplied identifier pairs.
            lines.Add(new(number, identifiers.FirstOrDefault(i => i.Qualifier == "VP")?.Identifier ?? "", quantity, E(s, 3), price)
                { ProductIdentifiers = identifiers.AsReadOnly() });
        }
        Require(lines.Count is >= 1 and <= 200, "Supply 1–200 PO1 lines.");
        Require(segments.Count(s => s.Tag == "CTT") <= 1, "Only one CTT summary is supported.");
        if (segments.SingleOrDefault(s => s.Tag == "CTT") is { } ctt)
            Require(E(ctt, 1) == lines.Count.ToString(CultureInfo.InvariantCulture) && ctt.Elements.Skip(1).All(string.IsNullOrEmpty),
                "CTT must contain the matching line count only.");
        List<Inbound850Location> locations = [];
        for (var i = 0; i < segments.Count; i++)
        {
            var party = segments[i];
            if (party.Tag != "N1" || E(party, 1) is not ("ST" or "BT")) continue;
            Require(!locations.Any(l => l.Role == E(party, 1)) && i < segments.FindIndex(s => s.Tag == "PO1"),
                "Only one header ship-to and one header bill-to are supported; line-level destinations are not supported.");
            Require(party.Elements.Skip(4).All(string.IsNullOrEmpty) && E(party, 3).Length <= 2 && E(party, 4).Length <= 80,
                "Additional ship-to/bill-to relationship terms or oversized identifiers are not supported.");
            var details = segments.Skip(i + 1).TakeWhile(s => s.Tag is "N2" or "N3" or "N4").ToArray();
            locations.Add(new(E(party, 1), E(party, 2), E(party, 3), E(party, 4), details));
        }
        var notices = new List<string> { "Addresses, contacts, references and descriptions remain retained in the original. Qualified ship-to/bill-to identifiers must resolve to existing customer addresses; conflicting postal instructions block import. Contacts and other references/descriptions are view-only. No delivery dates, tax, freight or payment terms are inferred." };
        return new(po, date, lines, notices) { Locations = locations.AsReadOnly() };
    }
}
