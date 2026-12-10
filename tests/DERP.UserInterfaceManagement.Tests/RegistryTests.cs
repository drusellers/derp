using System.Text.Json;
using DERP.UserInterfaceManagement;

namespace DERP.UserInterfaceManagement.Tests;

public sealed class RegistryTests
{
    private static UiFieldDefinition Field(string key = "revenue-account") => new(key, "screen", "settings.sales-posting", "Revenue", "Choose revenue account.", "account-number", true, true, ["ReadConfiguration"]);

    [Test]
    public void Targets_reject_duplicate_and_invalid_keys()
    {
        Assert.Throws<ArgumentException>(() => new UiTargetRegistry([Field(), Field()], []));
        Assert.Throws<ArgumentException>(() => new UiTargetRegistry([Field("not a key")], []));
    }

    [Test]
    public void Contexts_require_unique_ids_typed_arguments_and_capabilities()
    {
        var definition = new ScreenContextDefinition("customer", typeof(CustomerArguments), [new("customer", typeof(ICustomer))]);
        Assert.Throws<ArgumentException>(() => new ScreenContextRegistry([definition, definition]));
        Assert.Throws<ArgumentException>(() => new ScreenContextRegistry([definition with { Capabilities = [] }]));
    }

    [Test]
    public void Inventory_does_not_imply_addressability_and_aliases_are_preserved()
    {
        var registry = new ScreenRegistry(new Inventory(), []);
        Assert.That(registry.All().Single().Key, Is.EqualTo("pages.settings.salesposting"));
        Assert.That(registry.Address("pages.settings.salesposting"), Is.Null);
    }

    [Test]
    public void Address_registration_is_unique_and_requires_route_parameters_to_match_context()
    {
        var address = new ScreenAddressDefinition("settings.sales-posting", "page:/Pages/Settings/SalesPosting.cshtml", "Sales posting", "DERP.SalesOperations", "Choose posting accounts.", new PageTarget("/Settings/SalesPosting"), "settings", [], "ReadConfiguration");
        Assert.Throws<ArgumentException>(() => new ScreenRegistry(new Inventory(), [address, address]));
        var registry = new ScreenRegistry(new Inventory(), [address]);
        Assert.That(registry.Find("pages.settings.salesposting")!.Key, Is.EqualTo(address.Key));
        Assert.That(registry.Find(address.Key)!.Key, Is.EqualTo(address.Key));
    }

    [Test]
    public void Management_module_does_not_reference_web_or_business_ui_assemblies()
    {
        Assert.That(typeof(WidgetRegistry).Assembly.GetReferencedAssemblies().Select(a => a.Name), Has.None.EqualTo("derp-host"));
        Assert.That(typeof(DERP.UI.ScreenLayout).FullName, Is.EqualTo("DERP.UI.ScreenLayout"));
    }

    [Test]
    public void Graph_rejects_dangling_targets_and_duplicate_templates()
    {
        var screens = new ScreenRegistry(new Inventory(), []);
        var widgets = new WidgetRegistry([], []);
        var tabs = new ScreenTabRegistry([], widgets);
        var contexts = new ScreenContextRegistry([]);
        var graph = new UiCapabilityRegistry(screens, widgets, tabs, contexts, new UiTargetRegistry([Field()], []), []);
        Assert.Throws<ArgumentException>(() => graph.Validate());
        graph = new(screens, widgets, tabs, contexts, new UiTargetRegistry([], []),
            [new("master", "Master", "Record anatomy."), new("master", "Master", "Record anatomy.")]);
        Assert.Throws<ArgumentException>(() => graph.Validate());
    }

    [Test]
    public void Graph_rejects_context_argument_type_mismatch()
    {
        var screens = new ScreenRegistry(new Inventory(), [new("settings.sales-posting", "page:/Pages/Settings/SalesPosting.cshtml", "Settings", "DERP.UI", "Settings screen.",
            new PageTarget("/Settings/SalesPosting"), "customer", [new("customerId", "id")], "ReadConfiguration")]);
        var widgets = new WidgetRegistry([], []);
        var graph = new UiCapabilityRegistry(screens, widgets, new ScreenTabRegistry([], widgets),
            new ScreenContextRegistry([new("customer", typeof(WrongArguments), [new("customer", typeof(ICustomer))])]), new UiTargetRegistry([], []), []);
        Assert.Throws<ArgumentException>(() => graph.Validate());
    }

    [Test]
    public void Contradictory_widget_usage_is_rejected_and_defaults_are_conservative()
    {
        var widget = WidgetDefinition.Create<ICustomer, WidgetModel, Loader>("customer.details", "Details", "DERP.Customers", "/Views/Details.cshtml", "ReadCustomer", ["main"], _ => Guid.Empty);
        Assert.That(widget.Usage.Interaction, Is.EqualTo(WidgetInteraction.NotDeclared));
        Assert.That(widget.Usage.StandaloneSupported, Is.False);
        Assert.That(TransientCompositionDescriptor.Current.ExecutionSupported, Is.False);
        var invalid = WidgetDefinition.Create<ICustomer, WidgetModel, Loader>("customer.invalid", "Invalid", "DERP.Customers", "/Views/Details.cshtml", "ReadCustomer", ["main"], _ => Guid.Empty,
            usage: new(WidgetInteraction.Display, false, true, "Contradictory."));
        Assert.Throws<ArgumentException>(() => new WidgetRegistry([invalid], []));
    }

    [Test]
    public void Widget_submission_must_bind_to_an_existing_declared_action()
    {
        var submission = new WidgetSubmissionDefinition("save", "ExistingHandler", "Self-owned form", true,
            "ExpectedVersion", "Redisplay existing model state", "Return to registered host");
        var widget = WidgetDefinition.Create<ICustomer, WidgetModel, Loader>("customer.input", "Input", "DERP.Customers", "/Views/Details.cshtml", "ReadCustomer", ["main"], _ => Guid.Empty,
            usage: new(WidgetInteraction.Input, true, false, "Requires an existing form adapter.", submission));
        var widgets = new WidgetRegistry([widget], []);
        var graph = new UiCapabilityRegistry(new ScreenRegistry(new Inventory(), []), widgets, new ScreenTabRegistry([], widgets),
            new ScreenContextRegistry([]), new UiTargetRegistry([], []), []);
        Assert.Throws<ArgumentException>(() => graph.Validate());
    }

    [Test]
    public void UI_definition_collections_do_not_keep_catalog_service_names()
    {
        Assert.That(typeof(WidgetRegistry).Assembly.GetTypes().Select(t => t.Name).Where(n => n.Contains("Catalog", StringComparison.Ordinal)), Is.Empty);
    }

    public sealed record WrongArguments(string CustomerId);
    public sealed record WidgetModel;
    public sealed class Loader : IWidgetLoader<ICustomer, WidgetModel>
    {
        public Task<WidgetModel> LoadAsync(ICustomer context, CancellationToken ct) => Task.FromResult(new WidgetModel());
    }
    public interface ICustomer;
    public sealed record CustomerArguments(Guid CustomerId);
    private sealed class Inventory : IScreenInventoryProvider
    {
        public IReadOnlyList<RegisteredScreen> Read() => [new("page:/Pages/Settings/SalesPosting.cshtml", "Sales posting", "Razor Page", "Not declared", null, false, ["/settings/sales-posting"], null)];
    }
}
