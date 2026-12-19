using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

public abstract record NavigationTarget;
public sealed record PageTarget(string Page) : NavigationTarget
{
    public IReadOnlyDictionary<string, string> RouteValues { get; init; } = FrozenDictionary<string, string>.Empty;
}
public sealed record NamedRouteTarget(string Name) : NavigationTarget;
public sealed record NavigationDestination(string Id, string Label, string Category, NavigationTarget Target,
    string Description, string? Permission = null, string? Feature = null, string? ScreenKey = null,
    string? PageSection = null, string? RecordController = null, string Module = "DERP.Host");
public sealed record StarterGroup(string Name, IReadOnlyList<string> Destinations);
public sealed record StarterWorkspace(Guid Id, string Name, IReadOnlyList<StarterGroup> Groups);

/// <summary>Code owns destinations; shared workspaces reference only their stable IDs.
/// Module identifies the capability owning a screen entry point, not the host assembly or authorization.
/// </summary>
public sealed class NavigationRegistry
{
    private static NavigationDestination Page(string id, string label, string category, string page,
        string? section = null, string? permission = null, string? controller = null, string? screen = null,
        string module = "DERP.Host") =>
        new(id, label, category, new PageTarget(page), $"Open {label.ToLowerInvariant()}.", permission,
            ScreenKey: screen, PageSection: section, RecordController: controller, Module: module);

