namespace DERP.EDI;

public enum EdiDirection { Inbound, Outbound }

/// <summary>File-serializable partner profile. Local/remote identifiers reverse for inbound envelopes. No transport credentials.</summary>
public sealed record TradingPartner
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public X12Party Local { get; init; } = new();
    public X12Party Remote { get; init; } = new();
    public string InterchangeVersion { get; init; } = "00501";
    public string GroupVersion { get; init; } = "005010";
    public string UsageIndicator { get; init; } = "T";
    public List<string> TransactionSets { get; init; } = [];

    public void Validate(X12Document document, EdiDirection direction)
    {
        Validate();
        // Also validates documents created in code, not only parsed input.
        X12Codec.Write(document);
        var sender = direction == EdiDirection.Inbound ? Remote : Local;
        var receiver = direction == EdiDirection.Inbound ? Local : Remote;
        var isa = document.Segments[0].Elements;
        X12Codec.Require(isa[4] == sender.Qualifier && isa[5].TrimEnd(' ') == sender.InterchangeId &&
            isa[6] == receiver.Qualifier && isa[7].TrimEnd(' ') == receiver.InterchangeId,
            $"Interchange identifiers do not match partner '{Code}' ({direction}).");
        X12Codec.Require(isa[11] == InterchangeVersion && isa[14] == UsageIndicator, "Interchange version or usage does not match the partner profile.");
        foreach (var segment in document.Segments)
        {
            if (segment.Tag == "GS")
                X12Codec.Require(segment.Elements[1] == sender.ApplicationId && segment.Elements[2] == receiver.ApplicationId &&
                    segment.Elements[7] == GroupVersion, "Group identifiers or version do not match the partner profile.");
            if (segment.Tag == "ST")
                X12Codec.Require(TransactionSets.Contains(segment.Elements[0], StringComparer.Ordinal), "Transaction set is not enabled for this partner.");
        }
    }

    public void Validate()
    {
        X12Codec.Require(Id != Guid.Empty && !string.IsNullOrWhiteSpace(Code) && !string.IsNullOrWhiteSpace(Name), "Partner requires a stable UUID, code and name.");
        X12Codec.Require(Local is not null && Remote is not null, "Partner requires local and remote parties.");
        foreach (var party in new[] { Local, Remote })
        {
            X12Codec.Require(party.Qualifier is { Length: 2 } && Text(party.Qualifier) &&
                party.InterchangeId is { Length: >= 1 and <= 15 } && Text(party.InterchangeId) &&
                party.ApplicationId is { Length: >= 2 and <= 15 } && Text(party.ApplicationId),
                "Partner qualifiers must be 2 characters, interchange IDs 1–15 and application IDs 2–15 printable non-space ASCII characters.");
        }
        X12Codec.Require(InterchangeVersion is { Length: 5 } && InterchangeVersion.All(char.IsAsciiDigit) &&
            string.CompareOrdinal(InterchangeVersion, "00401") >= 0 && !string.IsNullOrWhiteSpace(GroupVersion),
            "Partner requires an interchange version of 00401 or later and a group version.");
        X12Codec.Require(UsageIndicator is "T" or "P" or "I", "Partner usage indicator must be T, P or I.");
        X12Codec.Require(TransactionSets is { Count: > 0 } && TransactionSets.All(t => t is { Length: 3 } && t.All(char.IsAsciiDigit)),
            "Partner must enable at least one three-digit transaction set.");
    }

    private static bool Text(string value) => value.All(c => c is >= '!' and <= '~');
}

public sealed record X12Party
{
    public string Qualifier { get; init; } = "ZZ";
    public string InterchangeId { get; init; } = "";
    public string ApplicationId { get; init; } = "";
}
