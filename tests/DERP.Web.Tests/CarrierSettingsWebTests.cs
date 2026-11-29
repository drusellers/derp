using System.Net;
using System.Text.Json;
using DERP.OrderToCash;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Freight_list_is_read_only_and_carrier_details_save_only_the_selected_carrier()
    {
        var list = await Get("/settings/freight");
        Assert.That(list, Does.Contain("/settings/freight/demo-express").And.Contain("/settings/freight/defaults"));
        Assert.That(list, Does.Not.Contain("name=\"Carriers[").And.Not.Contain("name=\"OriginWarehouseId\""));
        using (var missing = await client.GetAsync("/settings/freight/not-a-carrier"))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        await using var scope = factory.Services.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<FreightSettingsOperations>();
        var before = await settings.Read("Development");
        const string path = "/settings/freight/demo-postal";
        var html = await Get(path);
        Assert.That(html, Does.Contain("name=\"Carriers[0].Name\"").And.Not.Contain("name=\"Carriers[1].Name\""));
        Assert.That(html, Does.Not.Contain("name=\"OriginWarehouseId\""));
        var postal = before.Carriers.Single(c => c.Id == "demo-postal");
        var form = new Dictionary<string, string>
        {
            ["ExpectedVersion"] = Hidden(html, "ExpectedVersion"),
            ["CatalogDefaultService"] = before.Service.Value,
            ["Carriers[0].Id"] = postal.Id, ["Carriers[0].Name"] = "Updated postal carrier",
            ["Carriers[0].IsActive"] = "true"
        };
        for (var l = 0; l < postal.Levels.Count; l++)
        {
            var level = postal.Levels[l]; var row = $"Carriers[0].Levels[{l}]";
            form[row + ".Id"] = level.Id; form[row + ".Name"] = level.Name;
            form[row + ".IsActive"] = level.IsActive.ToString();
            form[row + ".Amount"] = level.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            form[row + ".CalendarDays"] = level.CalendarDays?.ToString() ?? "";
        }
        try
        {
            using var saved = await Post(path + "?handler=Catalog", form);
            await AssertRedirect(saved);
            Assert.That(saved.Headers.Location!.ToString(), Is.EqualTo("/settings/freight"));
            var after = await settings.Read("Development");
            Assert.That(after.Carriers.Single(c => c.Id == postal.Id).Name, Is.EqualTo("Updated postal carrier"));
            Assert.That(JsonSerializer.Serialize(after.Carriers.Where(c => c.Id != postal.Id)),
                Is.EqualTo(JsonSerializer.Serialize(before.Carriers.Where(c => c.Id != postal.Id))));
            using var stale = await Post(path + "?handler=Catalog", form);
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }
        finally
        {
            var current = await settings.Read("Development");
            await settings.SaveCatalog("Development", new(current.Version, before.Carriers, before.Service.Value));
        }
    }

    private async Task<string> DemoFreightOrigin(string code)
    {
        var path = await Master("warehouses", code, "Demo freight origin");
        var id = System.Text.RegularExpressions.Regex.Match(path, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value;
        await using var db = new DERP.Warehouse.WarehouseDbContext(ModuleContexts.Options<DERP.Warehouse.WarehouseDbContext>("warehouses", connectionString));
        var warehouse = await db.Warehouses.SingleAsync(l => l.Id == Guid.Parse(id));
        warehouse.SetAddress(new("Origin", "100 Example Lane", null, "Austin", "TX", "78701", "US"));
        await db.SaveChangesAsync();
        return id;
    }

    private static Dictionary<string, string> CarrierCatalogForm(string html, decimal postal = 5)
    {
        var form = new Dictionary<string, string>
        {
            ["ExpectedVersion"] = Hidden(html, "ExpectedVersion"), ["CatalogDefaultService"] = "three-day"
        };
        for (var c = 0; c < FreightCatalog.Defaults.Count; c++)
        {
            var carrier = FreightCatalog.Defaults[c];
            var prefix = $"Carriers[{c}]";
            form[prefix + ".Id"] = carrier.Id; form[prefix + ".Name"] = carrier.Name; form[prefix + ".IsActive"] = "true";
            for (var l = 0; l < carrier.Levels.Count; l++)
            {
                var level = carrier.Levels[l]; var row = prefix + $".Levels[{l}]";
                form[row + ".Id"] = level.Id; form[row + ".Name"] = level.Name; form[row + ".IsActive"] = "true";
                form[row + ".Amount"] = (carrier.Id == "demo-postal" ? postal : level.Amount).ToString(System.Globalization.CultureInfo.InvariantCulture);
                form[row + ".CalendarDays"] = level.CalendarDays?.ToString() ?? "";
            }
        }
        return form;
    }

    [Test]
    public async Task Invalid_saved_catalog_is_repairable_without_silently_becoming_runtime_defaults()
    {
        await using var db = EmailConfiguration();
        await new DERP.Configuration.DerpConfigurationStore(db).SetAsync(new(FreightCatalog.Key, "not-json", "Development", "application/json"));
        var html = await Get("/settings/freight/repair");
        Assert.That(html, Does.Contain("Saved carrier configuration is invalid").And.Contain("explicitly save the replacement catalog"));
        using (var repaired = await Post("/settings/freight/repair?handler=Catalog", CarrierCatalogForm(html))) await AssertRedirect(repaired);
        await using var scope = factory.Services.CreateAsyncScope();
        var current = await scope.ServiceProvider.GetRequiredService<FreightSettingsOperations>().Read("Development");
        Assert.That(current.CatalogError, Is.Null);
        Assert.That(current.Carriers.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task Carrier_editor_saves_scoped_charges_without_origin_rejects_stale_or_inactive_defaults_and_retains_bad_inputs()
    {
        const string path = "/settings/freight/repair";
        var html = await Get(path);
        Assert.That(html, Does.Contain("Demo Express").And.Contain("Demo Postal").And.Contain("First Class"));
        var form = CarrierCatalogForm(html, 7.25m);
        using (var noCsrf = await client.PostAsync(path + "?handler=Catalog", new FormUrlEncodedContent(form)))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(path + "?handler=Catalog", form)) await AssertRedirect(saved);
        await using var scope = factory.Services.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<FreightSettingsOperations>();
        var current = await settings.Read("Development");
        Assert.That(FreightCatalog.Service(current.Carriers, "first-class").Amount, Is.EqualTo(7.25m));
        Assert.That(current.Origin.Value, Is.Empty);
        Assert.That((await settings.Read("")).Catalog.SourceEnvironment, Is.Null);
        using (var stale = await Post(path + "?handler=Catalog", form)) Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        form = CarrierCatalogForm(await Get(path));
        form["Carriers[0].Levels[2].IsActive"] = "false";
        using (var inactive = await Post(path + "?handler=Catalog", form))
            Assert.That(await inactive.Content.ReadAsStringAsync(), Does.Contain("Choose an active carrier"));
        form["Carriers[0].Levels[2].IsActive"] = "true";
        form["Carriers[1].Levels[0].Amount"] = "-1";
        using (var invalid = await Post(path + "?handler=Catalog", form))
        {
            var retry = await invalid.Content.ReadAsStringAsync();
            Assert.That(retry, Does.Contain("nonnegative USD").And.Contain("value=\"-1\""));
        }
        Assert.That((await settings.Read("Development")).Version, Is.EqualTo(current.Version));
    }
}
