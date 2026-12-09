using DERP.Web.Pages.Settings;
using DERP.Web.Processes;
using DERP.Web.Widgets.Customers;
using DERP.Web.Widgets.MasterRecords;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class ScreenOwnershipTests
{
    [Test]
    public void Feature_keys_preserve_existing_public_identifiers()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CustomerScreens.Detail, Is.EqualTo("sales.customers.detail"));
            Assert.That(VendorScreens.Detail, Is.EqualTo("purchasing.vendors.detail"));
            Assert.That(ItemScreens.Detail, Is.EqualTo("inventory.items.detail"));
            Assert.That(WarehouseScreens.Detail, Is.EqualTo("warehouse.warehouses.detail"));
            Assert.That(ProcessScreens.Walkthrough, Is.EqualTo("processes.walkthrough"));
            Assert.That(SettingsScreens.SalesPosting, Is.EqualTo("settings.sales-posting"));
        });
    }

    [Test]
    public void Features_contribute_editor_route_requirements()
    {
        var services = new ServiceCollection();
        services.AddCustomerScreenWidgets();
        services.AddMasterRecordWidgets();
        using var provider = services.BuildServiceProvider();
        var screens = provider.GetServices<RecordScreenDefinition>().ToDictionary(s => s.Key);
        var id = Guid.NewGuid();

        Assert.That(screens[CustomerScreens.Detail].EditorValues(id),
            Is.EquivalentTo(new Dictionary<string, string> { ["id"] = id.ToString() }));
        foreach (var key in new[] { VendorScreens.Detail, ItemScreens.Detail, WarehouseScreens.Detail })
            Assert.That(screens[key].EditorValues(id), Is.EquivalentTo(new Dictionary<string, string>
            {
                ["id"] = id.ToString(), ["screenKey"] = key
            }));

        // Routing follows contributed metadata, never a hard-coded customer key.
        var renamed = screens[CustomerScreens.Detail] with { Key = "example.records.detail" };
        Assert.That(renamed.EditorValues(id), Does.Not.ContainKey("screenKey"));
        var sharedEditor = renamed with { EditorRequiresScreenKey = true };
        Assert.That(sharedEditor.EditorValues(id)["screenKey"], Is.EqualTo(renamed.Key));
    }

    [Test]
    public void Workspace_navigation_references_the_feature_owned_keys()
    {
        var navigation = new NavigationRegistry();
        Assert.Multiple(() =>
        {
            Assert.That(navigation.Find("customers")!.ScreenKey, Is.EqualTo(CustomerScreens.Detail));
            Assert.That(navigation.Find("vendors")!.ScreenKey, Is.EqualTo(VendorScreens.Detail));
            Assert.That(navigation.Find("items")!.ScreenKey, Is.EqualTo(ItemScreens.Detail));
            Assert.That(navigation.Find("warehouses")!.ScreenKey, Is.EqualTo(WarehouseScreens.Detail));
            Assert.That(navigation.Find("sales-posting")!.ScreenKey, Is.EqualTo(SettingsScreens.SalesPosting));
        });
    }
}