    public IReadOnlyList<NavigationDestination> All { get; } = Array.AsReadOnly(new[]
    {
        Page("overview", "Overview", "Workspace", "/Index"),
        Page("open-work", "Open Work", "Workspace", "/OpenWork"),
        new("processes", "Processes", "Learning", new PageTarget("/Processes/Index"),
            "Explore optional guided business processes.", Feature: "processes", PageSection: "/Processes/", Module: "DERP.Processes"),
        Page("all-pages", "All pages", "Workspace", "/AllPages"),
        Page("settings", "Settings", "Configuration", "/Settings/Index"),
        Page("ledger", "General Accounting", "General Ledger", "/Finance/Index", module: "DERP.GL"),
        Page("financial-dimensions", "Financial dimensions", "General Ledger", "/Finance/Dimensions/Index", "/Finance/Dimensions/", module: "DERP.GL"),
        Page("income-statement", "Income statement", "General Ledger", "/Finance/IncomeStatement", module: "DERP.GL"),
        Page("balance-sheet", "Balance sheet", "General Ledger", "/Finance/BalanceSheet", module: "DERP.GL"),
        Page("general-ledger-detail", "General ledger detail", "General Ledger", "/Finance/GeneralLedger", module: "DERP.GL"),
        Page("accounts", "Chart of accounts", "General Ledger", "/Finance/Accounts/Index", "/Finance/Accounts/", module: "DERP.GL"),
        Page("journals", "Journals", "General Ledger", "/Finance/Journals/Index", "/Finance/Journals/", module: "DERP.GL"),
        Page("trial-balance", "Trial balance", "General Ledger", "/Finance/TrialBalance", module: "DERP.GL"),
        Page("financial-books", "Financial books", "General Ledger", "/Finance/Books/Index", "/Finance/Ledgers/", module: "DERP.GL"),
        Page("periods", "Accounting periods", "General Ledger", "/Finance/Periods/Index", "/Finance/Periods/", module: "DERP.GL"),
        Page("sales-orders", "Sales orders", "Sales & Receivables", "/Sales/Orders/Index", "/Sales/Orders/", module: "DERP.Sales"),
        Page("sales-approvals", "Sales order approvals", "Sales & Receivables", "/Sales/Orders/Approvals", module: "DERP.Sales"),
        Page("purchase-orders", "Purchase orders", "Purchasing & Payables", "/Purchasing/Orders/Index", "/Purchasing/Orders/", module: "DERP.Purchasing"),
        Page("purchase-approvals", "Purchase order approvals", "Purchasing & Payables", "/Purchasing/Orders/Approvals", module: "DERP.Purchasing"),
        Page("sales-process", "Sales order workspace", "Sales & Receivables", "/OrderToCash/Orders/Index", "/OrderToCash/Orders/", module: "DERP.SalesOperations"),
        Page("customer-invoices", "Customer invoices", "Sales & Receivables", "/OrderToCash/Invoices/Index", "/OrderToCash/Invoices/", module: "DERP.Receivables"),
        Page("customer-receipts", "Customer receipts", "Sales & Receivables", "/OrderToCash/Receipts/Index", "/OrderToCash/Receipts/", module: "DERP.Receivables"),
        Page("purchase-process", "Purchase order workspace", "Purchasing & Payables", "/ProcureToPay/Orders/Index", "/ProcureToPay/Orders/", module: "DERP.PurchasingOperations"),
        Page("vendor-invoices", "Vendor invoices", "Purchasing & Payables", "/ProcureToPay/Invoices/Index", "/ProcureToPay/Invoices/", module: "DERP.Payables"),
        Page("vendor-payments", "Vendor payments", "Purchasing & Payables", "/ProcureToPay/Payments/Index", "/ProcureToPay/Payments/", module: "DERP.Payables"),
        Page("inventory", "Inventory", "Inventory & Warehouse", "/Inventory/Index", "/Inventory/", module: "DERP.Planning"),
        Page("proposals", "Purchase proposals", "Inventory & Warehouse", "/Planning/Proposals/Index", "/Planning/Proposals/", module: "DERP.Planning"),
        Page("shortages", "Shortage inquiry", "Inventory & Warehouse", "/Planning/Shortages", module: "DERP.Planning"),
        Page("vendor-items", "Vendor items and prices", "Purchasing & Payables", "/ProcureToPay/SupplierItems", module: "DERP.PurchasingOperations"),
        Page("warehouses", "Warehouses and bins", "Inventory & Warehouse", "/Warehouse/Warehouses/Index", "/Warehouse/Warehouses/", controller: "MasterRecords:Warehouse", screen: "warehouse.warehouses.detail", module: "DERP.Warehouse"),
        Page("bin-stock", "Bin stock", "Inventory & Warehouse", "/Warehouse/Stock", module: "DERP.Stock"),
        Page("allocations", "Allocations", "Inventory & Warehouse", "/Warehouse/Allocations", module: "DERP.Warehouse"),
        Page("warehouse-work", "Warehouse execution", "Inventory & Warehouse", "/Warehouse/Work", "/Warehouse/Outbound/", module: "DERP.WarehouseManagement"),
        new("warehouse-interface-coverage", "Warehouse interface coverage", "Inventory & Warehouse",
            new PageTarget("/Setup/ModuleDetails")
            {
                RouteValues = new Dictionary<string, string> { ["key"] = "warehouse-execution", ["section"] = "interfaces" }.ToFrozenDictionary(StringComparer.Ordinal)
            }, "Inspect the registered interfaces for warehouse execution.", Permission: "modules.catalog.read", Module: "DERP.WarehouseManagement"),
        Page("customers", "Customers", "Shared masters", "/MasterData/Customers/Index", "/MasterData/Customers/", controller: "Customers", screen: "sales.customers.detail", module: "DERP.Customers"),
        Page("vendors", "Vendors", "Shared masters", "/MasterData/Vendors/Index", "/MasterData/Vendors/", controller: "MasterRecords:Vendor", screen: "purchasing.vendors.detail", module: "DERP.Vendors"),
        Page("items", "Items", "Shared masters", "/MasterData/Items/Index", "/MasterData/Items/", controller: "MasterRecords:Item", screen: "inventory.items.detail", module: "DERP.Inventory"),
        Page("edi", "EDI Management", "EDI", "/Edi/Index", permission: "ReadEdiDashboard", screen: "edi.management.workspace", module: "DERP.EdiIntegration"),
        Page("edi-attention", "EDI transactions requiring attention", "EDI", "/Edi/Attention", permission: "ReadEdiAttentionQueue", screen: "edi.management.attention", module: "DERP.EdiIntegration"),
        Page("edi-partners", "Trading partners", "EDI", "/Edi/Partners/Index", "/Edi/Partners/", module: "DERP.EdiIntegration"),
        Page("edi-upload", "Inspect X12", "EDI Tools", "/Edi/Upload", permission: "ViewEdiDocument", module: "DERP.EdiIntegration"),
        Page("edi-inbox", "Inbound document inbox", "EDI", "/Edi/Inbox", permission: "ListEdiDocuments", module: "DERP.EdiIntegration"),
        Page("edi-outbox", "Outbound document outbox", "EDI", "/Edi/Outbox", permission: "ListEdiDocuments", module: "DERP.EdiIntegration"),
        Page("edi-receive", "Receive EDI document", "EDI", "/Edi/Receive", permission: "ReceiveEdiDocument", module: "DERP.EdiIntegration"),
        Page("edi-documents", "X12 document support", "Documentation", "/Setup/X12DocumentSupport", module: "DERP.EdiIntegration"),
        Page("onboarding", "Company onboarding", "Setup", "/Onboarding/Index", "/Onboarding/", module: "DERP.Onboarding"),
        Page("functional-design", "Functional design", "Setup", "/FunctionalDesign/Index", "/FunctionalDesign/", module: "DERP.FunctionalDesign"),
        Page("payment-terms", "Payment terms", "Configuration", "/Settings/PaymentTerms", module: "DERP.PaymentTerms"),
        Page("sales-posting", "Sales posting accounts", "Configuration", "/Settings/SalesPosting", screen: "settings.sales-posting", module: "DERP.SalesOperations"),
        Page("purchase-posting", "Purchasing posting accounts", "Configuration", "/Settings/PurchasePosting", module: "DERP.PurchasingOperations"),
        Page("purchase-invoices", "Purchase invoice settings", "Configuration", "/Settings/PurchaseInvoices", module: "DERP.PurchasingOperations"),
        Page("tax", "Tax settings", "Configuration", "/Settings/Tax", module: "DERP.SalesOperations"),
        Page("ship-via", "Ship Via", "Configuration", "/Settings/ShipVia", module: "DERP.SalesOperations"),
        Page("freight", "Freight settings", "Configuration", "/Settings/Freight", module: "DERP.SalesOperations"),
        Page("fedex", "FedEx sandbox setup", "Configuration", "/Settings/FedEx", permission: "ReadConfiguration", module: "DERP.SalesOperations"),
        Page("email", "Email settings", "Configuration", "/Settings/Email", module: "DERP.Email"),
        Page("llm", "LLM Settings", "Configuration", "/Llm/Index", "/Llm/", module: "DERP.Llm"),
        Page("configuration", "Configuration", "Configuration", "/Configuration/Index", permission: "ReadConfiguration", module: "DERP.Configuration"),
        Page("system-administration", "System Administration", "System Administration", "/Administration/Index"),
        Page("runtime-administration", "Runtime Administration", "System Administration", "/Administration/Runtime/Index", "/Administration/Runtime/", permission: "runtime.instances.read", screen: "runtime.administration", module: "DERP.RuntimeManagement"),
        Page("database-administration", "Database Administration", "System Administration", "/Administration/Database/Index", permission: "database.read-health", screen: "database.overview", module: "DERP.DatabaseAdministration"),
        Page("database-activity", "Activity", "Database Administration", "/Administration/Database/Activity", permission: "database.read-activity", screen: "database.activity", module: "DERP.DatabaseAdministration"),
        Page("database-queries", "Query Performance", "Database Administration", "/Administration/Database/Queries", permission: "database.read-queries", screen: "database.query-performance", module: "DERP.DatabaseAdministration"),
        Page("database-locks", "Locks & Blocking", "Database Administration", "/Administration/Database/Locks", permission: "database.read-activity", screen: "database.locks", module: "DERP.DatabaseAdministration"),
        Page("database-storage", "Storage", "Database Administration", "/Administration/Database/Storage", permission: "database.read-catalog", screen: "database.storage", module: "DERP.DatabaseAdministration"),
        Page("database-migrations", "Migrations", "Database Administration", "/Administration/Database/Migrations", permission: "database.read-catalog", screen: "database.migrations", module: "DERP.DatabaseAdministration"),
        Page("database-extensions", "Extensions", "Database Administration", "/Administration/Database/Extensions", permission: "database.read-catalog", screen: "database.extensions", module: "DERP.DatabaseAdministration"),
        Page("events", "Events Administration", "System Administration", "/Events/Index", "/Events/", permission: "events.catalog.read", screen: "events.workspace", module: "DERP.EventManagement"),
        Page("ui", "User interface management", "Configuration", "/Ui/Index", module: "DERP.UserInterfaceManagement"),
        Page("ui-capabilities", "UI capability explorer", "Configuration", "/ScreenManagement/Capabilities", permission: "ReadScreenLayouts", module: "DERP.UserInterfaceManagement"),
        Page("screens", "Screen Management", "Configuration", "/ScreenManagement/Index", permission: "ReadScreenLayouts", module: "DERP.UserInterfaceManagement"),
        Page("screen-templates", "Screen templates", "Configuration", "/ScreenManagement/Templates", permission: "ReadScreenLayouts", module: "DERP.UserInterfaceManagement"),
        Page("widgets", "Widget registry", "Configuration", "/WidgetManagement/Index", permission: "ReadScreenLayouts", module: "DERP.UserInterfaceManagement"),
        Page("workspaces", "Workspace navigation", "Configuration", "/Settings/Workspaces", permission: "ReadWorkspaceNavigation", module: "DERP.UserInterfaceManagement"),
        Page("work-as-roles", "Work as roles", "Configuration", "/Settings/Roles", permission: "ReadWorkspaceNavigation", module: "DERP.UserInterfaceManagement"),
        Page("documentation", "Documentation", "Documentation", "/Setup/Documentation"),
        Page("process-reference", "Business process library", "Documentation", "/Setup/Processes", module: "DERP.Processes"),
        Page("modules", "Module reference", "Documentation", "/Setup/Modules", "/Setup/Modules"),
        Page("business-capabilities", "Business capabilities", "Documentation", "/Setup/Capabilities", permission: "modules.catalog.read", module: "DERP.ModuleManagement"),
        Page("database-reference", "Database reference", "Documentation", "/Setup/Database"),
        Page("erd", "Database ERD", "Documentation", "/Setup/Erd", "/Setup/Erd/"),
        Page("api", "API reference", "Documentation", "/Setup/Api"),
        Page("cli", "CLI reference", "Documentation", "/Setup/Cli"),
        Page("mcp", "MCP reference", "Documentation", "/Setup/Mcp"),
        Page("learning-home", "Learning", "Learning", "/Learning/Index"),
        Page("learning", "Business guides", "Learning", "/Learn/Index", "/Learn/"),
        Page("glossary", "Glossary", "Learning", "/Learn/Glossary"),
        Page("decision-graphs", "Decision graphs", "Learning", "/Setup/DecisionGraphs"),
        Page("roles", "ERP roles", "Learning", "/Setup/Roles")
    });
    private readonly FrozenDictionary<string, NavigationDestination> byId;
    public NavigationRegistry()
    {
        if (All.Any(d => !System.Text.RegularExpressions.Regex.IsMatch(d.Id, "^[a-z][a-z0-9-]{0,79}$") || string.IsNullOrWhiteSpace(d.Label)
            || d.Target is PageTarget p && (!p.Page.StartsWith('/') || p.Page.Contains('?') || p.Page.Contains('{'))
            || d.Target is NamedRouteTarget r && string.IsNullOrWhiteSpace(r.Name)))
            throw new ArgumentException("Navigation destinations require stable IDs, labels and typed context-free targets.");
        byId = All.ToFrozenDictionary(d => d.Id, StringComparer.Ordinal);
        if (Starters.SelectMany(w => w.Groups).SelectMany(g => g.Destinations).Any(id => !byId.ContainsKey(id)))
            throw new ArgumentException("Starter workspace references an unknown destination.");
    }
    public NavigationDestination? Find(string id) => byId.GetValueOrDefault(id);
    public static readonly Guid SalesWorkspaceId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public IReadOnlyList<StarterWorkspace> Starters { get; } = Array.AsReadOnly(new[]
    {
        new StarterWorkspace(SalesWorkspaceId, "Sales & Receivables", [new("Sales", ["sales-orders", "sales-approvals", "sales-process"]), new("Receivables", ["customer-invoices", "customer-receipts"]), new("Masters", ["customers"])]),
        new StarterWorkspace(Guid.Parse("22222222-2222-4222-8222-222222222222"), "Purchasing & Payables", [new("Purchasing", ["purchase-orders", "purchase-approvals", "purchase-process"]), new("Payables", ["vendor-invoices", "vendor-payments"]), new("Masters", ["vendors", "vendor-items"])]),
        new StarterWorkspace(Guid.Parse("33333333-3333-4333-8333-333333333333"), "Inventory & Warehouse", [new("Planning", ["inventory", "items", "proposals", "shortages"]), new("Warehouse", ["warehouses", "bin-stock", "allocations", "warehouse-work"])]),
        new StarterWorkspace(Guid.Parse("44444444-4444-4444-8444-444444444444"), "Finance", [new("General Accounting", ["ledger", "financial-books", "accounts", "journals", "financial-dimensions", "trial-balance", "income-statement", "balance-sheet", "general-ledger-detail", "periods"])]),
        new StarterWorkspace(Guid.Parse("66666666-6666-4666-8666-666666666666"), "EDI Management", [new("Documents", ["edi", "edi-inbox", "edi-outbox", "edi-receive", "edi-attention"]), new("Configuration", ["edi-partners"]), new("EDI Tools", ["edi-upload"])]),
        new StarterWorkspace(Guid.Parse("77777777-7777-4777-8777-777777777777"), "Database Administration",
            [new("System Administration", ["database-administration", "database-activity", "database-queries", "database-locks", "database-storage", "database-migrations", "database-extensions"])]),
        new StarterWorkspace(Guid.Parse("55555555-5555-4555-8555-555555555555"), "Administration", [new("Setup", ["onboarding", "functional-design"]), new("EDI", ["edi", "edi-inbox", "edi-outbox", "edi-attention", "edi-receive", "edi-partners"]), new("EDI Tools", ["edi-upload"]), new("System Administration", ["system-administration", "runtime-administration", "events", "database-administration"]), new("Documentation", ["modules", "database-reference", "api", "edi-documents"]), new("Learning", ["learning", "glossary", "decision-graphs", "roles"])])
    });
}
