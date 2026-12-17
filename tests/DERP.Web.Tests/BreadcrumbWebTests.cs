using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Directory_and_reference_breadcrumbs_use_the_workspace_bar()
    {
        foreach (var path in new[]
        {
            "/ui", "/ui/screens?Search=&ViewKind=Configurable&Technology=", "/ui/screens/sales.customers.detail",
            "/ui/templates", "/ui/capabilities", "/ui/widgets", "/ui/widgets/sales.customer-details",
            "/ui/screens/customers.list/layout", "/master-data/customers", "/master-data/vendors", "/master-data/items",
            "/warehouse/warehouses", "/sales/orders", "/sales/orders/approvals", "/settings/roles",
            "/documentation/modules/stock?includeHosts=true", "/documentation/subsystems/wms?includeHosts=true",
        })
        {
            AssertWorkspaceBreadcrumb(await Get(path), path);
        }
    }

    [Test]
    public async Task Record_documents_and_layout_editors_use_the_workspace_bar()
    {
        const string customerNumber = "BREADCRUMB-CUSTOMER";
        var customer = CustomerTabPath(await Master("customers", customerNumber, "Breadcrumb customer"));
        var vendorId = WarehousePathId(await Master("vendors", null, "Breadcrumb vendor"));
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = customerNumber, ["Input.Date"] = "2026-01-15",
        });
        var order = "/sales/orders/" + sale.Split('/').Last();

        foreach (var path in new[]
        {
            customer, customer + "/layout", $"/master-data/vendors/{vendorId}",
            $"/ui/screens/purchasing.vendors.detail/records/{vendorId}/layout", order, order + "/edit",
        })
        {
            AssertWorkspaceBreadcrumb(await Get(path), path);
        }
    }

    [Test]
    public async Task Purchasing_and_cash_workspaces_put_document_ancestry_in_the_workspace_bar()
    {
        foreach (var path in new[]
        {
            "/procure-to-pay/orders", "/procure-to-pay/orders/new", "/procure-to-pay/supplier-items",
            "/procure-to-pay/invoices", "/procure-to-pay/invoices/new", "/procure-to-pay/payments", "/procure-to-pay/payments/new",
            "/purchasing/orders", "/purchasing/orders/new", "/purchasing/orders/approvals",
            "/order-to-cash/orders", "/order-to-cash/orders/new", "/order-to-cash/invoices",
            "/order-to-cash/receipts", "/order-to-cash/receipts/new", "/order-to-cash/learn/customer-payments",
        })
        {
            AssertWorkspaceBreadcrumb(await Get(path), path);
        }

        const string vendorNumber = "BREADCRUMB-VENDOR";
        await Master("vendors", vendorNumber, "Breadcrumb vendor");
        var workspace = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = vendorNumber, ["Input.Date"] = "2026-01-15",
        });
        var document = "/purchasing/orders/" + workspace.Split('/').Last();
        var edit = document + "/edit";
        Assert.That(AssertWorkspaceBreadcrumb(await Get(workspace), workspace),
            Does.Contain("href=\"/procure-to-pay/orders\""));
        Assert.That(AssertWorkspaceBreadcrumb(await Get(document), document),
            Does.Contain("href=\"/purchasing/orders\""));
        Assert.That(AssertWorkspaceBreadcrumb(await Get(edit), edit),
            Does.Contain($"href=\"{document}\""));
    }

    private static string AssertWorkspaceBreadcrumb(string html, string path)
    {
        var breadcrumb = Regex.Match(html, """
            (?s)<div class="workspace-bar">\s*(?:<div class="entity-screen-toolbar">\s*)?<nav[^>]*aria-label="Breadcrumb"[^>]*>.*?</nav>
            """);
        Assert.That(breadcrumb.Success, Is.True, path);
        Assert.That(breadcrumb.Value, Does.Contain("aria-current=\"page\""), path);
        Assert.That(Regex.Matches(html, "aria-label=\"Breadcrumb\"").Count, Is.EqualTo(1), path);
        return breadcrumb.Value;
    }
}
