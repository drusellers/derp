using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.Web.Api;

/// <summary>Explicit semantic inventory, not inference from schemas, folders or change frequency.</summary>
public static class ResourceCatalogDefinitions
{
    public static IReadOnlyList<BusinessResourceDefinition> Resources { get; } = Array.AsReadOnly(
        DERP.ApplicationComposition.DerpModules.CreateRegistry().All.SelectMany(module => module.Resources).ToArray());

    // Internal coverage only. This storage map is never part of the public discovery document.
    public static IReadOnlyDictionary<string, string> StorageOwners { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["customers.customers"] = "customers.customers", ["customers.ship_tos"] = "customers.addresses", ["customers.bill_tos"] = "customers.addresses",
        ["vendors.vendors"] = "vendors.vendors", ["inventory.items"] = "inventory.items", ["inventory.item_measurement_profiles"] = "inventory.measurements",
        ["warehouse.warehouses"] = "warehouse.warehouses", ["warehouse.bins"] = "warehouse.bins",
        ["warehouse.allocation_grants"] = "warehouse.allocations", ["warehouse.allocation_events"] = "warehouse.allocations", ["warehouse.allocation_commands"] = "warehouse.allocations",
        ["wms.outbound_shipments"] = "wms.outbound", ["wms.outbound_lines"] = "wms.outbound",
        ["wms.pick_tickets"] = "wms.picking", ["wms.pick_confirmations"] = "wms.picking",
        ["wms.cartons"] = "wms.cartons", ["wms.carton_contents"] = "wms.cartons", ["wms.commands"] = "wms.history",
        ["gl.financial_dimensions"] = "gl.dimensions", ["gl.financial_dimension_values"] = "gl.dimensions", ["gl.dimension_sets"] = "gl.dimensions", ["gl.dimension_set_members"] = "gl.dimensions",
        ["gl.ledger_account_balances"] = "gl.balances", ["gl.journal_balance_effects"] = "gl.balances", ["gl.balance_rebuild_receipts"] = "gl.balances",
        ["gl.accounts"] = "gl.accounts", ["gl.accounting_periods"] = "gl.periods", ["gl.period_operations"] = "gl.period-history",
        ["gl.financial_identity_fence"] = "gl.financial-books",
        ["gl.legal_entities"] = "gl.financial-books", ["gl.ledgers"] = "gl.financial-books", ["gl.charts_of_accounts"] = "gl.financial-books",
        ["gl.fiscal_calendars"] = "gl.financial-books", ["gl.financial_books_operations"] = "gl.books-history",
        ["gl.fiscal_years"] = "gl.fiscal-definitions", ["gl.fiscal_periods"] = "gl.fiscal-definitions",
        ["gl.journal_operations"] = "gl.journal-history",
        ["gl.journal_entries"] = "gl.journals", ["gl.postings"] = "gl.postings",
        ["payment_terms.terms"] = "payment-terms.definitions",
        ["sales.sales_orders"] = "sales.orders", ["sales.sales_order_lines"] = "sales.orders", ["sales.order_operations"] = "sales.orders",
        ["sales.line_schedules"] = "sales.schedules", ["sales.shipments"] = "sales.shipments", ["sales.shipment_lines"] = "sales.shipments",
        ["sales.sales_order_tax_calculations"] = "sales.tax-calculations", ["sales.sales_orders_tax"] = "sales.tax-calculations", ["sales.sales_order_freight_calculations"] = "sales.freight-calculations",
        ["receivables.financial_settings"] = "receivables.financial-settings", ["receivables.invoices"] = "receivables.invoices", ["receivables.invoice_lines"] = "receivables.invoices", ["receivables.invoice_taxes"] = "receivables.invoices",
        ["receivables.receipts"] = "receivables.receipts", ["receivables.receipt_applications"] = "receivables.receipts", ["receivables.order_terms"] = "receivables.order-finance", ["receivables.order_funding"] = "receivables.order-finance",
        ["purchasing.supplier_items"] = "purchasing.supplier-items", ["purchasing.purchase_orders"] = "purchasing.orders", ["purchasing.purchase_order_lines"] = "purchasing.orders", ["purchasing.purchase_operations"] = "purchasing.orders",
        ["purchasing.line_schedules"] = "purchasing.schedules", ["purchasing.purchase_receipts"] = "purchasing.receipts", ["purchasing.purchase_receipt_lines"] = "purchasing.receipts", ["purchasing.purchase_receipt_bins"] = "purchasing.receipts",
        ["payables.financial_settings"] = "payables.financial-settings", ["payables.invoices"] = "payables.invoices", ["payables.invoice_lines"] = "payables.invoices", ["payables.expense_invoice_lines"] = "payables.invoices", ["payables.operations"] = "payables.evidence",
        ["payables.payments"] = "payables.payments", ["payables.payment_applications"] = "payables.payments", ["payables.order_terms"] = "payables.order-finance", ["payables.order_funding"] = "payables.order-finance",
        ["stock.movements"] = "stock.movements", ["planning.purchase_proposals"] = "planning.proposals", ["planning.proposal_allocations"] = "planning.proposals", ["planning.proposal_operations"] = "planning.proposals", ["planning.stock_change_notices"] = "planning.proposals",
        ["edi.partner_item_references"] = "edi.partner-item-references", ["edi.partner_location_references"] = "edi.partner-location-references",
        ["edi.documents"] = "edi.documents", ["edi.transactions"] = "edi.transactions", ["edi.processing_attempts"] = "edi.processing-attempts",
        ["edi.partners"] = "edi.partners", ["functional_design.sessions"] = "functional-design.sessions", ["functional_design.operations"] = "functional-design.evidence",
        ["onboarding.onboarding"] = "onboarding.progress", ["onboarding.onboarding_item"] = "onboarding.progress", ["onboarding.onboarding_entry"] = "onboarding.progress", ["onboarding.onboarding_attachment"] = "onboarding.progress", ["onboarding.onboarding_item_dependency"] = "onboarding.progress", ["onboarding.onboarding_operation"] = "onboarding.progress", ["onboarding.local_company_binding"] = "onboarding.binding",
        ["configuration.configuration_entries"] = "configuration.entries", ["llm.catalog_providers"] = "llm.catalog", ["llm.catalog_models"] = "llm.catalog", ["llm.approved_models"] = "llm.approvals", ["llm.profiles"] = "llm.profiles", ["llm.profile_entries"] = "llm.profiles", ["llm.environment_defaults"] = "llm.profiles",
        ["IAM.users"] = "iam.users", ["IAM.identities"] = "iam.users",
        ["IAM.authentication_bootstrap"] = "iam.authentication-state", ["IAM.authentication_sessions"] = "iam.authentication-state"
    }.AsReadOnly();

