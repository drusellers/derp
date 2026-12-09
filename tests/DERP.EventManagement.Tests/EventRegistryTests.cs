using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;

namespace DERP.EventManagement.Tests;

public sealed class EventRegistryTests
{
    public const string FactType = "derp.tests.fact-recorded.v1";
    public sealed record Fact(Guid EntityId, decimal Quantity) : IIntegrationEvent;
    public sealed record DomainFact(Guid EntityId) : IDomainEvent;
    public sealed class Handler : IEventHandler<Fact>
    {
        public Task Handle(EventContext context, Fact data, CancellationToken ct) => throw new InvalidOperationException("Never invoked during discovery.");
    }
    public sealed class DomainHandler : IEventHandler<DomainFact>
    {
        public Task Handle(EventContext context, DomainFact data, CancellationToken ct) => Task.CompletedTask;
    }
    public sealed class Producer : IModule
    {
        public ModuleDefinition Definition { get; init; } = new("producer", "Tests.Producer", "Producer", "Test publisher", "tests")
        {
            Events = [ModuleEvent.Publishes<Fact>(FactType, "Fact recorded", "An immutable test fact.", "tests.entity", ["tests.entity"])]
        };
    }
    public sealed class Consumer : IModule
    {
        public ModuleDefinition Definition { get; init; } = new("consumer", "Tests.Consumer", "Consumer", "Test consumer", "tests")
        {
            Events = [ModuleEvent.Consumes<Fact, Handler>(FactType, "tests.fact-reader")]
        };
    }
    public static EventRegistry Registry() => new([new Producer(), new Consumer()]);

    [Test]
    public void Registry_generates_schemas_module_surfaces_and_configured_not_runtime_topology()
    {
        var registry = Registry();
        var contract = registry.Get(FactType);
        Assert.That(contract.Version, Is.EqualTo(1));
        Assert.That(contract.Schema.GetProperty("properties").TryGetProperty("quantity", out _), Is.True);
        Assert.That(registry.Module("producer").Publishes.Single(), Is.SameAs(contract));
        Assert.That(registry.Module("consumer").Consumes.Single().Key, Is.EqualTo("tests.fact-reader"));
        Assert.That(registry.Topology().Single(), Is.EqualTo(new EventTopologyEdge("producer", "consumer", FactType, "tests.fact-reader")));
        Assert.That(registry.Fingerprint, Is.EqualTo(new EventRegistry([new Consumer(), new Producer()]).Fingerprint));
        Assert.That(registry.ModuleFor(typeof(Producer)), Is.EqualTo("producer"));
    }

    [TestCase("InventoryReceived")]
    [TestCase("derp.tests.inventory_received.v1")]
    [TestCase("derp.tests.fact.v0")]
    [TestCase("derp.tests.fact")]
    public void Registry_rejects_unversioned_or_noncanonical_names(string type) => Assert.Throws<ArgumentException>(() =>
        new EventRegistry([new Producer { Definition = new Producer().Definition with
        { Events = [ModuleEvent.Publishes<Fact>(type, "Fact", "A fact.")] } }]));

    [Test]
    public void Registry_rejects_missing_publishers_wrong_payloads_and_invalid_policies_without_activating_handlers()
    {
        Assert.Throws<ArgumentException>(() => new EventRegistry([new Consumer()]));
        var producer = new Producer();
        var consumer = new Consumer();
        Assert.Throws<ArgumentException>(() => new EventRegistry([producer, new Consumer { Definition = consumer.Definition with
        { Events = [ModuleEvent.Consumes<DomainFact, DomainHandler>(FactType, "tests.fact-reader")] } }]));
        Assert.Throws<ArgumentException>(() => new EventRegistry([producer, new Consumer { Definition = consumer.Definition with
        { Events = [ModuleEvent.Consumes<Fact, Handler>(FactType, "tests.fact-reader", maxAttempts: 0)] } }]));
        Assert.Throws<ArgumentException>(() => new EventRegistry([producer, new Consumer { Definition = consumer.Definition with
        { Events = [ModuleEvent.Consumes<Fact, Handler>(FactType, "tests.fact-reader"), ModuleEvent.Consumes<Fact, Handler>(FactType, "tests.fact-reader")] } }]));
    }

