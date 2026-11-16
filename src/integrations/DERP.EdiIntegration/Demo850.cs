using System.Globalization;
using DERP.EDI;

namespace DERP.EdiIntegration;

public sealed record Demo850Line(int Number, decimal Quantity, decimal UnitCost, string StockingUnit, string? VendorItemNumber);

/// <summary>Limited outbound 005010 demo, not a partner implementation guide or typed inbound parser.</summary>
public static class Demo850
{
    public static string? Blocker(TradingPartner profile, bool active)
    {
        if (!active) return "Activate the saved partner profile before previewing.";
        if (!profile.TransactionSets.Contains("850", StringComparer.Ordinal)) return "Enable transaction set 850 on the partner profile.";
        if (profile.InterchangeVersion != "00501" || profile.GroupVersion != "005010")
            return "This demo preview supports only ISA 00501 / GS 005010. Keep the real agreement intact; other versions are not implemented.";
        return null;
    }

    public static string Build(TradingPartner profile, bool active, string orderNumber, DateOnly date,
        IReadOnlyList<Demo850Line> lines, DateTimeOffset at)
    {
        profile.Validate();
        if (Blocker(profile, active) is { } blocker) throw new ArgumentException(blocker);
        if (lines.Count == 0) throw new ArgumentException("Add at least one purchase order line before previewing.");
        if (lines.Select(l => l.Number).Distinct().Count() != lines.Count) throw new ArgumentException("Order line numbers must be unique.");
        static string Scalar(string text, string label, int max, int min = 1)
        {
            if (text.Length < min || text.Length > max || text.Any(c => c is < ' ' or > '~' or '*' or ':' or '~' or '^'))
                throw new ArgumentException($"{label} must fit {min}–{max} printable ASCII characters without X12 delimiters (* : ~ ^).");
            return text;
        }
        static string Number(decimal n, string label, int max)
        {
            var value = n.ToString("0.####", CultureInfo.InvariantCulture);
            return Scalar(value, label, max);
        }
        foreach (var party in new[] { profile.Local, profile.Remote })
        {
            Scalar(party.Qualifier, "ISA qualifier", 2, 2);
            Scalar(party.InterchangeId, "ISA identifier", 15);
            Scalar(party.ApplicationId, "GS identifier", 15, 2);
        }
        var utc = at.UtcDateTime;
        List<X12Segment> segments = [];
        void Add(string tag, params string[] elements) => segments.Add(new(tag, elements.ToList()));
        Add("ISA", "00", new string(' ', 10), "00", new string(' ', 10), profile.Local.Qualifier,
            profile.Local.InterchangeId.PadRight(15), profile.Remote.Qualifier, profile.Remote.InterchangeId.PadRight(15),
            utc.ToString("yyMMdd", CultureInfo.InvariantCulture), utc.ToString("HHmm", CultureInfo.InvariantCulture),
            "^", "00501", "000000001", "0", "T", ":");
        Add("GS", "PO", profile.Local.ApplicationId, profile.Remote.ApplicationId, utc.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            utc.ToString("HHmm", CultureInfo.InvariantCulture), "1", "X", "005010");
        Add("ST", "850", "0001");
        Add("BEG", "00", "SA", Scalar(orderNumber, "PO number", 22), "", date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        foreach (var line in lines.OrderBy(l => l.Number))
        {
            if (line.Number < 1 || line.Quantity <= 0 || line.UnitCost < 0
                || decimal.Round(line.Quantity, 4) != line.Quantity || decimal.Round(line.UnitCost, 4) != line.UnitCost)
                throw new ArgumentException($"Line {line.Number} requires a positive quantity and nonnegative cost with at most four decimal places.");
            var unit = line.StockingUnit switch
            {
                "EA" => "EA", "BX" => "BX", "CA" => "CA", "PK" => "PK", "PR" => "PR", "DZ" => "DZ",
                "LB" => "LB", "KG" => "KG", "FT" => "FT", "IN" => "IN", "M" => "MR", "L" => "LT",
                _ => throw new ArgumentException($"Line {line.Number}: stocking unit '{line.StockingUnit}' has no supported demo X12 mapping.")
            };
            var fields = new List<string> { Scalar(line.Number.ToString(CultureInfo.InvariantCulture), "Line number", 20),
                Number(line.Quantity, $"Line {line.Number} quantity", 15), unit, Number(line.UnitCost, $"Line {line.Number} cost", 17) };
            if (line.VendorItemNumber is not null)
                fields.AddRange(["", "VP", Scalar(line.VendorItemNumber, $"Line {line.Number} vendor item number", 48)]);
            Add("PO1", fields.ToArray());
        }
        Add("CTT", Scalar(lines.Count.ToString(CultureInfo.InvariantCulture), "Line count", 6));
        Add("SE", (segments.Count - 1).ToString(CultureInfo.InvariantCulture), "0001"); // ST through SE, inclusive
        Add("GE", "1", "1");
        Add("IEA", "1", "000000001");
        var document = new X12Document { Segments = segments };
        var output = X12Codec.Write(document);
        (profile with { UsageIndicator = "T" }).Validate(X12Codec.Read(output), EdiDirection.Outbound);
        return output;
    }
}
