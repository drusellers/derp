using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class EdiIntegrationProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("edi.purchase-preview", "Purchase-order X12 preview", ["purchasing.orders", "vendors.vendors", "inventory.items", "edi.partners"], "Test-only 850 preview; never production sending or acknowledgment.") { Owner = "DERP.EdiIntegration" },
    ]);
}