    [Test]
    public void Domain_events_remain_discoverable_but_are_not_queue_contracts()
    {
        var producer = new Producer { Definition = new Producer().Definition with
        { Events = [ModuleEvent.Publishes<DomainFact>(FactType, "Domain fact", "Local domain fact.", classification: EventClassification.Domain)] } };
        var registry = new EventRegistry([producer]);
        Assert.That(registry.Contracts.Single().Classification, Is.EqualTo(EventClassification.Domain));
        Assert.Throws<ArgumentException>(() => new EventRegistry([producer, new Consumer { Definition = new Consumer().Definition with
        { Events = [ModuleEvent.Consumes<DomainFact, DomainHandler>(FactType, "tests.domain-reader")] } }]));
        Assert.Throws<InvalidOperationException>(() => CloudEvents.Create(registry.Get(FactType), "producer", EventScope.Local,
            "actor", new EventPublication<DomainFact>(Guid.NewGuid(), new(Guid.NewGuid()), DateTimeOffset.UtcNow)));
    }

    [Test]
    public void CloudEvents_envelopes_use_stable_namespaced_fact_ids_and_valid_lowercase_extensions()
    {
        var fact = new Fact(Guid.NewGuid(), 12.5m);
        var publication = new EventPublication<Fact>(Guid.NewGuid(), fact, DateTimeOffset.UtcNow,
            Entities: [new("tests.entity", fact.EntityId)]);
        var contract = Registry().Get(FactType);
        var envelope = CloudEvents.Create(contract, "producer", EventScope.Local, "business-user", publication);
        using var document = JsonDocument.Parse(envelope.Json);
        Assert.That(document.RootElement.GetProperty("specversion").GetString(), Is.EqualTo("1.0"));
        Assert.That(document.RootElement.GetProperty("datacontenttype").GetString(), Is.EqualTo("application/json"));
        Assert.That(document.RootElement.GetProperty("data").GetProperty("quantity").GetDecimal(), Is.EqualTo(12.5m));
        Assert.That(document.RootElement.GetProperty("subject").GetString(), Is.EqualTo("tests.entity/" + fact.EntityId.ToString("D")));
        Assert.That(envelope.Id, Is.EqualTo(CloudEvents.Create(contract, "producer", EventScope.Local, "business-user", publication).Id));
        Assert.That(envelope.Id.ToString("D")[14], Is.EqualTo('5'));
        Assert.That(envelope.CorrelationId, Is.EqualTo(publication.FactId));
        Assert.That(document.RootElement.EnumerateObject().All(p => p.Name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9')), Is.True);
    }

    [Test]
    public void Envelope_construction_fails_closed_for_unknown_publishers_scope_and_entity_references()
    {
        var fact = new Fact(Guid.NewGuid(), 1);
        var publication = new EventPublication<Fact>(Guid.NewGuid(), fact, DateTimeOffset.UtcNow, Entities: [new("tests.entity", fact.EntityId)]);
        var contract = Registry().Get(FactType);
        Assert.Throws<UnauthorizedAccessException>(() => CloudEvents.Create(contract, "other", EventScope.Local, "actor", publication));
        Assert.Throws<UnauthorizedAccessException>(() => CloudEvents.Create(contract, "producer", new("another-scope"), "actor", publication));
        Assert.Throws<UnauthorizedAccessException>(() => CloudEvents.Create(contract, "producer", new("local", Guid.NewGuid()), "actor", publication));
        Assert.Throws<ArgumentException>(() => CloudEvents.Create(contract, "producer", EventScope.Local, "actor", publication with { Entities = [new("other.entity", fact.EntityId)] }));
        Assert.Throws<ArgumentException>(() => CloudEvents.Create(contract, "producer", EventScope.Local, "actor", publication with { FactId = Guid.Empty }));
    }

    [Test]
    public async Task Catalog_queries_authorize_discovery_independently_from_runtime_or_payload_access()
    {
        var allowed = new EventCatalog(Registry(), new Authorizer(true));
        Assert.That((await allowed.ListEventTypes(new())).Total, Is.EqualTo(1));
        Assert.That((await allowed.GetModuleEvents("consumer")).Publishes, Is.Empty);
        Assert.That(await allowed.GetEventTopology(), Has.Count.EqualTo(1));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await new EventCatalog(Registry(), new Authorizer(false)).GetEventType(FactType));
        Assert.ThrowsAsync<ArgumentException>(async () => await allowed.ListEventTypes(new(Limit: 101)));
    }
    private sealed class Authorizer(bool allowed) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(allowed);
    }
}
