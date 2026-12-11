using DERP.Data;
using System.Text.Json.Serialization;

namespace DERP.EdiIntegration;

public sealed class PartnerItemReference : Entity<Guid>
{
    public Guid PartnerId { get; internal set; }
    public string Qualifier { get; internal set; } = "";
    public string ExternalIdentifier { get; internal set; } = "";
    public Guid ItemId { get; internal set; }
    public bool IsActive { get; internal set; }
}

public sealed class PartnerLocationReference : Entity<Guid>
{
    public Guid PartnerId { get; internal set; }
    public Guid CustomerId { get; internal set; }
    public string LocationRole { get; internal set; } = "";
    public string Qualifier { get; internal set; } = "";
    public string ExternalIdentifier { get; internal set; } = "";
    public Guid? ShipToId { get; internal set; }
    public Guid? BillToId { get; internal set; }
    public bool IsActive { get; internal set; }
}

public sealed record SavePartnerItemReference(Guid Id, Guid PartnerId, string Qualifier, string ExternalIdentifier,
    Guid ItemId, [property: JsonRequired] bool IsActive, [property: JsonRequired] Guid ExpectedVersion);
public sealed record SavePartnerLocationReference(Guid Id, Guid PartnerId, string LocationRole, string Qualifier,
    string ExternalIdentifier, Guid AddressId, [property: JsonRequired] bool IsActive, [property: JsonRequired] Guid ExpectedVersion);