    public static IReadOnlyDictionary<string, string> StorageExclusions { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["events.event"] = "Event Management owns technical immutable integration envelopes, not generic business-record CRUD.",
        ["events.subscription"] = "Code-first event subscriber identities and operational policies.",
        ["events.delivery"] = "Durable leased event queue, not business document state.",
        ["events.delivery_attempt"] = "Retained execution diagnostics; never generic history CRUD.",
        ["events.entity_reference"] = "Technical event-to-business-entity index.",
        ["events.operation"] = "Immutable event-operator command audit receipts.",
        ["events.registry_state"] = "Technical code manifest compatibility fence.",
        ["ui.screen_layouts"] = "DERP.UserInterfaceManagement owns technical presentation configuration, not ERP business resources.",
        ["ui.widget_placements"] = "Owned UI presentation metadata; no business fields or entity snapshots.",
        ["ui.role_layout_overrides"] = "Public workspace presentation assignments, not identity/permission roles or business data.",
        ["ui.workspace_navigation"] = "Shared technical navigation presentation configuration, not ERP business data or permissions.",
        ["planning.proposal_scopes"] = "Internal concurrency fences, not buyer-maintained business records.",
        ["llm.catalog_state"] = "Technical synchronization health/hash state, not approval policy or business evidence."
    }.AsReadOnly();

    public static IReadOnlyList<ResourceProjectionDefinition> Projections { get; } = Array.AsReadOnly(
        DERP.ApplicationComposition.DerpModules.CreateRegistry().All.SelectMany(module => module.Projections).ToArray());
}
