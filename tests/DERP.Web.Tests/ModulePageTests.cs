using DERP.Web.Pages.Setup;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class ModulePageTests
{
    [Test]
    public void Csharp_catalog_contains_owner_descriptions_and_declared_dependencies_including_supporting_modules()
    {
        var modules = ModuleCatalog.Current;
        Assert.That(modules, Has.Count.EqualTo(38)); // Includes Database Administration.
        Assert.That(modules.Select(module => module.Name), Is.Unique);
        Assert.That(modules.Select(module => module.Key), Is.Unique);
        Assert.That(modules.All(module => !string.IsNullOrWhiteSpace(module.Key)), Is.True);
        Assert.That(modules.All(module => !string.IsNullOrWhiteSpace(module.Description)), Is.True);
        Assert.That(modules.Single(module => module.Name == "DERP.Sales").Dependencies, Is.EqualTo(new[] { "DERP.Data" }));
        Assert.That(modules.Single(module => module.Name == "DERP.IAM").Category, Is.EqualTo("platform"));
        Assert.That(modules.Single(module => module.Name == "DERP.Data").Description,
            Is.EqualTo("Common PostgreSQL and EF Core infrastructure, auditing and optimistic concurrency."));
        Assert.That(modules.SelectMany(module => module.Dependencies).Except(modules.Select(module => module.Name)), Is.Empty);
    }

    [Test]
    public void Six_subsystems_group_all_operational_modules_without_reclassifying_processes_or_supporting_modules()
    {
        var expected = new Dictionary<string, string[]>
        {
            ["oms"] = ["DERP.Sales"],
            ["wms"] = ["DERP.Stock", "DERP.Warehouse", "DERP.WarehouseManagement"],
            ["fms"] = ["DERP.GL", "DERP.Payables", "DERP.PaymentTerms", "DERP.Receivables"],
            ["pms"] = ["DERP.Purchasing"],
            ["ims"] = ["DERP.Inventory", "DERP.Planning"],
            ["mdm"] = ["DERP.Customers", "DERP.Vendors"]
        };
        var operational = ModuleCatalog.Current.Where(module => module.Subsystem is not null).ToArray();
        Assert.That(operational, Has.Length.EqualTo(13));
        Assert.That(operational.All(module => module.Category == "subsystems"), Is.True);
        Assert.That(operational.Select(module => module.Subsystem!.Key).Distinct(), Is.EquivalentTo(expected.Keys));
        foreach (var (key, modules) in expected)
            Assert.That(operational.Where(module => module.Subsystem!.Key == key).Select(module => module.Name), Is.EquivalentTo(modules));
        var execution = operational.Single(module => module.Name == "DERP.WarehouseManagement");
        Assert.That(execution.Key, Is.EqualTo("warehouse-execution"));
        Assert.That(execution.Subsystem!.Name, Is.EqualTo("Warehouse Management System"));
        Assert.That(execution.Dependencies, Does.Contain("DERP.SalesOperations"), "Preserve the documented transaction-boundary exception.");
        Assert.That(operational.Single(module => module.Name == "DERP.Stock").Dependencies, Does.Contain("DERP.Inventory"));
        Assert.That(operational.Single(module => module.Name == "DERP.Planning").Dependencies, Does.Contain("DERP.PurchasingOperations"));
        var process = ModuleCatalog.Current.Single(module => module.Name == "DERP.SalesOperations");
        Assert.That(process.Category, Is.EqualTo("operations"));
        Assert.That(ModuleCatalog.Current.Single(module => module.Name == "DERP.Processes").Category, Is.EqualTo("processes"));
        Assert.That(process.Subsystem, Is.Null);
        Assert.That(ModuleCatalog.Current.Where(module => module.Category != "subsystems").All(module => module.Subsystem is null), Is.True);
        var graph = ModuleCatalog.ToMermaid(ModuleCatalog.Select(false));
        Assert.That(graph, Does.Contain("[\"Warehouse Management System\"]").And.Contain("DERP.WarehouseManagement"));
        Assert.That(graph, Does.Not.Contain("[\"subsystems\"]"));
    }

    [Test]
    public void Directory_puts_all_subsystems_before_support_groups_without_changing_catalog_or_graph_order()
    {
        var modules = ModuleCatalog.Select(true);
        var original = modules.Select(module => module.Name).ToArray();
        var groups = ModuleCatalog.DirectoryGroups(modules.Reverse().ToArray());
        Assert.That(groups.Take(6).All(group => group.IsSubsystem), Is.True);
        Assert.That(groups.Skip(6).All(group => !group.IsSubsystem), Is.True);
        Assert.That(groups.Take(6).Select(group => group.Key), Is.EqualTo(new[] { "fms", "ims", "mdm", "oms", "pms", "wms" }));
        Assert.That(groups.Single(group => group.Key == "wms").Modules.Select(module => module.Name),
            Is.EqualTo(new[] { "DERP.Stock", "DERP.Warehouse", "DERP.WarehouseManagement" }));
        Assert.That(groups.SelectMany(group => group.Modules).Select(module => module.Name), Is.EquivalentTo(original));
        Assert.That(modules.Select(module => module.Name), Is.EqualTo(original));
    }

    [Test]
    public void Default_view_excludes_hosts_and_mermaid_contains_only_declared_edges()
    {
        Assert.That(ModuleCatalog.Select(false).Any(module => module.Category == "hosts"), Is.False);
        Assert.That(ModuleCatalog.Select(true).Any(module => module.Name == "DERP.Host"), Is.True);
        var diagram = ModuleCatalog.ToMermaid([
            new("DERP.A", "A", "business", ["DERP.B"]),
            new("DERP.B", "B", "platform", ["DERP.C"]),
            new("DERP.C", "C", "platform", [])
        ]);
        Assert.That(diagram, Does.StartWith("flowchart LR").And.Contain("m0 --> m1").And.Contain("m1 --> m2")
            .And.Not.Contain("m0 --> m2").And.Contain("subgraph g1[\"platform\"]"));
    }

    [Test]
    public void Screen_ownership_references_known_modules_without_inferring_from_route_or_category()
    {
        var catalog = new DERP.UserInterfaceManagement.NavigationRegistry();
        Assert.That(catalog.All.Select(screen => screen.Module).Except(ModuleCatalog.Current.Select(module => module.Name)), Is.Empty);
        Assert.That(catalog.All.Where(screen => screen.Module == "DERP.GL").Select(screen => screen.Id),
            Is.EquivalentTo(new[] { "ledger", "accounts", "journals", "trial-balance", "financial-books", "periods", "financial-dimensions", "income-statement", "balance-sheet", "general-ledger-detail" }));
        Assert.That(catalog.Find("customers")!.Module, Is.EqualTo("DERP.Customers"));
        Assert.That(catalog.Find("customer-invoices")!.Module, Is.EqualTo("DERP.Receivables"));
        Assert.That(catalog.Find("sales-process")!.Module, Is.EqualTo("DERP.SalesOperations"));
        Assert.That(catalog.Find("screens")!.Module, Is.EqualTo("DERP.UserInterfaceManagement"));
        Assert.That(catalog.Find("overview")!.Module, Is.EqualTo("DERP.Host"));
    }

    [Test]
    public async Task Every_module_and_subsystem_has_linked_details_without_javascript()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var directory = await client.GetStringAsync("/documentation/modules?includeHosts=true");
        foreach (var module in ModuleCatalog.Current)
        {
            var url = $"/documentation/modules/{module.Key}";
            Assert.That(directory, Does.Contain($"href=\"{url}?includeHosts=true\""));
            var detail = await client.GetStringAsync(url);
            Assert.That(detail, Does.Contain(module.Name).And.Contain("Module sections")
                .And.Contain("CLI commands").And.Contain("Used by")
                .And.Not.Contain("Contributed screens").And.Not.Contain("Contributed widgets"));
        }
        const string subsystemIndex = "/documentation/subsystems?includeHosts=true";
        var subsystems = await client.GetStringAsync(subsystemIndex);
        Assert.That(directory, Does.Contain($"href=\"{subsystemIndex}\">Browse subsystems</a>"));
        Assert.That(subsystems, Does.Contain("<h1>Subsystems</h1>").And.Not.Contain("DERP.Host"));
        foreach (var subsystem in ModuleCatalog.DirectoryGroups(ModuleCatalog.Select(false)).Where(group => group.IsSubsystem))
        {
            var url = $"/documentation/subsystems/{subsystem.Key}";
            Assert.That(subsystems, Does.Contain($"href=\"{url}?includeHosts=true\">{subsystem.Name}</a>"));
            var header = System.Text.RegularExpressions.Regex.Match(directory,
                $"<details[^>]*id=\"module-category-{subsystem.Key}\"[^>]*>\\s*<summary[^>]*>.*?</summary>",
                System.Text.RegularExpressions.RegexOptions.Singleline).Value;
            Assert.That(header, Does.Contain($"href=\"{url}?includeHosts=true\"")
                .And.Contain($"aria-label=\"View {subsystem.Name} details\"").And.Contain("<svg aria-hidden=\"true\""));
            var detail = await client.GetStringAsync(url + "?includeHosts=true");
            Assert.That(detail, Does.Contain($"<h1>{subsystem.Name}</h1>")
                .And.Contain($"href=\"{subsystemIndex}\">Subsystems</a>")
                .And.Contain($"aria-current=\"page\">{subsystem.Name}</li>"));
            foreach (var module in subsystem.Modules)
                Assert.That(detail, Does.Contain($"href=\"/documentation/modules/{module.Key}?includeHosts=true\""));
        }
        var events = await client.GetStringAsync("/documentation/modules/event-management/operations");
        Assert.That(events, Does.Contain("<h1>Event Management</h1>").And.Contain("Public operations"));
        var stock = await client.GetStringAsync("/documentation/modules/stock?includeHosts=true");
        Assert.That(stock, Does.Contain($"href=\"{subsystemIndex}\">Subsystems</a>")
            .And.Contain("href=\"/documentation/subsystems/wms?includeHosts=true\"")
            .And.Contain("href=\"/documentation/modules/inventory?includeHosts=true\""));
        foreach (var url in new[] { "/documentation/modules/unknown", "/documentation/subsystems/unknown", "/documentation/subsystems/platform" })
        {
            using var response = await client.GetAsync(url);
            Assert.That(response.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.NotFound));
        }
    }

    [Test]
    public async Task Module_sections_show_only_the_selected_inventory_and_cli_commands_use_owner_roots()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var overview = await client.GetStringAsync("/documentation/modules/general-ledger?includeHosts=true");
        Assert.That(overview, Does.Contain("Used by").And.Contain("Declared dependencies")
            .And.Contain("/documentation/modules/general-ledger/cli?includeHosts=true")
            .And.Not.Contain("mise run cli --"));
        var screens = await client.GetStringAsync("/documentation/modules/general-ledger/screens");
        Assert.That(screens, Does.Contain("Contributed screens").And.Contain("Chart of accounts")
            .And.Not.Contain("Used by").And.Not.Contain("Contributed widgets"));
        var widgets = await client.GetStringAsync("/documentation/modules/customers/widgets");
        Assert.That(widgets, Does.Contain("Contributed widgets").And.Contain("sales.customer-details")
            .And.Not.Contain("Contributed screens"));
        var cli = await client.GetStringAsync("/documentation/modules/general-ledger/cli");
        Assert.That(cli, Does.Contain("account list").And.Contain("journal list")
            .And.Contain("mise run cli -- gl account list --help").And.Not.Contain("customer list")
            .And.Not.Contain("Used by"));
        foreach (var section in new[] { "events", "resources", "permissions" })
        {
            var html = await client.GetStringAsync($"/documentation/modules/general-ledger/{section}");
            Assert.That(html, Does.Not.Contain("Used by").And.Not.Contain("Contributed screens"));
        }
        var empty = await client.GetStringAsync("/documentation/modules/data/cli");
        Assert.That(empty, Does.Contain("No registered CLI commands for this module."));
        using var invalid = await client.GetAsync("/documentation/modules/general-ledger/unknown");
        Assert.That(invalid.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Directory_summarizes_operations_and_the_linked_inventory_supports_search()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        const string url = "/documentation/modules/general-ledger/operations";
        const string post = "fms.general-ledger.journal-maintenance.post";
        const string trialBalance = "fms.general-ledger.gl-reports.trial-balance";
        var directory = await client.GetStringAsync("/documentation/modules?includeHosts=true");
        var operations = DERP.ModuleDeclarations.GLPublicSurface.Operations;
        Assert.That(directory, Does.Contain($"href=\"{url}?includeHosts=true\"")
            .And.Contain($"Public operations ({operations.Count}) for DERP.GL").And.Not.Contain(post).And.Not.Contain(trialBalance));

        var inventory = await client.GetStringAsync(url);
        Assert.That(inventory, Does.Contain("<h3>Commands (").And.Contain("<h3>Queries (")
            .And.Contain($"action=\"{url}\"").And.Contain($"{operations.Count} of {operations.Count} operations shown."));
        foreach (var operation in operations)
            Assert.That(inventory, Does.Contain($"id=\"operation-{operation.Id}\""));

        var filtered = await client.GetStringAsync(url + "?includeHosts=true&q=JOURNAL-MAINTENANCE.POST");
        Assert.That(filtered, Does.Contain($"id=\"operation-{post}\"").And.Not.Contain(trialBalance)
            .And.Contain("1 of ").And.Contain("name=\"includeHosts\" value=\"true\"")
            .And.Contain($"href=\"{url}?includeHosts=true\">Clear search</a>"));
        var empty = await client.GetStringAsync(url + "?q=not-an-operation");
        Assert.That(empty, Does.Contain("No operations match your search.").And.Not.Contain(post));
    }

    [Test]
    public async Task Interface_report_is_directly_linked_and_shows_server_evidence_without_claiming_cli_verification()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        const string module = "/documentation/modules/warehouse-execution";
        var overview = await client.GetStringAsync(module + "?includeHosts=true");
        Assert.That(overview, Does.Contain($"href=\"{module}/interfaces?includeHosts=true\">Interfaces</a>")
            .And.Not.Contain("Operation interface matrix"));

        var subsystem = await client.GetStringAsync("/documentation/subsystems/wms?includeHosts=true");
        Assert.That(subsystem, Does.Contain($"href=\"{module}/interfaces?includeHosts=true\"")
            .And.Contain("aria-label=\"Interface coverage for WarehouseManagement\"")
            .And.Contain("class=\"subsystem-shortcut-hint\" aria-hidden=\"true\">Interface coverage</span>"));

        var html = await client.GetStringAsync(module + "/interfaces?includeHosts=true");
        Assert.That(html, Does.Contain("Interfaces</a>").And.Contain("<h2 id=\"module-interfaces-heading\">Interface coverage</h2>")
            .And.Contain("2 of 2 assessed required pairs supported").And.Contain("1 required but unassessed")
            .And.Contain("wms.warehouse-execution.confirm-pick")
            .And.Contain("POST /api/wms/warehouse/outbound/{id:guid}/confirm-pick")
            .And.Contain("POST /warehouse/outbound/{id:guid} (Input.Action=Confirm)")
            .And.Contain("<strong>Unassessed</strong>").And.Contain("<strong>Excluded</strong>")
            .And.Contain("derp modules show warehouse-execution")
            .And.Contain($"href=\"{module}/cli?includeHosts=true\"")
            .And.Not.Contain("warehouse-work confirm-pick").And.Not.Contain("Used by"));
        Assert.That(await client.GetStringAsync("/documentation/modules/warehouse-execution/operations"),
            Does.Not.Contain("Operation interface matrix"));

        foreach (var key in new[] { "unknown", "derp-cli" })
        {
            using var missing = await client.GetAsync($"/documentation/modules/{key}/interfaces");
            Assert.That(missing.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.NotFound));
        }
    }

    [Test]
    public async Task Page_lists_descriptions_dependencies_and_optional_hosts_without_javascript()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["Processes:Enabled"] = "false" });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=setup");
        var html = await client.GetStringAsync("/documentation/modules");
        Assert.That(html, Does.Contain("<h1>Module reference</h1>").And.Contain("Module directory")
            .And.Contain("DERP.IAM").And.Contain("href=\"/documentation/modules/data\"")
            .And.Not.Contain("modules-source").And.Contain("/dist/modules.js")
            .And.Contain("href=\"/documentation/modules/graph\"")
            .And.Contain("Warehouse Management System").And.Contain("module-category-wms")
            .And.Contain("warehouse-execution").And.Contain("Order Management System")
            .And.Contain("aria-current=\"page\"").And.Not.Contain("id=\"DERP.Host\""));
        Assert.That(html, Does.Contain("<details class=\"module-category\"").And.Contain("<summary class=\"module-category-header\">")
            .And.Contain("Subsystems").And.Contain("Supporting modules").And.Contain("Collapse all groups"));
        Assert.That(html.IndexOf("id=\"module-category-wms\"", StringComparison.Ordinal),
            Is.LessThan(html.IndexOf("id=\"module-category-platform\"", StringComparison.Ordinal)));
        string Entry(string name)
        {
            var start = html.IndexOf($"<article id=\"{name}\"", StringComparison.Ordinal);
            return html[start..html.IndexOf("</article>", start, StringComparison.Ordinal)];
        }
        Assert.That(Entry("DERP.GL"), Does.Contain("Contributed screens").And.Contain("Chart of accounts")
            .And.Contain("href=\"/finance/accounts\"").And.Contain("Trial balance").And.Not.Contain("Sales orders"));
        Assert.That(Entry("DERP.Customers"), Does.Contain("href=\"/master-data/customers\""));
        Assert.That(Entry("DERP.Data"), Does.Contain("No registered screen entry points available.").And.Contain("No registered widgets."));
        Assert.That(Entry("DERP.Customers"), Does.Contain("Contributed widgets").And.Contain("sales.customer-details")
            .And.Not.Contain("sales.customer-open-orders").And.Not.Contain("receivables.customer-terms"));
        Assert.That(Entry("DERP.Sales"), Does.Contain("sales.customer-open-orders").And.Not.Contain("sales.customer-details"));
        Assert.That(Entry("DERP.Receivables"), Does.Contain("receivables.customer-terms").And.Contain("ReadCustomerFinancialSettings"));
        Assert.That(Entry("DERP.Vendors"), Does.Contain("purchasing.vendor-details"));
        Assert.That(Entry("DERP.Inventory"), Does.Contain("inventory.item-details"));
        Assert.That(Entry("DERP.Warehouse"), Does.Contain("warehouse.warehouse-details"));
        var widgets = factory.Services.GetRequiredService<WidgetRegistry>().All;
        Assert.That(widgets.Select(w => w.Module).Except(ModuleCatalog.Current.Select(m => m.Name)), Is.Empty);
        Assert.That(widgets.Select(w => w.Key), Is.Unique);
        foreach (var widget in widgets)
            Assert.That(Entry(widget.Module), Does.Contain($"data-widget-definition=\"{widget.Key}\""));
        Assert.That(Entry("DERP.Processes"), Does.Contain("processes.otc.orientation").And.Contain("processes.ptp.orientation").And.Contain("Disabled"));
        var graph = await client.GetStringAsync("/documentation/modules/graph?includeHosts=true");
        Assert.That(graph, Does.Contain("id=\"modules-source\"").And.Contain("DERP.Host").And.Not.Contain("id=\"modules-list\"")
            .And.Contain("href=\"/documentation/modules?includeHosts=true\""));
        var all = await client.GetStringAsync("/documentation/modules?includeHosts=true");
        Assert.That(all, Does.Contain("id=\"DERP.Host\"").And.Contain("id=\"DERP.CLI\"")
            .And.Contain("id=\"DERP.Migrations\""));
    }
}
