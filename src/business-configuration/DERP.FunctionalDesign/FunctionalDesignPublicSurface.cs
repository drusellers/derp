using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class FunctionalDesignPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.list", "List",
            "List through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.List),
            [typeof(global::System.Int32), typeof(global::System.Int32), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.draft-work", "Draft Work",
            "Draft Work through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.DraftWork),
            [typeof(global::System.Int32), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.detail", "Detail",
            "Detail through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Detail),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.receipt", "Receipt",
            "Receipt through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Receipt),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.export", "Export",
            "Export through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Export),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.create", "Create",
            "Create through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Create),
            [typeof(global::DERP.FunctionalDesign.CreateDesign), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.save-answers", "Save Answers",
            "Save Answers through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.SaveAnswers),
            [typeof(global::System.Guid), typeof(global::DERP.FunctionalDesign.SaveDesignAnswers), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.import", "Import",
            "Import through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Import),
            [typeof(global::System.Guid), typeof(global::DERP.FunctionalDesign.ImportDesignAnswers), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.preview", "Preview",
            "Preview through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Preview),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.FunctionalDesign.FunctionalDesignOperations), "functional-design.functional-design-operations.apply", "Apply",
            "Apply through DERP.FunctionalDesign.FunctionalDesignOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.FunctionalDesign.FunctionalDesignOperations.Apply),
            [typeof(global::System.Guid), typeof(global::DERP.FunctionalDesign.ApplyDesign), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("functional-design.permissions.answer-functional-design", "Resource authorization operation AnswerFunctionalDesign; evaluated by the owning service.", "AnswerFunctionalDesign"),
        new("functional-design.permissions.apply-functional-design", "Resource authorization operation ApplyFunctionalDesign; evaluated by the owning service.", "ApplyFunctionalDesign"),
        new("functional-design.permissions.create-functional-design", "Resource authorization operation CreateFunctionalDesign; evaluated by the owning service.", "CreateFunctionalDesign"),
        new("functional-design.permissions.list-functional-designs", "Resource authorization operation ListFunctionalDesigns; evaluated by the owning service.", "ListFunctionalDesigns"),
        new("functional-design.permissions.read-account", "Resource authorization operation ReadAccount; evaluated by the owning service.", "ReadAccount"),
        new("functional-design.permissions.read-ledger", "Read reviewed ledger setup prerequisites.", "ReadLedger"),
        new("functional-design.permissions.read-legal-entity", "Read reviewed financial ownership prerequisites.", "ReadLegalEntity"),
        new("functional-design.permissions.read-accounting-periods", "Resource authorization operation ReadAccountingPeriods; evaluated by the owning service.", "ReadAccountingPeriods"),
        new("functional-design.permissions.read-configuration", "Resource authorization operation ReadConfiguration; evaluated by the owning service.", "ReadConfiguration"),
        new("functional-design.permissions.read-customer", "Resource authorization operation ReadCustomer; evaluated by the owning service.", "ReadCustomer"),
        new("functional-design.permissions.read-customer-address", "Resource authorization operation ReadCustomerAddress; evaluated by the owning service.", "ReadCustomerAddress"),
        new("functional-design.permissions.read-functional-design", "Resource authorization operation ReadFunctionalDesign; evaluated by the owning service.", "ReadFunctionalDesign"),
        new("functional-design.permissions.read-functional-design-facts", "Resource authorization operation ReadFunctionalDesignFacts; evaluated by the owning service.", "ReadFunctionalDesignFacts"),
        new("functional-design.permissions.read-functional-design-receipt", "Resource authorization operation ReadFunctionalDesignReceipt; evaluated by the owning service.", "ReadFunctionalDesignReceipt"),
        new("functional-design.permissions.read-warehouse", "Resource authorization operation ReadWarehouse; evaluated by the owning service.", "ReadWarehouse"),
        new("functional-design.permissions.review-functional-design-decision", "Resource authorization operation ReviewFunctionalDesignDecision; evaluated by the owning service.", "ReviewFunctionalDesignDecision"),
        new("functional-design.permissions.write-configuration", "Resource authorization operation WriteConfiguration; evaluated by the owning service.", "WriteConfiguration"),
    ]);
}
