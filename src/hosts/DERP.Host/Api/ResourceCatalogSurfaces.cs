using DERP.Abstractions.Resources;

namespace DERP.Web.Api;

public sealed record ResourceSurfaceBinding(IReadOnlyList<string> ResourceIds, ResourceSurface Surface, string? ProjectionId = null);

/// <summary>Existing non-HTTP adapters only. These descriptions never dispatch commands.</summary>
public static class ResourceCatalogSurfaces
{
    public static IReadOnlyList<ResourceSurfaceBinding> All { get; } = Build();

    private static IReadOnlyList<ResourceSurfaceBinding> Build()
    {
        var result = new List<ResourceSurfaceBinding>();
        void Cli(string resource, string group, string reads, string writes, string notes = "Domain validation and concurrency rules remain authoritative.")
        {
            foreach (var action in reads.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                result.Add(B(resource, new(action, "cli", "read", "trusted-local-admin", group + " " + action, notes)));
            foreach (var action in writes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                result.Add(B(resource, new(action, "cli", "write", "trusted-local-admin", group + " " + action,
                    "Requires explicit database credentials and audit actor; actor is not authentication. " + notes)));
        }
        void Ui(string resource, string route, string notes = "Navigate to existing maintenance/workflow; forms enforce their own rules.") =>
            result.Add(B(resource, new("navigate", "ui", "read", "local-development", route, notes)));
        void Projection(string id, string channel, string invocation, string? format = null) =>
            result.Add(new([], new("inspect", channel, "read", channel == "cli" ? "trusted-local-admin" : "local-development", invocation,
                "Read-only projection; no new write interface or production-readiness claim.", Format: format), id));

        Cli("events.events", "events", "list show trace metrics", "", "Bounded scope/resource checks; payload requires independent permission; no administrative publication.");
        Cli("events.subscriptions", "events subscriptions", "list show", "enable disable", "Command UUID, expected revision and audit reason; pause preserves fan-out.");
        Cli("events.deliveries", "events deliveries", "list show", "redrive", "Dead letters only; new bounded budget preserves lifetime attempts and pause state.");
        Cli("events.attempts", "events deliveries", "attempts", "", "No raw exception text, payloads or lease capability tokens.");
        Cli("edi.documents", "edi", "", "receive", "Stores original bytes in the selected company database; never creates orders.");
        Cli("edi.documents", "edi inbox", "list", "");
        Cli("edi.documents", "edi document", "show", "inspect", "Inspection can resume interrupted receipt; it is not business processing.");
        Cli("edi.partner-item-references", "edi item-reference", "list", "save", "Exact qualified mappings; version checks and retained deactivation apply.");
        Cli("edi.partner-location-references", "edi location-reference", "list", "save", "Existing customer-owned ST/BT addresses only; no invented postal data.");
        Cli("edi.transactions", "edi attention", "list", "");
        Cli("edi.transactions", "edi", "metrics", "");
        Cli("edi.transactions", "edi transaction", "show", "preview process retry resolve-partner", "Preview retains a 30-minute actor-bound review. Process/retry require --review and --confirm; duplicate association never modifies Sales.");
        Cli("customers.customers", "customer", "list search show", "create update activate deactivate");
        Cli("vendors.vendors", "vendor", "list show", "create update activate deactivate");
        Cli("inventory.items", "item", "list show", "create update");
        Cli("warehouse.warehouses", "warehouse", "list show", "create update activate deactivate");
        Cli("warehouse.bins", "warehouse bin", "list show", "create update default", "Owned active-bin/default and warehouse version checks apply; no stock movement.");
        Cli("wms.outbound", "warehouse-work", "get outbound-queue", "create release ready reopen cancel dispatch");
        Cli("wms.picking", "warehouse-work", "queue", "claim assign start confirm-pick");
        Cli("wms.cartons", "warehouse-work", "", "add-carton pack close-carton");
        Cli("wms.execution-policy", "warehouse-work", "", "set-policy");
        Cli("gl.financial-books", "gl ledger", "show", "initialize", "Explicit USD accrual setup; no implicit accounts, fiscal years or balances.");
        Cli("gl.dimensions", "gl dimension", "list", "create create-value set activate activate-value");
        Cli("gl.reports", "gl report", "trial-balance income-statement balance-sheet general-ledger account-activity", "");
        Cli("gl.balances", "gl report", "reconcile", "rebuild");
        Cli("gl.accounts", "gl account", "list show", "create update activate deactivate");
        Cli("gl.journals", "gl journal", "list show validate", "create add-line mark-validated post cancel reverse", "Editable journals can change; posting rechecks balance/account/period rules. Manual reversals create a new journal; source corrections stay with the owner.");
        Cli("gl.journal-history", "gl journal", "history", "");
        Cli("gl.periods", "gl period", "list show", "create-year open restrict close reopen permanently-close", "New months are Future. Explicit transitions require version, command ID and reason; permanent close is terminal. No balance changes.");
        Cli("gl.period-history", "gl period", "history", "");
        Cli("payment-terms.definitions", "terms", "list", "create", "Immutable PREPAY/NetDays definitions; new rule requires a new unique code and stable creation UUID.");
        foreach (var (resource, group) in new[] { ("sales.orders", "sales order"), ("purchasing.orders", "purchasing order") })
            Cli(resource, group, "list show lineage history actions", "create add-line change-line submit revise approve return withdraw cancel close",
                "Retain command UUIDs; draft edits and explicit reviews preserve document lifecycle rules.");
        Cli("sales.orders", "sales order", "fulfillment", "delivery");
        Cli("sales.schedules", "sales order", "preview-schedule", "schedule");
        Cli("sales.shipments", "sales order", "preview-ship", "ship");
        Cli("sales.shipments", "sales shipment", "show", "");
        Cli("warehouse.allocations", "sales order", "allocations preview-allocate preview-allocate-and-ship", "allocate release allocate-and-ship");
        Cli("sales.tax-calculations", "sales order", "tax", "calculate-tax");
        Cli("sales.freight-calculations", "sales order", "freight", "quote-freight", "Quote records immutable demo evidence; it does not contact a production carrier.");
        Cli("customers.addresses", "sales address", "list", "set-ship-to set-bill-to");
        Cli("sales.tax-settings", "sales tax-settings", "show", "save-rates", "Only destination rates are saved here; customer exemptions are preserved.");
        Cli("sales.freight-settings", "sales freight-settings", "show", "save-catalog", "Maintains demo carrier/service catalog; preserves origin warehouse.");
        Cli("sales.ship-via", "sales freight-settings", "show", "save-ship-via", "Maintains typed demo delivery intent; does not reprice existing orders.");
        Cli("receivables.financial-settings", "ar", "financial-settings", "set-financial-settings");
        Cli("payables.financial-settings", "ap", "financial-settings", "set-financial-settings");
        Cli("receivables.order-finance", "sales order", "credit", "assign-payment");
        Cli("payables.order-finance", "purchasing order", "credit", "assign-payment");
        Cli("receivables.invoices", "ar invoice", "list show validate preview-prepare preview-cancel", "prepare post cancel");
        Cli("receivables.receipts", "ar receipt", "list show", "create post apply");
        Cli("purchasing.schedules", "purchasing order", "preview-schedule", "schedule");
        Cli("purchasing.receipts", "purchasing order", "preview-receive", "receive");
        Cli("purchasing.receipts", "purchasing receipt", "show", "");
        Cli("purchasing.supplier-items", "planning supplier-item", "list", "set");
        Cli("payables.invoices", "ap invoice", "list show history validate preview-prepare preview-cancel", "create prepare post cancel");
        Cli("payables.payments", "ap payment", "list show history validate preview-apply", "create post apply");
        Cli("payables.evidence", "ap invoice", "history", "", "Read retained invoice workflow evidence; no writes to history.");
        Cli("payables.evidence", "ap payment", "history", "", "Read retained payment workflow evidence; no writes to history.");
        Cli("stock.movements", "stock movement", "list show evidence", "");
        Cli("stock.movements", "stock", "preview-receive preview-issue preview-adjust preview-transfer", "receive issue adjust transfer",
            "Immediate immutable quantity posting; allocation and negative-stock guards apply; no financial valuation.");
        Cli("planning.proposals", "planning proposals", "show preview-refresh preview-convert preview-refresh-bulk", "refresh convert refresh-bulk",
            "Bulk refresh has independent child transactions and explicit partial results, not one atomic import.");
        Cli("configuration.entries", "config", "list get", "set unset", "Existing trusted-admin operation may expose plaintext when invoked; discovery returns no values. Scope/inheritance/host overrides apply.");
        Cli("llm.catalog", "llm catalog", "status", "refresh", "Refresh synchronizes external metadata; it never approves models or runs inference.");
        Cli("functional-design.definitions", "fdd", "definitions definition", "");
        Cli("functional-design.sessions", "fdd", "list show preview", "create answer", "Typed versioned answers and explicit review; preview is advisory.");
        result.Add(B("functional-design.sessions", new("export", "cli", "read", "trusted-local-admin", "fdd export", "Exports versioned interview Markdown, not company settings or credential backups.", Format: "markdown")));
        result.Add(B("functional-design.sessions", new("import", "cli", "write", "trusted-local-admin", "fdd import", "Imports answers for explicit review; never automatically applies configuration.", Format: "markdown")));
        result.Add(new(["functional-design.sessions", "functional-design.evidence"], new("reviewed-apply", "cli", "write", "trusted-local-admin", "fdd apply",
            "Requires a fresh authorized review fingerprint, expected version and command UUID. Only executable definition bindings apply; decision-only definitions do not configure unavailable adapters.")));

        foreach (var (resource, route) in new (string, string)[]
        {
            ("customers.customers", "/master-data/customers"), ("customers.addresses", "/master-data/customers/{id:guid}/addresses"),
            ("vendors.vendors", "/master-data/vendors"), ("inventory.items", "/master-data/items"), ("inventory.measurements", "/master-data/items/{id:guid}/edit"),
            ("warehouse.warehouses", "/warehouse/warehouses"), ("warehouse.bins", "/warehouse/warehouses/{id:guid}/bins"), ("warehouse.allocations", "/warehouse/allocations"),
            ("wms.outbound", "/warehouse/work"), ("wms.picking", "/warehouse/work"), ("wms.cartons", "/warehouse/outbound/{id:guid}"), ("wms.execution-policy", "/warehouse/work"),
            ("gl.financial-books", "/finance/books"), ("gl.financial-books", "/finance/ledgers/{id:guid}"),
            ("gl.accounts", "/finance/accounts"), ("gl.journals", "/finance/journals"), ("gl.periods", "/finance/periods"), ("gl.period-history", "/finance/periods/{id:guid}"),
            ("payment-terms.definitions", "/settings/payment-terms"), ("sales.posting-settings", "/settings/sales-posting"), ("sales.tax-settings", "/settings/tax"),
            ("sales.freight-settings", "/settings/freight"), ("sales.ship-via", "/settings/ship-via"), ("sales.orders", "/sales/orders"),
            ("sales.schedules", "/order-to-cash/orders/{id:guid}"), ("sales.shipments", "/warehouse/orders/{id:guid}"),
            ("sales.tax-calculations", "/order-to-cash/orders/{id:guid}/charges"), ("sales.freight-calculations", "/order-to-cash/orders/{id:guid}/charges"),
            ("receivables.financial-settings", "/master-data/customers/{id:guid}/financial-settings"), ("receivables.invoices", "/order-to-cash/invoices"),
            ("receivables.receipts", "/order-to-cash/receipts"), ("receivables.order-finance", "/order-to-cash/orders/{id:guid}"),
            ("purchasing.posting-settings", "/settings/purchase-posting"), ("purchasing.invoice-charge-settings", "/settings/purchase-invoices"),
            ("purchasing.supplier-items", "/procure-to-pay/supplier-items"), ("purchasing.orders", "/purchasing/orders"),
            ("purchasing.schedules", "/procure-to-pay/orders/{id:guid}"), ("purchasing.receipts", "/warehouse/purchase-orders/{id:guid}"),
            ("payables.financial-settings", "/master-data/vendors/{id:guid}/financial-settings"), ("payables.invoices", "/procure-to-pay/invoices"),
            ("payables.payments", "/procure-to-pay/payments"), ("payables.order-finance", "/procure-to-pay/orders/{id:guid}"),
            ("stock.movements", "/warehouse/stock"), ("planning.proposals", "/planning/proposals"), ("edi.partners", "/edi/partners"), ("edi.documents", "/edi/inbox"), ("edi.transactions", "/edi/transactions/{id:guid}"), ("edi.partner-item-references", "/edi/partners/{partnerId:guid}/item-references/{id:guid?}"), ("edi.partner-location-references", "/edi/partners/{partnerId:guid}/location-references/{id:guid?}"),
            ("functional-design.definitions", "/functional-design"), ("functional-design.sessions", "/functional-design/{id:guid}"),
            ("functional-design.evidence", "/functional-design/{id:guid}"), ("onboarding.definitions", "/onboarding"), ("onboarding.progress", "/onboarding/{id:guid}"),
            ("configuration.entries", "/configuration"), ("email.settings", "/settings/email"), ("llm.connections", "/llm/providers"),
            ("llm.catalog", "/llm/models"), ("llm.approvals", "/llm/models/edit/{id:guid?}"), ("llm.profiles", "/llm/profiles")
        }) Ui(resource, route);


        Projection("planning.shortages", "cli", "planning shortages");
        Projection("planning.shortages", "ui", "/planning/shortages");
        Projection("planning.inventory", "cli", "planning inventory");
        Projection("planning.inventory", "ui", "/inventory");
        Projection("planning.atp", "ui", "/sales/orders/{id:guid}/edit");
        Projection("stock.on-hand", "cli", "stock on-hand");
        Projection("payables.statement", "cli", "ap vendor statement");
        Projection("receivables.statement", "cli", "ar customer statement");
        Projection("gl.balance", "cli", "gl account balance");
        Projection("gl.balance", "cli", "gl account ledger");
        Projection("gl.balance", "cli", "gl trial-balance");
        Projection("edi.purchase-preview", "ui", "/edi/purchase-orders/{id:guid}/x12", "x12");

        void Load(string resource, string[] fields, string notes)
        {
            foreach (var action in new[] { "validate", "preview", "run" })
                result.Add(B(resource, new(action, "data-loader", action == "run" ? "write" : "read", "trusted-local-admin", "data-load " + action,
                    "Version-1 JSON directory, not an HTTP upload. " + (action == "validate"
                        ? "Offline shape and dataset-contained reference validation only; no database, actor or target-state resolution. "
                        : "Requires an explicit migrated database. Modes: upsert (default), insert-only, update-only. Exact public-key matching; no renumbering or implicit deletion. Preview is advisory; run requires an audit actor, replans and commits atomically. Existing retry and unknown-commit-outcome rules apply. ") + notes,
                    Format: "json", FormatVersion: "1", Fields: Array.AsReadOnly(fields))));
        }
        Load("customers.customers", ["number", "name", "isActive", "contactName", "email", "phone"], "Omitted contact fields preserve; null clears. Input number identifies, not renumbers.");
        Load("vendors.vendors", ["number", "name", "isActive", "contactName", "email", "phone"], "Omitted contact fields preserve; null clears.");
        Load("inventory.items", ["number", "name", "description", "stockingUnit", "standardPrice"], "Stocking unit is immutable; no measurement profiles or balances.");
        Load("warehouse.warehouses", ["code", "name", "isActive", "address", "defaultBin"], "Address omission preserves; null clears. Nested bin references must resolve within their warehouse.");
        Load("warehouse.bins", ["bins[].code", "bins[].name", "bins[].isActive", "defaultBin"], "Nested under warehouse inputs; membership is immutable; active owned default required.");
        Load("gl.accounts", ["number", "name", "type", "isActive"], "Account type cannot change; no journal or opening-balance load.");
        Load("purchasing.supplier-items", ["vendorNumber", "itemNumber", "vendorItemNumber", "leadTimeDays", "unitPrice", "isPreferred"], "Vendor/item public keys must resolve; preference and eligibility use Purchasing rules.");
        Load("sales.posting-settings", ["orderToCash.receivables", "orderToCash.revenue", "orderToCash.cash", "orderToCash.shippingRevenue", "orderToCash.taxPayable"], "Active GL account numbers, role types/distinctness and shared Cash required; optional roles omitted are preserved; scope/host overrides apply.");
        Load("purchasing.posting-settings", ["procureToPay.inventory", "procureToPay.receivedNotInvoiced", "procureToPay.payables", "procureToPay.cash"], "GL public account numbers, not UUIDs; active/type/distinctness/Cash agreement required.");
        Load("purchasing.invoice-charge-settings", ["procureToPay.freightExpense", "procureToPay.purchaseTaxExpense"], "Optional expense-account mappings only; omission preserves; does not load unrelated charge policy.");
        Load("receivables.financial-settings", ["paymentTermCode", "creditLimit"], "Fields on customer inputs only; terms must already exist (not defined by this loader). Omission preserves; null rejected; new customers receive PREPAY/zero defaults.");
        Load("payables.financial-settings", ["paymentTermCode", "creditLimit"], "Fields on vendor inputs only; terms must already exist. Omission preserves; null rejected; new vendors receive PREPAY/zero defaults.");
        return result.AsReadOnly();
    }

    private static ResourceSurfaceBinding B(string resource, ResourceSurface surface) => new([resource], surface);
}
