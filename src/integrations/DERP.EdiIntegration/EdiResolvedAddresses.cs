using DERP.Customers;
using DERP.OrderToCash;

namespace DERP.EdiIntegration;

public sealed record EdiReferenceEvidence(string Kind, Guid Id, Guid Version, string Qualifier, string ExternalIdentifier,
    Guid TargetId, Guid TargetVersion, string? LocationRole = null);

public sealed record EdiResolvedAddress(Guid Id, string Code, Guid Version, CustomerAddressData Address);
public sealed record EdiResolvedAddresses(EdiResolvedAddress? ShipTo, EdiResolvedAddress? BillTo)
{
    public DraftOrderImportAddresses ToImport() => new(ShipTo?.Id, BillTo?.Id, ShipTo?.Version, BillTo?.Version);
}
