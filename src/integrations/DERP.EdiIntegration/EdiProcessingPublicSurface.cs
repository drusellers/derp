using DERP.Abstractions.Modules;
using DERP.EdiIntegration;
using DERP.OrderToCash;

namespace DERP.ModuleDeclarations;

internal static class EdiProcessingPublicSurface
{
    internal static IReadOnlyList<ModuleOperationDefinition> Operations { get; } =
    [
        ModuleOperation.ForMethod(typeof(EdiProcessingOperations), "edi-integration.transactions.preview", "Preview inbound transaction",
            "Persist a source-bound, actor-bound, expiring review. Does not create a Sales order.", ModuleOperationKind.Command,
            nameof(EdiProcessingOperations.Preview), [typeof(Guid), typeof(CancellationToken)]),
        ModuleOperation.ForMethod(typeof(EdiProcessingOperations), "edi-integration.transactions.process", "Process reviewed transaction",
            "Explicit confirmation creates or associates a draft through Sales; completion and linkage are atomic.", ModuleOperationKind.Command,
            nameof(EdiProcessingOperations.Process), [typeof(SalesAccounting), typeof(Guid), typeof(EdiProcessingApproval), typeof(CancellationToken)]),
        ModuleOperation.ForMethod(typeof(EdiProcessingOperations), "edi-integration.transactions.retry", "Retry reviewed transaction",
            "Requires a fresh authorized preview and explicit confirmation; never schedules an automatic retry.", ModuleOperationKind.Command,
            nameof(EdiProcessingOperations.Retry), [typeof(SalesAccounting), typeof(Guid), typeof(EdiProcessingApproval), typeof(CancellationToken)])
    ];
}
