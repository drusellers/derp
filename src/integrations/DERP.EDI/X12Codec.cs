using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace DERP.EDI;

/// <summary>Lossless element-level X12 text codec with envelope validation, not transaction implementation-guide validation.</summary>
public static class X12Codec
{
    private static readonly int[] IsaWidths = [2, 10, 2, 10, 2, 15, 2, 15, 6, 4, 1, 5, 9, 1, 1, 1];

    public static X12Document Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = text.TrimStart('\uFEFF', '\r', '\n');
        Require(text.Length >= 106 && text.StartsWith("ISA", StringComparison.Ordinal), "Expected a fixed-width ISA header.");
        Require(text.All(c => c is >= ' ' and <= '~' or '\r' or '\n'), "Only printable ASCII X12 text is supported.");
        var element = text[3];
        var offset = 3;
        foreach (var width in IsaWidths)
        {
            Require(text[offset] == element, "ISA elements must have their fixed X12 widths.");
            offset += width + 1;
        }
        var version = text.Substring(84, 5);
        Require(Digits(version) && string.CompareOrdinal(version, "00401") >= 0, "ISA12 must be a supported five-digit version (00401 or later).");
        var separators = new X12Separators
        {
            Element = element, Component = text[104], Segment = text[105],
            Repetition = string.CompareOrdinal(version, "00402") >= 0 ? text[82] : null
        };
        ValidateSeparators(separators);
        Require(text.TrimEnd('\r', '\n').EndsWith(separators.Segment), "The final segment terminator is missing.");
        var segments = new List<X12Segment>();
        var pieces = text.Split(separators.Segment);
        for (var i = 0; i < pieces.Length - 1; i++)
        {
            var piece = pieces[i].TrimStart('\r', '\n');
            Require(piece.Length > 0 && !piece.Contains('\r') && !piece.Contains('\n'), "Empty segment or line break inside a segment.");
            var fields = piece.Split(separators.Element);
            Require(fields[0].Length is >= 2 and <= 3 && fields[0].All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9'),
                "Invalid segment identifier.");
            Require(fields[0] is not ("BIN" or "BDS"), "Binary segments are not supported by the text codec.");
            segments.Add(new(fields[0], fields.Skip(1).ToList()));
        }
        Require(pieces[^1].All(c => c is '\r' or '\n'), "Unexpected content after the final segment.");
        ValidateEnvelope(segments);
        return new() { Separators = separators, Segments = segments };
    }

    public static string Write(X12Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Require(document.Separators is not null && document.Segments is not null, "Separators and segments are required.");
        var separators = document.Separators;
        ValidateSeparators(separators);
        var result = new StringBuilder();
        foreach (var segment in document.Segments)
        {
            Require(segment is not null && segment.Tag is not null && segment.Elements is not null, "Each segment needs a tag and elements.");
            Require(!segment.Tag.Contains(separators.Element) && !segment.Tag.Contains(separators.Segment), "Segment tag contains a delimiter.");
            result.Append(segment.Tag);
            foreach (var value in segment.Elements)
            {
                Require(value is not null && !value.Contains(separators.Element) && !value.Contains(separators.Segment),
                    "Element values cannot contain element or segment delimiters; X12 has no escaping.");
                result.Append(separators.Element).Append(value);
            }
            result.Append(separators.Segment);
        }
        var text = result.ToString();
        var parsed = Read(text); // Never emit a malformed envelope or inconsistent ISA separators.
        Require(parsed.Separators == separators, "Configured separators do not match ISA11/ISA16 and the interchange version.");
        return text;
    }

    private static void ValidateEnvelope(List<X12Segment> segments)
    {
        Require(segments.Count >= 6 && segments[0].Tag == "ISA" && segments[^1].Tag == "IEA",
            "Expected one complete ISA/IEA interchange containing a group and transaction.");
        var isa = segments[0];
        Require(isa.Elements.Count == 16, "ISA requires 16 elements.");
        Require(Digits(E(isa, 13)) && E(isa, 13).Length == 9, "ISA13 must be a nine-digit control number.");
        Require(E(isa, 14) is "0" or "1" && E(isa, 15) is "T" or "P" or "I", "Invalid ISA acknowledgment request or usage indicator.");
        X12Segment? group = null;
        X12Segment? transaction = null;
        var transactionStart = 0;
        var groupCount = 0;
        var transactionCount = 0;
        for (var i = 1; i < segments.Count - 1; i++)
        {
            var segment = segments[i];
            switch (segment.Tag)
            {
                case "ISA":
                case "IEA":
                    throw new X12Exception("Only one interchange is supported per document.");
                case "GS":
                    Require(group is null && transaction is null && segment.Elements.Count == 8, "Unexpected GS or invalid GS element count.");
                    Require(E(segment, 6).Length is >= 1 and <= 9 && Digits(E(segment, 6)), "GS06 must be a 1–9 digit control number.");
                    group = segment;
                    transactionCount = 0;
                    break;
                case "ST":
                    Require(group is not null && transaction is null && segment.Elements.Count is 2 or 3, "Unexpected ST or invalid ST element count.");
                    Require(E(segment, 1).Length == 3 && Digits(E(segment, 1)), "ST01 must be a three-digit transaction set identifier.");
                    Require(E(segment, 2).Length is >= 4 and <= 9, "ST02 must be a 4–9 character control number.");
                    transaction = segment;
                    transactionStart = i;
                    break;
                case "SE":
                    Require(transaction is not null && segment.Elements.Count == 2, "Unexpected SE or invalid SE element count.");
                    Require(Count(E(segment, 1)) == i - transactionStart + 1, "SE01 does not match the transaction segment count.");
                    Require(E(segment, 2) == E(transaction!, 2), "ST02/SE02 control numbers do not match.");
                    transaction = null;
                    transactionCount++;
                    break;
                case "GE":
                    Require(group is not null && transaction is null && segment.Elements.Count == 2 && transactionCount > 0, "Unexpected GE or incomplete group.");
                    Require(Count(E(segment, 1)) == transactionCount, "GE01 does not match the transaction count.");
                    Require(E(segment, 2) == E(group!, 6), "GS06/GE02 control numbers do not match.");
                    group = null;
                    groupCount++;
                    break;
                default:
                    Require(transaction is not null, $"Segment {segment.Tag} is outside an ST/SE transaction.");
                    break;
            }
        }
        Require(group is null && transaction is null && groupCount > 0, "An envelope was not closed.");
        var iea = segments[^1];
        Require(iea.Elements.Count == 2 && Count(E(iea, 1)) == groupCount, "IEA01 does not match the group count.");
        Require(E(iea, 2) == E(isa, 13), "ISA13/IEA02 control numbers do not match.");
    }

    private static string E(X12Segment segment, int number) => segment.Elements[number - 1];
    private static int Count(string value)
    {
        Require(Digits(value) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _), "Invalid envelope count.");
        return int.Parse(value, CultureInfo.InvariantCulture);
    }
    private static bool Digits(string value) => value.Length > 0 && value.All(c => c is >= '0' and <= '9');
    private static void ValidateSeparators(X12Separators separators)
    {
        var values = new List<char> { separators.Element, separators.Component, separators.Segment };
        if (separators.Repetition is { } repetition) values.Add(repetition);
        Require(values.All(c => c is >= '!' and <= '~' && !char.IsLetterOrDigit(c)) &&
            values.Distinct().Count() == values.Count, "Separators must be distinct printable ASCII punctuation.");
    }
    internal static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new X12Exception(message);
    }
}
