using System.Collections.Frozen;

namespace DERP.Web.Navigation;

public abstract record NavigationTarget;
public sealed record PageTarget(string Page) : NavigationTarget;
public sealed record NamedRouteTarget(string Name) : NavigationTarget;
public sealed record NavigationDestination(string Id, string Label, string Category, NavigationTarget Target,
    string Description, string? Permission = null, string? Feature = null, string? ScreenKey = null,
    string? PageSection = null, string? RecordController = null);
public sealed record StarterGroup(string Name, IReadOnlyList<string> Destinations);
public sealed record StarterWorkspace(Guid Id, string Name, IReadOnlyList<StarterGroup> Groups);

/// <summary>Code owns destinations; shared workspaces reference only their stable IDs.</summary>
public sealed class NavigationCatalog
{
    private static NavigationDestination Page(string id, string label, string category, string page,
        string? section = null, string? permission = null, string? controller = null, string? screen = null) =>
        new(id, label, category, new PageTarget(page), $"Open {label.ToLowerInvariant()}.", permission,
            ScreenKey: screen, PageSection: section, RecordController: controller);

    public IReadOnlyList<NavigationDestination> All { get; } = Array.AsReadOnly(new[]
    {
        Page("overview", "Overview", "Workspace", "/Index"),
        Page("open-work", "Open Work", "Workspace", "/OpenWork"),
        Page("all-pages", "All pages", "Workspace", "/AllPages"),
        Page("settings", "Settings", "Configuration", "/Settings/Index"),
        Page("ledger", "Ledger overview", "General Ledger", "/Finance/Index"),
        Page("accounts", "Chart of accounts", "General Ledger", "/Finance/Accounts/Index", "/Finance/Accounts/"),
        Page("journals", "Journals", "General Ledger", "/Finance/Journals/Index", "/Finance/Journals/"),
        Page("trial-balance", "Trial balance", "General Ledger", "/Finance/TrialBalance"),
        Page("periods", "Accounting periods", "General Ledger", "/Finance/Periods/Index", "/Finance/Periods/"),
        Page("sales-orders", "Sales orders", "Sales & Receivables", "/Sales/Orders/Index", "/Sales/Orders/"),
        Page("sales-approvals", "Sales order approvals", "Sales & Receivables", "/Sales/Orders/Approvals"),
        Page("purchase-orders", "Purchase orders", "Purchasing & Payables", "/Purchasing/Orders/Index", "/Purchasing/Orders/"),
        Page("purchase-approvals", "Purchase order approvals", "Purchasing & Payables", "/Purchasing/Orders/Approvals"),
        Page("sales-process", "Sales order process workspace", "Sales & Receivables", "/OrderToCash/Orders/Index", "/OrderToCash/Orders/"),
        Page("customer-invoices", "Customer invoices", "Sales & Receivables", "/OrderToCash/Invoices/Index", "/OrderToCash/Invoices/"),
        Page("customer-receipts", "Customer receipts", "Sales & Receivables", "/OrderToCash/Receipts/Index", "/OrderToCash/Receipts/"),
        Page("purchase-process", "Purchase order process workspace", "Purchasing & Payables", "/ProcureToPay/Orders/Index", "/ProcureToPay/Orders/"),
        Page("vendor-invoices", "Vendor invoices", "Purchasing & Payables", "/ProcureToPay/Invoices/Index", "/ProcureToPay/Invoices/"),
        Page("vendor-payments", "Vendor payments", "Purchasing & Payables", "/ProcureToPay/Payments/Index", "/ProcureToPay/Payments/"),
        Page("inventory", "Inventory", "Inventory & Warehouse", "/Inventory/Index", "/Inventory/"),
        Page("proposals", "Purchase proposals", "Inventory & Warehouse", "/Planning/Proposals/Index", "/Planning/Proposals/"),
        Page("shortages", "Shortage inquiry", "Inventory & Warehouse", "/Planning/Shortages"),
        Page("vendor-items", "Vendor items and prices", "Purchasing & Payables", "/ProcureToPay/SupplierItems"),
        Page("warehouses", "Warehouses and bins", "Inventory & Warehouse", "/Warehouse/Warehouses/Index", "/Warehouse/Warehouses/", controller: "MasterRecords:Warehouse", screen: "warehouse.warehouses.detail"),
        Page("bin-stock", "Bin stock", "Inventory & Warehouse", "/Warehouse/Stock"),
        Page("allocations", "Allocations", "Inventory & Warehouse", "/Warehouse/Allocations"),
        Page("warehouse-work", "Warehouse execution", "Inventory & Warehouse", "/Warehouse/Work", "/Warehouse/Outbound/"),
        Page("customers", "Customers", "Shared masters", "/MasterData/Customers/Index", "/MasterData/Customers/", controller: "Customers", screen: "sales.customers.detail"),
        Page("vendors", "Vendors", "Shared masters", "/MasterData/Vendors/Index", "/MasterData/Vendors/", controller: "MasterRecords:Vendor", screen: "purchasing.vendors.detail"),
        Page("items", "Items", "Shared masters", "/MasterData/Items/Index", "/MasterData/Items/", controller: "MasterRecords:Item", screen: "inventory.items.detail"),
        Page("edi", "EDI setup", "EDI", "/Edi/Index"),
        Page("edi-partners", "Trading partners", "EDI", "/Edi/Partners/Index", "/Edi/Partners/"),
        Page("edi-upload", "Upload and view X12", "EDI", "/Edi/Upload", permission: "ViewEdiDocument"),
        Page("edi-documents", "X12 document support", "EDI", "/Edi/Documents"),
        Page("onboarding", "Company onboarding", "Setup", "/Onboarding/Index", "/Onboarding/"),
        Page("functional-design", "Functional design", "Setup", "/FunctionalDesign/Index", "/FunctionalDesign/"),
        Page("payment-terms", "Payment terms", "Configuration", "/Settings/PaymentTerms"),
        Page("sales-posting", "Sales posting accounts", "Configuration", "/Settings/SalesPosting"),
        Page("purchase-posting", "Purchasing posting accounts", "Configuration", "/Settings/PurchasePosting"),
        Page("purchase-invoices", "Purchase invoice settings", "Configuration", "/Settings/PurchaseInvoices"),
        Page("tax", "Tax settings", "Configuration", "/Settings/Tax"),
        Page("ship-via", "Ship Via", "Configuration", "/Settings/ShipVia"),
        Page("freight", "Freight settings", "Configuration", "/Settings/Freight"),
        Page("email", "Email settings", "Configuration", "/Settings/Email"),
        Page("llm", "LLM Settings", "Configuration", "/Llm/Index", "/Llm/"),
        Page("configuration", "Configuration", "Configuration", "/Configuration/Index", permission: "ReadConfiguration"),
        Page("screens", "Screen Management", "Configuration", "/ScreenManagement/Index", permission: "ReadScreenLayouts"),
        Page("workspaces", "Workspace navigation", "Configuration", "/Settings/Workspaces", permission: "ReadWorkspaceNavigation"),
        Page("modules", "Modules", "Documentation", "/Setup/Modules"),
        Page("erd", "ERD", "Documentation", "/Setup/Erd", "/Setup/Erd/"),
        Page("api", "API", "Documentation", "/Setup/Api"),
        Page("decision-graphs", "Decision graphs", "Learning", "/Setup/DecisionGraphs"),
        Page("roles", "ERP roles", "Learning", "/Setup/Roles")
    });
    private readonly FrozenDictionary<string, NavigationDestination> byId;
    public NavigationCatalog()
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
        new StarterWorkspace(Guid.Parse("44444444-4444-4444-8444-444444444444"), "Finance", [new("General Ledger", ["ledger", "accounts", "journals", "trial-balance", "periods"])]),
        new StarterWorkspace(Guid.Parse("55555555-5555-4555-8555-555555555555"), "Administration", [new("Setup", ["onboarding", "functional-design"]), new("EDI", ["edi", "edi-partners", "edi-upload", "edi-documents"]), new("Documentation", ["modules", "erd", "api"]), new("Learning", ["decision-graphs", "roles"])])
    });
}
