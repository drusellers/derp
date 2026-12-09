using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class PaymentTermsPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.PaymentTerms.PaymentTermOperations), "fms.payment-terms.payment-term-operations.list", "List",
            "List through DERP.PaymentTerms.PaymentTermOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.PaymentTerms.PaymentTermOperations.List),
            [typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.PaymentTerms.PaymentTermOperations), "fms.payment-terms.payment-term-operations.create", "Create",
            "Create through DERP.PaymentTerms.PaymentTermOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.PaymentTerms.PaymentTermOperations.Create),
            [typeof(global::DERP.PaymentTerms.DefinePaymentTerm), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("fms.payment-terms.permissions.create-payment-term", "Resource authorization operation CreatePaymentTerm; evaluated by the owning service.", "CreatePaymentTerm"),
        new("fms.payment-terms.permissions.read-payment-terms", "Resource authorization operation ReadPaymentTerms; evaluated by the owning service.", "ReadPaymentTerms"),
    ]);
}
