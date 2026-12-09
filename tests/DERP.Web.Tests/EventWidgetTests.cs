using DERP.Abstractions;
using DERP.EventManagement;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Tests;

public sealed class EventWidgetTests
{
    private sealed class Deny : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false); }
    private sealed class NoServices : IServiceProvider
    { public object? GetService(Type type) => throw new AssertionException("Denied widgets must never resolve a loader or business service: " + type); }
    private sealed class Context : IEventWorkspaceContext, IEventEntityContext
    {
        public EventQuery Filter => new(); public Guid EventId => Guid.NewGuid(); public Guid DeliveryId => Guid.Empty;
        public string? EventType => null; public string? DeliveryStatus => null; public bool IncludePayload => false;
        public string EventEntityType => "ims.inventory.item"; public Guid EventEntityId => Guid.NewGuid();
    }
    [Test]
    public async Task Every_event_widget_is_typed_owned_registered_and_denied_before_data_retrieval()
    {
        var definitions = EventWidgets.All; Assert.That(definitions.Count, Is.EqualTo(12));
        Assert.That(definitions.All(d => d.Module == "DERP.EventManagement" && d.ContextCapability.IsInterface), Is.True);
        Assert.That(definitions.All(d => !d.Usage.StandaloneSupported), Is.True);
        Assert.That(definitions.Where(d => d.Usage.Submission is not null).Select(d => d.Key), Is.EquivalentTo(new[] { "events.subscriptions", "events.deliveries", "events.dead-letters" }));
        var placements = definitions.Select((d, i) => new DefaultWidgetPlacement("test.events", "main", d.Key, i)).ToArray();
        var registry = new WidgetRegistry(definitions, placements, [new("test.events", ["main"])]);
        var composer = new ScreenComposer(registry, new Deny(), new NoServices(), new CodeUiFeatures([new("events")]));
        var result = await composer.ComposeAsync("test.events", new Context(), default);
        Assert.That(result.Regions, Is.Empty);
    }
}
