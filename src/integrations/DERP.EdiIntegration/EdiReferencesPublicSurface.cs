using DERP.Abstractions.Modules;
using DERP.EdiIntegration;

namespace DERP.ModuleDeclarations;

internal static class EdiReferencesPublicSurface
{
    internal static IReadOnlyList<ModuleOperationDefinition> Operations { get; } =
    [
        Reference("items", nameof(PartnerReferenceOperations.Items), ModuleOperationKind.Query, [typeof(Guid), typeof(CancellationToken)]),
        Reference("locations", nameof(PartnerReferenceOperations.Locations), ModuleOperationKind.Query, [typeof(Guid), typeof(CancellationToken)]),
        Reference("get-item", nameof(PartnerReferenceOperations.GetItem), ModuleOperationKind.Query, [typeof(Guid), typeof(Guid), typeof(CancellationToken)]),
        Reference("get-location", nameof(PartnerReferenceOperations.GetLocation), ModuleOperationKind.Query, [typeof(Guid), typeof(Guid), typeof(CancellationToken)]),
        Reference("save-item", nameof(PartnerReferenceOperations.SaveItem), ModuleOperationKind.Command, [typeof(SavePartnerItemReference), typeof(CancellationToken)]),
        Reference("save-location", nameof(PartnerReferenceOperations.SaveLocation), ModuleOperationKind.Command, [typeof(SavePartnerLocationReference), typeof(CancellationToken)]),
        Workspace("metrics", nameof(EdiWorkspaceOperations.Metrics)),
        Workspace("attention", nameof(EdiWorkspaceOperations.Attention)),
        Workspace("recent", nameof(EdiWorkspaceOperations.Recent)),
        ModuleOperation.ForMethod(typeof(EdiProcessingOperations), "edi-integration.transactions.resolve-partner", "Resolve trading partner",
            "Explicit authorized selection validates the complete agreement and retains resolution evidence. Never guesses or changes the original payload.", ModuleOperationKind.Command,
            nameof(EdiProcessingOperations.ResolvePartner), [typeof(Guid), typeof(Guid), typeof(bool), typeof(CancellationToken)])
    ];
    private static ModuleOperationDefinition Reference(string id, string method, ModuleOperationKind kind, Type[] parameters) =>
        ModuleOperation.ForMethod(typeof(PartnerReferenceOperations), "edi-integration.references." + id, method,
            "Exact partner-owned references; authorization, customer ownership, versioning, retention and processing review fences apply.", kind, method, parameters);
    private static ModuleOperationDefinition Workspace(string id, string method) =>
        ModuleOperation.ForMethod(typeof(EdiWorkspaceOperations), "edi-integration.workspace." + id, method,
            "Authorized committed-data inquiry; no synthetic activity, processing or approval.", ModuleOperationKind.Query, method, [typeof(CancellationToken)]);
}
