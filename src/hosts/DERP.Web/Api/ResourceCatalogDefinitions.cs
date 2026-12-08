using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.Web.Api;

/// <summary>Explicit semantic inventory, not inference from schemas, folders or change frequency.</summary>
public static class ResourceCatalogDefinitions
{
    public static IReadOnlyList<BusinessResourceDefinition> Resources { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("customers.customers", "DERP.Customers", "Customers", Master, "Shared customer identities", "UUID; editable unique customer number", [], "Deactivate; retain document history."),
        R("customers.addresses", "DERP.Customers", "Customer addresses", Master, "Customer-owned ship-to and bill-to postal data", "UUID scoped to customer", ["customers.customers"], "Audited/versioned; documents snapshot addresses; deactivate rather than delete.", "customers.customers"),
        R("vendors.vendors", "DERP.Vendors", "Vendors", Master, "Shared supplier identities", "UUID; editable unique vendor number", [], "Deactivate; payment policy and balances remain in Payables."),
        R("inventory.items", "DERP.Inventory", "Items", Master, "Shared item identities and standard prices", "UUID; editable unique item number", [], "Stocking unit is immutable; standard price is not inventory cost."),
        R("inventory.measurements", "DERP.Inventory", "Item measurement profiles", Master, "Packaged measurements for a represented stocking quantity", "Owned item/profile UUID", ["inventory.items"], "No quantity-unit conversions; the setup loader does not maintain these profiles.", "inventory.items"),
        R("warehouse.warehouses", "DERP.Warehouse", "Warehouses", Master, "Facilities, postal data and owned default-bin selection", "UUID; unique warehouse code", [], "Default-bin selection does not move stock; deactivate rather than delete."),
        R("warehouse.bins", "DERP.Warehouse", "Bins", Master, "Stock-holding positions within a warehouse", "UUID; warehouse-scoped code", ["warehouse.warehouses"], "Warehouse membership is immutable; default must be an active owned bin.", "warehouse.warehouses"),
        R("warehouse.allocations", "DERP.Warehouse", "Physical allocations", Transaction, "Grants, release/consumption events and command history", "Grant and command UUIDs", ["sales.orders", "inventory.items", "warehouse.bins"], "Allocation does not move stock; retained events protect all supported withdrawals."),
        R("wms.execution-policy", "DERP.WarehouseManagement", "Warehouse execution policy", DataClass.Configuration, "Independent picking and packing requirements per warehouse", "Warehouse UUID and expected version", ["warehouse.warehouses"], "Domain-owned fields; no environment override; fresh reviewed FDD checks existing policy."),
        R("wms.outbound", "DERP.WarehouseManagement", "Outbound shipments", Transaction, "Physical execution intent and shipment lines", "UUID; OUT document number; caller command UUID", ["sales.orders", "warehouse.warehouses", "warehouse.allocations"], "Draft through dispatch; dispatch atomically creates immutable Sales fulfillment and Stock issues."),
        R("wms.picking", "DERP.WarehouseManagement", "Picking work", Transaction, "Durable tickets, assignments and immutable confirmations", "Ticket UUID/PICK number; confirmation command UUID", ["wms.outbound", "warehouse.allocations", "stock.movements"], "Pick and unpick relocate stock and its reservation atomically; shortages return work reservations to demand."),
        R("wms.cartons", "DERP.WarehouseManagement", "Cartons", Transaction, "Physical cartons and exact shipment-line contents", "UUID; label unique within shipment", ["wms.outbound"], "Packing creates no stock balance; closed cartons must be reopened before edits; dispatched contents are immutable."),
        R("wms.history", "DERP.WarehouseManagement", "Warehouse execution evidence", Transaction, "Immutable command receipts and result snapshots", "Command UUID", ["wms.outbound", "wms.execution-policy"], "Changed request or actor cannot reuse a command UUID; no history CRUD."),
        R("gl.accounts", "DERP.GL", "Chart of accounts", Master, "Stable posting-account identities", "UUID; unique account number", [], "An account is master data even when loaded as setup; posting restrictions still apply."),
        R("gl.periods", "DERP.GL", "Accounting periods", DataClass.Configuration, "Calendar-month definitions and posting locks", "UUID; fiscal year/month", [], "Closing is a command, not arbitrary period editing; does not change balances."),
        R("gl.period-history", "DERP.GL", "Period operation history", Transaction, "Retained create/close/reopen evidence", "Command UUID", ["gl.periods"], "Immutable evidence is distinct from current period configuration.", "gl.periods"),
        R("gl.journals", "DERP.GL", "Journals", Transaction, "Draft journal headers and lines", "UUID; journal number", ["gl.accounts", "gl.periods"], "Drafts are transaction data; posted journals cannot be edited."),
        R("gl.postings", "DERP.GL", "Postings", Transaction, "Immutable posted financial movements", "Posting UUID and journal reference", ["gl.journals", "gl.accounts"], "Created only through posting operations; no generic CRUD.", "gl.journals"),
        R("payment-terms.definitions", "DERP.PaymentTerms", "Payment terms", DataClass.Configuration, "Shared PREPAY/NetDays policy vocabulary", "UUID; unique normalized code", [], "Immutable definitions; create a new code to change a rule. Definition creation does not select partner defaults."),
        R("sales.posting-settings", "DERP.SalesOperations", "Sales posting settings", DataClass.Configuration, "AR, revenue, cash, tax-payable and freight-revenue account mappings", "Configuration key and environment scope", ["gl.accounts"], Scoped),
        R("sales.tax-settings", "DERP.SalesOperations / DERP.Tax", "Sales tax settings", DataClass.Configuration, "Provider selection, destination rates, shipping taxation and customer exemptions", "Typed setting keys and scope", ["customers.customers"], Scoped + " Only installed providers are usable; edits never recalculate existing documents."),
        R("sales.freight-settings", "DERP.SalesOperations", "Freight settings", DataClass.Configuration, "Demo carrier/service offerings, charges and delivery defaults", "Carrier/service IDs; scoped settings", ["warehouse.warehouses"], Scoped + " Simulated provider only; external carrier integrations are not implied."),
        R("sales.ship-via", "DERP.SalesOperations", "Ship Via policies", DataClass.Configuration, "Delivery intent and eligible carrier/service routing policy", "Policy ID; scoped settings", ["sales.freight-settings"], Scoped),
        R("sales.orders", "DERP.Sales", "Sales orders", Transaction, "Commercial orders, lines and lifecycle evidence, including reviewed EDI draft creation", "UUID; order number; caller command UUID", ["customers.customers", "inventory.items"], "Draft is still transactional; submission freezes commercial content; approval is explicit."),
        R("sales.schedules", "DERP.Sales", "Sales line schedules", Transaction, "Mutable logistics plans separate from commercial terms", "Sales order line UUID", ["sales.orders", "warehouse.warehouses"], "Does not reserve stock.", "sales.orders"),
        R("sales.shipments", "DERP.Sales", "Sales shipments", Transaction, "Immutable quantity shipment documents and lines", "Shipment/command UUID", ["sales.orders", "stock.movements", "warehouse.allocations"], "Posting is atomic through SalesAccounting; quantity-only, not invoice or COGS.", "sales.orders"),
        R("sales.tax-calculations", "DERP.Sales", "Sales tax calculations", Transaction, "Retained calculation batches and tax components", "Calculation/command UUID", ["sales.orders", "sales.tax-settings"], "Snapshots are evidence, not current tax configuration.", "sales.orders"),
        R("sales.freight-calculations", "DERP.Sales", "Freight calculations", Transaction, "Immutable quote, routing and rate evidence", "Calculation/command UUID", ["sales.orders", "sales.freight-settings", "sales.ship-via"], "A quote is retained transaction evidence, not a sent carrier request.", "sales.orders"),
        R("receivables.financial-settings", "DERP.Receivables", "Customer financial settings", DataClass.Configuration, "Customer payment-term defaults and credit limits", "Customer UUID; version", ["customers.customers", "payment-terms.definitions"], "Defaults govern future decisions; balances are derived, not editable settings."),
        R("receivables.invoices", "DERP.Receivables", "Customer invoices", Transaction, "Invoices, lines and allocated tax snapshots", "UUID; invoice number", ["sales.orders", "customers.customers", "gl.journals"], "Prepare/post/cancel through OrderToCash; posting is not CRUD."),
        R("receivables.receipts", "DERP.Receivables", "Customer cash receipts", Transaction, "Cash receipts and immutable settlement applications", "UUID; receipt number", ["customers.customers", "receivables.invoices", "gl.journals"], "Cash receipt is not a goods receipt; applications do not post another journal."),
        R("receivables.order-finance", "DERP.Receivables", "Sales order terms and funding", Transaction, "Captured terms and receipt funding assignments", "Order/funding UUID", ["sales.orders", "receivables.receipts", "payment-terms.definitions"], "Snapshots are transaction data, not current partner policy."),
        R("purchasing.posting-settings", "DERP.PurchasingOperations", "Purchase posting settings", DataClass.Configuration, "Inventory, accrual, AP and cash account mappings", "Configuration key and environment scope", ["gl.accounts"], Scoped),
        R("purchasing.invoice-charge-settings", "DERP.PurchasingOperations", "Purchase invoice charge settings", DataClass.Configuration, "Freight/tax expense posting mappings and supported charge policy", "Typed scoped keys", ["gl.accounts"], Scoped + " Not landed cost or recoverable tax."),
        R("purchasing.supplier-items", "DERP.Purchasing", "Supplier items", Master, "Commercial vendor-item relationships, prices, preference and lead times", "Vendor UUID + item UUID", ["vendors.vendors", "inventory.items"], "Audited natural-key maintenance; inactive vendor eligibility and preferred supplier rules apply."),
        R("purchasing.orders", "DERP.Purchasing", "Purchase orders", Transaction, "Orders, agreed-cost lines and retained lifecycle evidence", "UUID; order number; command UUID", ["vendors.vendors", "inventory.items"], "Explicit submit/review; receiving, billing and settlement remain separate."),
        R("purchasing.schedules", "DERP.Purchasing", "Purchase line schedules", Transaction, "Expected receiving dates and destinations", "Purchase order line UUID", ["purchasing.orders", "warehouse.warehouses"], "Logistics maintenance does not receive goods.", "purchasing.orders"),
        R("purchasing.receipts", "DERP.Purchasing", "Purchase goods receipts", Transaction, "Immutable receipts, financial lines and child bin movements", "Receipt/command UUID", ["purchasing.orders", "stock.movements", "gl.journals"], "Atomic Stock/accrual integration through PurchasingAccounting.", "purchasing.orders"),
        R("payables.financial-settings", "DERP.Payables", "Vendor financial settings", DataClass.Configuration, "Vendor term defaults and supplier-provided credit limits", "Vendor UUID; version", ["vendors.vendors", "payment-terms.definitions"], "Do not put financial policy or balances into the vendor master."),
        R("payables.invoices", "DERP.Payables", "Vendor invoices and expense bills", Transaction, "Receipt-matched invoices, standalone expense bills, lines and operation evidence", "UUID; internal and vendor invoice numbers", ["vendors.vendors", "purchasing.receipts", "gl.journals"], "Drafts reserve selections; posted invoices cannot be cancelled or edited."),
        R("payables.evidence", "DERP.Payables", "Payables operation evidence", Transaction, "Retained invoice/payment workflow decisions", "Command UUID; sequence", ["payables.invoices", "payables.payments"], "Shared immutable operation evidence, not editable invoice or payment state."),
        R("payables.payments", "DERP.Payables", "Vendor payments", Transaction, "Cash payments and settlement applications", "UUID; payment number", ["vendors.vendors", "payables.invoices", "gl.journals"], "No bank transmission; settlement is not a second journal."),
        R("payables.order-finance", "DERP.Payables", "Purchase order terms and funding", Transaction, "Captured purchase terms and payment assignments", "Order/funding UUID", ["purchasing.orders", "payables.payments", "payment-terms.definitions"], "Captured policy is transaction evidence."),
        R("stock.movements", "DERP.Stock", "Stock movements", Transaction, "Immutable receipts, issues, adjustments and balanced transfers", "Movement UUID is command identity", ["inventory.items", "warehouse.bins"], "No update/delete; all supported withdrawals protect allocation grants; no valuation."),
        R("planning.proposals", "DERP.Planning", "Purchase proposals", Transaction, "Persisted buyer proposals, allocations and refresh/conversion evidence", "Proposal and command UUIDs", ["inventory.items", "warehouse.warehouses", "purchasing.orders", "sales.orders"], "Explicit refresh and buyer conversion; not reservations or automatic buying."),
        R("edi.partners", "DERP.EdiIntegration", "EDI partner agreements", DataClass.Configuration, "Enrollment, partner role and supported inbound mapping/agreement policy", "UUID; normalized partner code", ["customers.customers", "vendors.vendors"], "Security-sensitive integration setup; supported inbound 850 review creates drafts, not acceptance/posting. Outbound 850 is test-only preview."),
        R("functional-design.definitions", "DERP.FunctionalDesign", "Functional design definitions", DataClass.Configuration, "Versioned published Markdown interviews and exact supported bindings", "Definition ID + version", [], "Definitions recording intent do not imply an executable adapter."),
        R("functional-design.sessions", "DERP.FunctionalDesign", "Functional design sessions", Transaction, "Answers, reviews and retained decisions", "Session and command UUIDs", ["functional-design.definitions"], "An interview is not operational settings storage."),
        R("functional-design.evidence", "DERP.FunctionalDesign", "Functional design operation evidence", Transaction, "Immutable decision/application receipts", "Command/receipt UUID", ["functional-design.sessions"], "Reviewed apply requires a fresh authorized fingerprint; no generic policy overwrite.", "functional-design.sessions"),
        R("onboarding.definitions", "DERP.Onboarding", "Onboarding definitions", DataClass.Configuration, "Published module/task definitions", "Module/section/item IDs and versions", [], "Code-owned definitions, not a generic workflow editor."),
        R("onboarding.binding", "DERP.Onboarding", "Local company binding", DataClass.Configuration, "Explicit database/company binding", "Database binding and company UUID", [], "No inferred company or automatic company creation."),
        R("onboarding.progress", "DERP.Onboarding", "Company onboarding", Transaction, "Snapshotted tasks, progress, entries, attachments, verification and operation history", "Company/onboarding/item/command UUIDs", ["onboarding.definitions", "onboarding.binding"], "Tracks decisions and evidence; does not apply operational configuration."),
        R("configuration.entries", "DERP.Configuration", "Scoped application settings", DataClass.Configuration, "Database-backed technical configuration entries", "Key + environment scope", [], Scoped + " Technical storage, not a universal business setup model; sensitive values are never returned by this catalog."),
        R("email.settings", "DERP.Email", "Email settings", DataClass.Configuration, "Typed provider and delivery configuration", "Scoped typed setting keys", [], Scoped + " Metadata does not expose credentials or prove delivery readiness."),
        R("llm.connections", "DERP.Llm", "LLM connections", DataClass.Configuration, "Provider endpoints and credential configuration", "Provider + environment scope", [], Scoped + " Security-sensitive; no credential export capability."),
        R("llm.catalog", "DERP.Llm", "Provider/model reference catalog", Master, "Synchronized external model metadata and estimated prices", "Provider ID + model ID", [], "Explicit refresh, not arbitrary master CRUD; presence is not approval or account access."),
        R("llm.approvals", "DERP.Llm", "LLM approvals", DataClass.Configuration, "Environment-specific approved models and policy overrides", "Environment/provider/endpoint/model", ["llm.catalog", "llm.connections"], "Approval is not runtime readiness or a permission claim."),
        R("llm.profiles", "DERP.Llm", "LLM profiles and defaults", DataClass.Configuration, "Named System One/Two model selections and environment defaults", "Profile UUID; environment/name", ["llm.approvals"], "Revoked/incompatible selections remain visible but invalid; no inference/billing workflow is implied."),
        R("iam.users", "DERP.IAM", "Users and authentication links", Master, "User identities and owned authentication methods", "User/identity UUID", [], "Security-sensitive; descriptive inventory only, no new public identity or credential API.")
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);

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
        ["gl.accounts"] = "gl.accounts", ["gl.accounting_periods"] = "gl.periods", ["gl.period_operations"] = "gl.period-history",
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
        ["stock.movements"] = "stock.movements", ["planning.purchase_proposals"] = "planning.proposals", ["planning.proposal_allocations"] = "planning.proposals", ["planning.proposal_operations"] = "planning.proposals",
        ["edi.partners"] = "edi.partners", ["functional_design.sessions"] = "functional-design.sessions", ["functional_design.operations"] = "functional-design.evidence",
        ["onboarding.onboarding"] = "onboarding.progress", ["onboarding.onboarding_item"] = "onboarding.progress", ["onboarding.onboarding_entry"] = "onboarding.progress", ["onboarding.onboarding_attachment"] = "onboarding.progress", ["onboarding.onboarding_item_dependency"] = "onboarding.progress", ["onboarding.onboarding_operation"] = "onboarding.progress", ["onboarding.local_company_binding"] = "onboarding.binding",
        ["configuration.configuration_entries"] = "configuration.entries", ["llm.catalog_providers"] = "llm.catalog", ["llm.catalog_models"] = "llm.catalog", ["llm.approved_models"] = "llm.approvals", ["llm.profiles"] = "llm.profiles", ["llm.profile_entries"] = "llm.profiles", ["llm.environment_defaults"] = "llm.profiles",
        ["IAM.users"] = "iam.users", ["IAM.identities"] = "iam.users"
    }.AsReadOnly();

    public static IReadOnlyDictionary<string, string> StorageExclusions { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ui.screen_layouts"] = "DERP.UserInterfaceManagement owns technical presentation configuration, not ERP business resources.",
        ["ui.widget_placements"] = "Owned UI presentation metadata; no business fields or entity snapshots.",
        ["ui.role_layout_overrides"] = "Public workspace presentation assignments, not identity/permission roles or business data.",
        ["ui.workspace_navigation"] = "Shared technical navigation presentation configuration, not ERP business data or permissions.",
        ["planning.proposal_scopes"] = "Internal concurrency fences, not buyer-maintained business records.",
        ["llm.catalog_state"] = "Technical synchronization health/hash state, not approval policy or business evidence."
    }.AsReadOnly();

    public static IReadOnlyList<ResourceProjectionDefinition> Projections { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new("wms.work", "Warehouse work queue", ["wms.outbound", "wms.picking"], "Bounded released/active pick work; presentation and assignment are not authorization."),
        new("planning.shortages", "Shortages", ["inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "sales.schedules", "purchasing.orders", "purchasing.schedules", "purchasing.supplier-items"], "Current advisory snapshot; inspect completeness and issues."),
        new("planning.inventory", "Inventory planning", ["inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "sales.schedules", "purchasing.orders", "purchasing.schedules", "planning.proposals"], "Read-only inquiry, not persisted balances or automatic buying."),
        new("planning.atp", "Available to promise", ["inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "sales.schedules", "purchasing.orders", "purchasing.schedules"], "Draft item-picker inquiry; no new HTTP endpoint."),
        new("stock.on-hand", "Stock on hand", ["stock.movements", "warehouse.allocations"], "Derived posted quantity and protected availability; not editable balances."),
        new("payables.statement", "Vendor statement", ["vendors.vendors", "payables.invoices", "payables.payments"], "As-of projection; no settlement write."),
        new("receivables.statement", "Customer statement", ["customers.customers", "receivables.invoices", "receivables.receipts"], "As-of projection; no settlement write."),
        new("gl.balance", "Account balances and ledger", ["gl.accounts", "gl.journals", "gl.postings"], "Posted financial projection, not editable balances."),
        new("edi.purchase-preview", "Purchase-order X12 preview", ["purchasing.orders", "vendors.vendors", "inventory.items", "edi.partners"], "Test-only 850 preview; never production sending or acknowledgment."),
        new("payables.bill-options", "Expense bill choices", ["vendors.vendors", "gl.accounts"], "Authorized current vendor/expense-account choices."),
        new("planning.proposal-preview", "Purchase proposal preview", ["planning.proposals", "inventory.items", "warehouse.warehouses", "stock.movements", "sales.orders", "purchasing.orders", "purchasing.supplier-items"], "Advisory; refresh/conversion replans current data."),
        new("sales.order-preview", "Sales order actions", ["sales.orders", "receivables.order-finance", "warehouse.allocations", "sales.shipments"], "Current allowed/blocked operations are not a grant to execute."),
        new("purchasing.order-preview", "Purchase order actions", ["purchasing.orders", "payables.order-finance", "purchasing.receipts"], "Current preview; commands recheck authorization and state."),
        new("warehouse.allocation-preview", "Allocation preview", ["warehouse.allocations", "sales.orders", "stock.movements", "warehouse.bins"], "Read effect, even when transported with POST; command checks remain authoritative."),
        new("sales.shipment-preview", "Shipment preview", ["sales.shipments", "sales.orders", "warehouse.allocations", "stock.movements"], "No stock posting or reservation."),
        new("purchasing.receipt-preview", "Receiving preview", ["purchasing.receipts", "purchasing.orders", "stock.movements", "warehouse.bins", "gl.accounts"], "No receipt, stock or journal posting."),
        new("purchasing.schedule-preview", "Purchase schedule preview", ["purchasing.schedules", "purchasing.orders", "warehouse.warehouses"], "Advisory logistics decision."),
        new("payables.posting-preview", "Vendor invoice posting preview", ["payables.invoices", "purchasing.receipts", "gl.accounts", "gl.periods"], "Reads eligibility; does not reserve or post."),
        new("functional-design.plan", "Functional design plan", ["functional-design.sessions", "functional-design.definitions", "configuration.entries", "gl.accounts", "customers.addresses"], "Exact supported targets and prerequisites only; requires fresh review before apply."),
        new("onboarding.preview", "Onboarding progress and previews", ["onboarding.progress", "onboarding.definitions"], "Verification history does not prove perpetual production readiness.")
    ]);
}
