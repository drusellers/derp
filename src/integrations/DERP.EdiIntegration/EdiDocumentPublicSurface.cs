using DERP.Abstractions.Modules;
using DERP.EdiIntegration;

namespace DERP.ModuleDeclarations;

internal static class EdiDocumentPublicSurface
{
    internal static IReadOnlyList<ModuleOperationDefinition> Operations { get; } =
    [
        Operation("receive", nameof(EdiDocumentOperations.Receive), ModuleOperationKind.Command,
            [typeof(byte[]), typeof(string), typeof(string), typeof(CancellationToken)]),
        Operation("inspect", nameof(EdiDocumentOperations.Inspect), ModuleOperationKind.Command,
            [typeof(Guid), typeof(CancellationToken)]),
        Operation("list", nameof(EdiDocumentOperations.List), ModuleOperationKind.Query,
            [typeof(string), typeof(int), typeof(CancellationToken)]),
        Operation("get", nameof(EdiDocumentOperations.Get), ModuleOperationKind.Query,
            [typeof(Guid), typeof(CancellationToken)]),
        Operation("for-sales-order", nameof(EdiDocumentOperations.ForSalesOrder), ModuleOperationKind.Query,
            [typeof(Guid), typeof(CancellationToken)]),
        Operation("get-transaction", nameof(EdiDocumentOperations.GetTransaction), ModuleOperationKind.Query,
            [typeof(Guid), typeof(CancellationToken)])
    ];

    private static ModuleOperationDefinition Operation(string key, string method, ModuleOperationKind kind, Type[] parameters) =>
        ModuleOperation.ForMethod(typeof(EdiDocumentOperations), "edi-integration.documents." + key, method,
            "Authorized company-scoped EDI receipt/inspection; does not create sales orders.", kind, method, parameters);
}
