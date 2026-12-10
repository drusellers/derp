using System.Net;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Item_measurements_support_native_add_edit_remove_and_independent_audited_versions()
    {
        var itemId = WarehousePathId(await Master("items", "MEASURE", "Measured item"));
        var path = $"/master-data/items/{itemId}/measurements";
        Assert.That(await Get($"/master-data/items/{itemId}"), Does.Contain(path));
        Assert.That(await Get($"/master-data/items/{itemId}/edit"), Does.Contain(path));
        var html = await Get(path);
        Assert.That(html, Does.Contain("No packaged measurements recorded").And.Contain("Choose a length unit")
            .And.Contain("Choose a mass unit").And.Contain("not a new CASE unit"));
        using (var saved = await Post(path + "?handler=Save", PackageForm())) await AssertRedirect(saved);
        await using var db = new InventoryDbContext(ModuleContexts.Options<InventoryDbContext>("inventory", connectionString));
        var original = await db.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.ItemId == itemId);
        var item = await db.Items.AsNoTracking().SingleAsync(i => i.Id == itemId);
        Assert.That(original.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(original.BoundingVolume, Is.EqualTo(1920000m));
        html = await Get(path);
        Assert.That(html, Does.Contain("12 EA").And.Contain("CubicMillimeter").And.Contain("450 Gram"));
        var edit = path + "?profileId=" + original.Id;
        html = await Get(edit);
        Assert.That(html, Does.Contain("Edit packaged measurements").And.Contain("readonly").And.Contain("Remove package for 12 EA"));
        Assert.That(Hidden(html, "Input.ProfileId"), Is.EqualTo(original.Id.ToString()));
        Assert.That(Hidden(html, "Input.Version"), Is.EqualTo(original.Version.ToString()));
        var form = PackageForm(original);
        form["Input.Height"] = "100.1234";
        using (var saved = await Post(path + "?handler=Save", form)) await AssertRedirect(saved);
        var updated = await db.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.Id == original.Id);
        Assert.That(updated.Height, Is.EqualTo(100.1234m));
        Assert.That(updated.Quantity, Is.EqualTo(12m));
        Assert.That(updated.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(updated.Version, Is.Not.EqualTo(original.Version));
        using (var staleSave = await Post(path + "?handler=Save", form))
        {
            Assert.That(staleSave.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            var failed = await staleSave.Content.ReadAsStringAsync();
            Assert.That(failed, Does.Contain("Reload the page before saving").And.Contain("100.1234"));
            Assert.That(Hidden(failed, "Input.Version"), Is.EqualTo(original.Version.ToString()));
        }
        using (var staleRemove = await Post(path + "?handler=Remove", new()
        { ["profileId"] = original.Id.ToString(), ["version"] = original.Version.ToString() }))
            Assert.That(staleRemove.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using (var removed = await Post(path + "?handler=Remove", new()
        { ["profileId"] = updated.Id.ToString(), ["version"] = updated.Version.ToString() })) await AssertRedirect(removed);
        Assert.That(await db.MeasurementProfiles.AnyAsync(p => p.ItemId == itemId), Is.False);
        var unchanged = await db.Items.AsNoTracking().SingleAsync(i => i.Id == itemId);
        Assert.That(unchanged.StockingUnit, Is.EqualTo("EA"));
        Assert.That(unchanged.Version, Is.EqualTo(item.Version));
        Assert.That(await Get(path), Does.Contain("No packaged measurements recorded"));
    }

    [Test]
    public async Task Item_measurements_preserve_invalid_inputs_and_reject_precision_scope_and_foreign_profile_writes()
    {
        var id = WarehousePathId(await Master("items", "MEASURE-VALIDATE", "Validate measurements"));
        var path = $"/master-data/items/{id}/measurements";
        await using var db = new InventoryDbContext(ModuleContexts.Options<InventoryDbContext>("inventory", connectionString));
        foreach (var (field, value) in new[] { ("Quantity", "0"), ("Quantity", "1.00001"), ("Height", "-1"),
            ("Width", "0"), ("Length", "1000000"), ("Weight", "1.00001"), ("Height", "not-a-number"),
            ("DimensionUnit", "99"), ("DimensionUnit", ""), ("WeightUnit", "99"), ("WeightUnit", "") })
        {
            var form = PackageForm(); form["Input." + field] = value;
            using var invalid = await Post(path + "?handler=Save", form);
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK), field);
            var failed = await invalid.Content.ReadAsStringAsync();
            Assert.That(failed, Does.Contain("validation-summary-errors"), field);
            Assert.That(failed, Does.Contain(field == "Height" ? "value=\"200\"" : "value=\"120\""), "Retain unaffected measurements");
            if (field == "Height") Assert.That(failed, Does.Contain("value=\"" + value + "\""));
            Assert.That(await db.MeasurementProfiles.AnyAsync(p => p.ItemId == id), Is.False, field);
        }
        using (var saved = await Post(path + "?handler=Save", PackageForm())) await AssertRedirect(saved);
        var profile = await db.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.ItemId == id);
        using (var duplicate = await Post(path + "?handler=Save", PackageForm()))
            Assert.That(await duplicate.Content.ReadAsStringAsync(), Does.Contain("already exists"));
        var changedScope = PackageForm(profile); changedScope["Input.Quantity"] = "24";
        using (var invalid = await Post(path + "?handler=Save", changedScope))
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Represented quantity cannot be changed"));
        var invalidUpdate = PackageForm(profile); invalidUpdate["Input.Weight"] = "0";
        using (var invalid = await Post(path + "?handler=Save", invalidUpdate))
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Measurements must be positive"));
        var other = WarehousePathId(await Master("items", "MEASURE-OTHER", "Other item"));
        var otherPath = $"/master-data/items/{other}/measurements";
        using (var invalid = await Post(otherPath + "?handler=Save", PackageForm(profile)))
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var invalid = await Post(otherPath + "?handler=Remove", new()
        { ["profileId"] = profile.Id.ToString(), ["version"] = profile.Version.ToString() }))
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var invalid = await client.GetAsync(otherPath + "?profileId=" + profile.Id))
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var missing = await client.GetAsync($"/master-data/items/{Guid.NewGuid()}/measurements"))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var retained = await db.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id);
        Assert.That(retained.Quantity, Is.EqualTo(12m));
        Assert.That(retained.Height, Is.EqualTo(120m));
        Assert.That(retained.Version, Is.EqualTo(profile.Version));
    }

    [Test]
    public async Task Item_measurements_authorize_owning_item_on_reads_and_writes_and_require_antiforgery()
    {
        var id = WarehousePathId(await Master("items", "MEASURE-AUTH", "Protected measurements"));
        var path = $"/master-data/items/{id}/measurements";
        using (var saved = await Post(path + "?handler=Save", PackageForm())) await AssertRedirect(saved);
        await using var db = new InventoryDbContext(ModuleContexts.Options<InventoryDbContext>("inventory", connectionString));
        var profile = await db.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.ItemId == id);
        foreach (var handler in new[] { "Save", "Remove" })
        {
            using var noToken = await client.PostAsync(path + "?handler=" + handler, new FormUrlEncodedContent(PackageForm(profile)));
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        foreach (var read in new[] { false, true })
        {
            await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            {
                s.RemoveAll<IOperationAuthorizer>();
                s.AddSingleton<IOperationAuthorizer>(new MeasurementReader(id, read));
            }));
            using var browser = host.CreateClient();
            using (var response = await browser.GetAsync(path))
            {
                Assert.That(response.StatusCode, Is.EqualTo(read ? HttpStatusCode.OK : HttpStatusCode.Forbidden));
                var html = await response.Content.ReadAsStringAsync();
                if (read) Assert.That(html, Does.Contain("450 Gram").And.Not.Contain("Save packaged measurements").And.Not.Contain("Remove package"));
                else Assert.That(html, Does.Not.Contain("Protected measurements").And.Not.Contain("450 Gram"));
            }
            using (var deniedOtherItem = await browser.GetAsync($"/master-data/items/{Guid.NewGuid()}/measurements"))
                Assert.That(deniedOtherItem.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            await LayoutToken(browser);
            using (var deniedSave = await browser.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(PackageForm(profile))))
                Assert.That(deniedSave.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            using (var deniedRemove = await browser.PostAsync(path + "?handler=Remove", new FormUrlEncodedContent(new Dictionary<string, string>
            { ["profileId"] = profile.Id.ToString(), ["version"] = profile.Version.ToString() })))
                Assert.That(deniedRemove.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
        Assert.That((await db.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.Id == profile.Id)).Version, Is.EqualTo(profile.Version));
    }

    private sealed class MeasurementReader(Guid itemId, bool read) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation == "ReadItem" && read && resourceId == itemId);
    }

    private static Dictionary<string, string> PackageForm(ItemMeasurementProfile? profile = null) => new()
    {
        ["Input.ProfileId"] = profile?.Id.ToString() ?? "", ["Input.Version"] = (profile?.Version ?? Guid.Empty).ToString(),
        ["Input.Quantity"] = "12", ["Input.Height"] = "120", ["Input.Width"] = "80", ["Input.Length"] = "200",
        ["Input.DimensionUnit"] = "Millimeter", ["Input.Weight"] = "450", ["Input.WeightUnit"] = "Gram"
    };
}
