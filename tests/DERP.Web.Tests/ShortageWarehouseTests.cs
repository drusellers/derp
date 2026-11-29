using System.Text.RegularExpressions;
using System.Net;
using System.Text.Json;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Shortage_filters_allow_all_scopes_and_preserve_exact_public_keys_on_errors()
    {
        var code = "SHORT-L-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await Master("warehouses", code, "Shortage test warehouse");
        var item = "SHORT-I-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await Master("items", item, "Shortage test item");
        var paths = new[]
        {
            "/planning/shortages",
            $"/planning/shortages?ItemNumber=MISSING-{Guid.NewGuid():N}&WarehouseCode={code}&PlanningDate=2026-01-15",
            $"/planning/shortages?ItemNumber={item}&WarehouseCode={code}&PlanningDate=invalid",
            $"/planning/shortages?ItemNumber={item}&WarehouseCode={code}&PlanningDate=2026-01-15",
        };
        foreach (var path in paths)
        {
            var html = await Get(path);
            var locationInput = Regex.Match(html, """<input\b[^>]*name="WarehouseCode"[^>]*>""").Value;
            var itemInput = Regex.Match(html, """<input\b[^>]*name="ItemNumber"[^>]*>""").Value;
            Assert.That(html, Does.Contain("Apply filters").And.Not.Contain("Show inventory</button>"));
            var filters = Regex.Match(html, """<form\b[^>]*class="inventory-filters"[^>]*>.*?</form>""", RegexOptions.Singleline).Value;
            Assert.That(filters, Does.Contain("list=\"inventory-item-options\"").And.Contain("list=\"inventory-warehouse-options\""));
            Assert.That(filters, Does.Not.Contain("Include unused zero pairs"));
            Assert.That(filters, Does.Contain("<option value=\"false\">All inventory</option>"));
            Assert.That(locationInput, Does.Contain("All warehouses"));
            Assert.That(itemInput, Does.Contain("All items"));
            if (path.Contains($"ItemNumber={item}")) Assert.That(itemInput, Does.Contain($"value=\"{item}\""));
            if (path.Contains('?')) Assert.That(locationInput, Does.Contain($"value=\"{code}\""));
        }
        var today = await Get("/planning/shortages");
        var options = Regex.Match(today, """<details\b[^>]*class="inventory-filters__options"[^>]*>""").Value;
        Assert.That(options, Does.Not.Contain("open="));
        var custom = await Get($"/planning/shortages?ItemNumber={item}&PlanningDate=2026-01-15&ShowAll=true&ExceptionsOnly=false");
        Assert.That(Regex.Match(custom, """<details\b[^>]*class="inventory-filters__options"[^>]*>""").Value, Does.Contain("open="));
        Assert.That(Hidden(custom, "ShowAll", required: false), Is.Not.EqualTo("True"));
        var inventory = await Get("/inventory");
        Assert.That(inventory, Does.Contain("Include unused zero pairs"));
    }

    [Test]
    public async Task Inventory_picker_suggestions_search_names_bound_results_and_hide_denied_masters()
    {
        var prefix = "PICK-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        for (var i=0; i<21; i++) await Master("items", $"{prefix}-{i:00}", "Picker bulk item");
        await Master("items", prefix + "-ZZ", "Needle picker item");
        await Master("warehouses", prefix, "North wing picker warehouse");
        using (var response = await client.GetAsync($"/planning/shortages?handler=Lookup&kind=items&query={prefix}"))
        {
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            using var rows = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(rows.RootElement.GetArrayLength(), Is.EqualTo(20));
        }
        using (var rows = JsonDocument.Parse(await Get("/inventory?handler=Lookup&kind=items&query=Needle%20picker")))
            Assert.That(rows.RootElement[0].GetProperty("value").GetString(), Is.EqualTo(prefix + "-ZZ"));
        using (var rows = JsonDocument.Parse(await Get("/inventory?handler=Lookup&kind=warehouses&query=North%20wing")))
            Assert.That(rows.RootElement[0].GetProperty("value").GetString(), Is.EqualTo(prefix));
        using (var invalid = await client.GetAsync("/inventory?handler=Lookup&kind=unknown"))
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await using var denied = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer>(new InventoryLookupDenied())));
        using var deniedClient = denied.CreateClient();
        Assert.That(await deniedClient.GetStringAsync($"/inventory?handler=Lookup&kind=items&query={prefix}"), Is.EqualTo("[]"));
    }
    private sealed class InventoryLookupDenied : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) => Task.FromResult(false);
    }
}
