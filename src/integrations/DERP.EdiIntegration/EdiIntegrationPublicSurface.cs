using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class EdiIntegrationPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        .. EdiDocumentPublicSurface.Operations,
        .. EdiProcessingPublicSurface.Operations,
        .. EdiReferencesPublicSurface.Operations,
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.Inbound850Operations), "edi-integration.inbound850-operations.hash", "Hash",
            "Hash through DERP.EdiIntegration.Inbound850Operations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EdiIntegration.Inbound850Operations.Hash),
            [typeof(global::System.String)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.Inbound850Operations), "edi-integration.inbound850-operations.preview", "Preview",
            "Preview through DERP.EdiIntegration.Inbound850Operations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EdiIntegration.Inbound850Operations.Preview),
            [typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.Inbound850Operations), "edi-integration.inbound850-operations.create", "Create",
            "Create through DERP.EdiIntegration.Inbound850Operations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.EdiIntegration.Inbound850Operations.Create),
            [typeof(global::DERP.OrderToCash.SalesAccounting), typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.PartnerOperations), "edi-integration.partner-operations.list", "List",
            "List through DERP.EdiIntegration.PartnerOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EdiIntegration.PartnerOperations.List),
            [typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.PartnerOperations), "edi-integration.partner-operations.get", "Get",
            "Get through DERP.EdiIntegration.PartnerOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EdiIntegration.PartnerOperations.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.PartnerOperations), "edi-integration.partner-operations.for-vendor", "For Vendor",
            "For Vendor through DERP.EdiIntegration.PartnerOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EdiIntegration.PartnerOperations.ForVendor),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.PartnerOperations), "edi-integration.partner-operations.for-customer", "For Customer",
            "For Customer through DERP.EdiIntegration.PartnerOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EdiIntegration.PartnerOperations.ForCustomer),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.PartnerOperations), "edi-integration.partner-operations.save", "Save",
            "Save through DERP.EdiIntegration.PartnerOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.EdiIntegration.PartnerOperations.Save),
            [typeof(global::DERP.EDI.TradingPartner), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Boolean), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EdiIntegration.PartnerOperations), "edi-integration.partner-operations.import", "Import",
            "Import through DERP.EdiIntegration.PartnerOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.EdiIntegration.PartnerOperations.Import),
            [typeof(global::DERP.EdiIntegration.LegacyCatalog), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("edi-integration.permissions.read-edi-references", "Read exact partner item and customer location mappings.", "ReadEdiReferences"),
        new("edi-integration.permissions.maintain-edi-references", "Create/change/deactivate versioned references; never edits original EDI source.", "MaintainEdiReferences"),
        new("edi-integration.permissions.resolve-edi-transaction", "Explicitly resolve an unresolved trading partner and retain the decision.", "ResolveEdiTransaction"),
        new("edi-integration.permissions.read-edi-dashboard", "Read company-wide committed EDI counts and volume, not source payloads.", "ReadEdiDashboard"),
        new("edi-integration.permissions.read-edi-recent-activity", "Read recent EDI activity; transaction/document resource authorization also applies.", "ReadEdiRecentActivity"),
        new("edi-integration.permissions.read-edi-attention-queue", "Read retained exception queues with per-resource authorization.", "ReadEdiAttentionQueue"),
        new("edi-integration.permissions.read-customer-addresses", "Existing customer address list permission.", "ReadCustomerAddresses"),
        new("edi-integration.permissions.read-customer-address", "Existing customer address record permission.", "ReadCustomerAddress"),
        new("edi-integration.permissions.read-edi-order-sources", "Read retained EDI source links for a Sales order.", "ReadEdiOrderSources"),
        new("edi-integration.permissions.preview-edi-transaction", "Preview and review retained inbound business data.", "PreviewEdiTransaction"),
        new("edi-integration.permissions.process-edi-transaction", "Explicitly process or retry a reviewed retained transaction.", "ProcessEdiTransaction"),
        new("edi-integration.permissions.receive-edi-document", "Receive and resume inspection of retained EDI documents.", "ReceiveEdiDocument"),
        new("edi-integration.permissions.list-edi-documents", "List company EDI receipts.", "ListEdiDocuments"),
        new("edi-integration.permissions.read-edi-document", "Read original EDI receipt evidence.", "ReadEdiDocument"),
        new("edi-integration.permissions.read-edi-transaction", "Read EDI transaction identities and retained attempts.", "ReadEdiTransaction"),
        new("edi-integration.permissions.import-edi-partners", "Resource authorization operation ImportEdiPartners; evaluated by the owning service.", "ImportEdiPartners"),
        new("edi-integration.permissions.import-edi-sales-order", "Resource authorization operation ImportEdiSalesOrder; evaluated by the owning service.", "ImportEdiSalesOrder"),
        new("edi-integration.permissions.list-edi-partners", "Resource authorization operation ListEdiPartners; evaluated by the owning service.", "ListEdiPartners"),
        new("edi-integration.permissions.maintain-edi-partner", "Resource authorization operation MaintainEdiPartner; evaluated by the owning service.", "MaintainEdiPartner"),
        new("edi-integration.permissions.read-customer", "Resource authorization operation ReadCustomer; evaluated by the owning service.", "ReadCustomer"),
        new("edi-integration.permissions.read-edi-partner", "Resource authorization operation ReadEdiPartner; evaluated by the owning service.", "ReadEdiPartner"),
        new("edi-integration.permissions.read-item", "Resource authorization operation ReadItem; evaluated by the owning service.", "ReadItem"),
        new("edi-integration.permissions.read-order", "Existing Sales ReadOrder authorization for EDI result and source navigation.", "ReadOrder"),
        new("edi-integration.permissions.read-purchase-order", "Resource authorization operation ReadPurchaseOrder; evaluated by the owning service.", "ReadPurchaseOrder"),
        new("edi-integration.permissions.read-vendor", "Resource authorization operation ReadVendor; evaluated by the owning service.", "ReadVendor"),
    ]);
}
