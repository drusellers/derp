using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Tests;

public sealed class NavigationRegistryTests
{
    [Test]
    public void Catalog_covers_the_previous_sidebar_and_starters_use_only_known_destinations()
    {
        var catalog = new NavigationRegistry();
        // Includes fixed Settings/Documentation footer destinations and the operational workspaces.
        Assert.That(catalog.All.Count, Is.EqualTo(89));
        var previousPages = new[]
        {
            "/Index",
            "/Edi/Inbox", "/Edi/Receive", "/Edi/Outbox", "/Edi/Attention",
            "/Administration/Index",
            "/Administration/Runtime/Index",
            "/Administration/Database/Index", "/Administration/Database/Activity", "/Administration/Database/Queries",
            "/Administration/Database/Locks", "/Administration/Database/Storage", "/Administration/Database/Migrations", "/Administration/Database/Extensions",
            "/OpenWork",
            "/Events/Index",
            "/Finance/Index",
            "/Finance/Dimensions/Index", "/Finance/IncomeStatement", "/Finance/BalanceSheet", "/Finance/GeneralLedger",
            "/Finance/Accounts/Index",
            "/Finance/Journals/Index",
            "/Finance/TrialBalance",
            "/Finance/Books/Index",
            "/Finance/Periods/Index",
            "/Sales/Orders/Index",
            "/Sales/Orders/Approvals",
            "/Purchasing/Orders/Index",
            "/Purchasing/Orders/Approvals",
            "/OrderToCash/Orders/Index",
            "/OrderToCash/Invoices/Index",
            "/OrderToCash/Receipts/Index",
            "/ProcureToPay/Orders/Index",
            "/ProcureToPay/Invoices/Index",
            "/ProcureToPay/Payments/Index",
            "/Inventory/Index",
            "/Planning/Proposals/Index",
            "/Planning/Shortages",
            "/ProcureToPay/SupplierItems",
            "/Warehouse/Warehouses/Index",
            "/Warehouse/Stock",
            "/Warehouse/Allocations",
            "/Warehouse/Work",
            "/MasterData/Customers/Index",
            "/MasterData/Vendors/Index",
            "/MasterData/Items/Index",
            "/Edi/Index",
            "/Edi/Partners/Index",
            "/Edi/Upload",
            "/Setup/X12DocumentSupport",
            "/Onboarding/Index",
            "/FunctionalDesign/Index",
            "/Settings/PaymentTerms",
            "/Settings/SalesPosting",
            "/Settings/PurchasePosting",
            "/Settings/PurchaseInvoices",
            "/Settings/Tax",
            "/Settings/ShipVia",
            "/Settings/Freight",
            "/Settings/FedEx",
            "/Settings/Email",
            "/Settings/Roles",
            "/Llm/Index",
            "/Configuration/Index",
            "/ScreenManagement/Index",
            "/Setup/Documentation",
            "/Setup/Processes",
            "/Setup/Modules",
            "/Setup/Database",
            "/Setup/Erd",
            "/Setup/Api",
            "/Setup/Cli",
            "/Setup/Mcp",
            "/Setup/DecisionGraphs",
            "/Setup/Roles"
        };
        Assert.That(catalog.All.Where(d => d.Id is not ("all-pages" or "settings" or "workspaces" or "processes" or "ui" or "ui-capabilities" or "screen-templates" or "widgets" or "learning-home" or "learning" or "glossary" or "warehouse-interface-coverage" or "business-capabilities"))
            .Select(d => ((PageTarget)d.Target).Page), Is.EquivalentTo(previousPages));
        Assert.That(catalog.All.Select(d => d.Id).Distinct().Count(), Is.EqualTo(catalog.All.Count));
        Assert.That(catalog.Starters, Has.Count.EqualTo(7));
        foreach (var workspace in catalog.Starters)
        {
            var ids = workspace.Groups.SelectMany(g => g.Destinations).ToArray();
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
            Assert.That(ids.All(id => catalog.Find(id) is not null), Is.True);
        }
        foreach (var id in new[] { "sales-orders", "sales-process", "purchase-orders", "purchase-process" })
            Assert.That(catalog.Find(id), Is.Not.Null);
        Assert.That(catalog.Find("sales-orders")!.Label, Is.Not.EqualTo(catalog.Find("sales-process")!.Label));
        Assert.That(catalog.Find("customers")!.ScreenKey, Is.EqualTo("sales.customers.detail"));
        Assert.That(catalog.Find("journals")!.ScreenKey, Is.Null);
        Assert.That(catalog.Find("api")!.Label, Is.EqualTo("API reference"));
        Assert.That(catalog.Find("modules")!.Label, Is.EqualTo("Module reference"));
        Assert.That(catalog.Find("events")!.Label, Is.EqualTo("Events Administration"));
    }
}
