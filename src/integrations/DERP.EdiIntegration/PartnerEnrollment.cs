using DERP.Data;
using DERP.EDI;

namespace DERP.EdiIntegration;

/// <summary>Company-database enrollment. The portable codec profile has no ERP references.</summary>
public sealed class PartnerEnrollment : Entity<Guid>
{
    private PartnerEnrollment() { }
    internal PartnerEnrollment(TradingPartner profile, Guid? vendorId, bool active)
    {
        Id = profile.Id;
        Update(profile, vendorId, active);
    }

    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Role { get; private set; } = "Unlinked";
    public Guid? VendorId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public bool IsActive { get; private set; }
    public PartnerAgreement Agreement { get; private set; } = new();
    public string? LegacyFingerprint { get; private set; }
    public DateTimeOffset? LegacyUpdatedAt { get; private set; }
    public string? LegacyUpdatedBy { get; private set; }

    public TradingPartner Profile() => new()
    {
        Id = Id, Code = Code, Name = Name,
        Local = new() { Qualifier = Agreement.LocalQualifier, InterchangeId = Agreement.LocalInterchangeId, ApplicationId = Agreement.LocalApplicationId },
        Remote = new() { Qualifier = Agreement.RemoteQualifier, InterchangeId = Agreement.RemoteInterchangeId, ApplicationId = Agreement.RemoteApplicationId },
        InterchangeVersion = Agreement.InterchangeVersion, GroupVersion = Agreement.GroupVersion,
        UsageIndicator = Agreement.UsageIndicator, TransactionSets = Agreement.TransactionSets.ToList()
    };

    internal void Update(TradingPartner profile, Guid? vendorId, bool active)
    {
        profile.Validate();
        if (profile.Id != Id || profile.Code != profile.Code.Trim() || profile.Name != profile.Name.Trim()
            || profile.Code.Length > 50 || profile.Name.Length > 200 || profile.GroupVersion.Length > 30
            || profile.Code.Any(char.IsControl) || profile.Name.Any(char.IsControl)
            || profile.TransactionSets.Count > 100)
            throw new ArgumentException("Use a trimmed code (up to 50), name (up to 200), group version (up to 30), and at most 100 transaction sets.");
        if (CustomerId is not null && vendorId is not null)
            throw new ArgumentException("A linked business relationship cannot be reassigned.");
        if (VendorId is { } existing && existing != vendorId)
            throw new ArgumentException("A linked vendor cannot be reassigned.");
        if (vendorId == Guid.Empty) throw new ArgumentException("Choose a vendor.");
        Code = profile.Code.ToUpperInvariant(); Name = profile.Name;
        VendorId = vendorId; Role = vendorId is null ? "Unlinked" : "Vendor"; IsActive = active;
        Agreement = PartnerAgreement.From(profile);
        Version = Guid.NewGuid(); // Agreement-only edits must fence the owning row too.
        // Once edited, a legacy row is no longer eligible for repeat-import skipping.
        LegacyFingerprint = null;
    }

    internal void UpdateCustomer(TradingPartner profile, Guid customerId, bool active)
    {
        if (VendorId is not null || (CustomerId is { } existing && existing != customerId))
            throw new ArgumentException("A linked business relationship cannot be reassigned.");
        if (customerId == Guid.Empty) throw new ArgumentException("Choose a customer.");
        Update(profile, null, active);
        CustomerId = customerId;
        Role = "Customer";
    }

    internal void StampLegacy(string fingerprint, DateTimeOffset at, string by)
    { LegacyFingerprint = fingerprint; LegacyUpdatedAt = at; LegacyUpdatedBy = by; }
}

public sealed class PartnerAgreement
{
    public string LocalQualifier { get; set; } = "";
    public string LocalInterchangeId { get; set; } = "";
    public string LocalApplicationId { get; set; } = "";
    public string RemoteQualifier { get; set; } = "";
    public string RemoteInterchangeId { get; set; } = "";
    public string RemoteApplicationId { get; set; } = "";
    public string InterchangeVersion { get; set; } = "";
    public string GroupVersion { get; set; } = "";
    public string UsageIndicator { get; set; } = "T";
    public string[] TransactionSets { get; set; } = [];

    internal static PartnerAgreement From(TradingPartner p) => new()
    {
        LocalQualifier = p.Local.Qualifier, LocalInterchangeId = p.Local.InterchangeId, LocalApplicationId = p.Local.ApplicationId,
        RemoteQualifier = p.Remote.Qualifier, RemoteInterchangeId = p.Remote.InterchangeId, RemoteApplicationId = p.Remote.ApplicationId,
        InterchangeVersion = p.InterchangeVersion, GroupVersion = p.GroupVersion, UsageIndicator = p.UsageIndicator,
        TransactionSets = p.TransactionSets.Distinct(StringComparer.Ordinal).ToArray()
    };
}
