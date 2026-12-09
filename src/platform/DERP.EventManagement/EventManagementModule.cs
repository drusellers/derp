using DERP.Abstractions.Modules;
using DERP.EventManagement;

namespace DERP.ModuleDeclarations;

public sealed class EventManagementModule : IModule
{
    public ModuleDefinition Definition { get; } = new("event-management", "DERP.EventManagement", "Event Management",
        "Native PostgreSQL event contracts, transactional publication, leased delivery and authorized diagnostics.", "platform")
    {
        Settings = EventManagementSettings.All,
        PublicSurfaceReviewed = true, CliRoots = ["events"], Resources = EventManagementResources.All,
        Dependencies = ["DERP.Abstractions", "DERP.Data", "DERP.ModuleManagement", "DERP.UserInterfaceManagement"],
        Permissions =
        [
            new("events.catalog.read", "Inspect code-owned event contracts and module declarations."),
            new("events.topology.read", "Inspect configured event relationships, not runtime business values."),
            new("events.history.read", "Inspect authorized local-scope event metadata and references."),
            new("events.payload.read", "Inspect protected event envelopes/payloads, additionally to history/resource access."),
            new("events.subscriptions.read", "Inspect subscription identities and policies."),
            new("events.subscriptions.manage", "Audit and change subscription enabled state."),
            new("events.deliveries.read", "Inspect local-scope delivery/attempt metadata."),
            new("events.deliveries.redrive", "Audit a bounded redrive of an existing dead-letter delivery."),
            new("events.diagnostics.read", "Inspect local-scope operational aggregates."),
            new("events.workers.run", "Run the registered local-scope consumer service principal.")
        ],
        Operations =
        [
            ModuleOperation.ForMethod(typeof(EventQueries), "events.history.list", "List events", "Bounded scoped metadata and indexed entity history.", ModuleOperationKind.Query, nameof(EventQueries.ListEvents), [typeof(EventQuery), typeof(CancellationToken)], ["events.history.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.history.get", "Get event", "Independent payload permission and all-related-resource visibility.", ModuleOperationKind.Query, nameof(EventQueries.GetEvent), [typeof(Guid), typeof(bool), typeof(CancellationToken)], ["events.history.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.trace.get", "Get causal trace", "Bounded authorized causal traversal, never correlation equality.", ModuleOperationKind.Query, nameof(EventQueries.GetTrace), [typeof(Guid), typeof(int), typeof(int), typeof(CancellationToken)], ["events.history.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.subscriptions.list", "List subscriptions", "Bounded code identity/policy inspection.", ModuleOperationKind.Query, nameof(EventQueries.ListSubscriptions), [typeof(string), typeof(int), typeof(int), typeof(CancellationToken)], ["events.subscriptions.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.subscriptions.get", "Get subscription", "Resolve a UUID or stable key.", ModuleOperationKind.Query, nameof(EventQueries.GetSubscription), [typeof(string), typeof(CancellationToken)], ["events.subscriptions.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.deliveries.list", "List deliveries", "Bounded scoped queue metadata, no tokens/errors/payloads.", ModuleOperationKind.Query, nameof(EventQueries.ListDeliveries), [typeof(DeliveryQuery), typeof(CancellationToken)], ["events.deliveries.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.deliveries.get", "Get delivery", "Scoped metadata, never a lease capability.", ModuleOperationKind.Query, nameof(EventQueries.GetDelivery), [typeof(Guid), typeof(CancellationToken)], ["events.deliveries.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.attempts.list", "List attempts", "Retained technical outcomes without raw diagnostics.", ModuleOperationKind.Query, nameof(EventQueries.ListAttempts), [typeof(Guid), typeof(int), typeof(int), typeof(CancellationToken)], ["events.deliveries.read"]),
            ModuleOperation.ForMethod(typeof(EventQueries), "events.metrics.get", "Get metrics", "Bounded resource-filtered counts and hourly buckets.", ModuleOperationKind.Query, nameof(EventQueries.GetMetrics), [typeof(EventQuery), typeof(int), typeof(CancellationToken)], ["events.diagnostics.read"]),
            ModuleOperation.ForMethod(typeof(EventOperations), "events.subscriptions.enable", "Enable subscription", "Audited idempotent optimistic-concurrency control.", ModuleOperationKind.Command, nameof(EventOperations.Enable), [typeof(EventControlCommand), typeof(CancellationToken)], ["events.subscriptions.manage"]),
            ModuleOperation.ForMethod(typeof(EventOperations), "events.subscriptions.disable", "Disable subscription", "Pause claims without suppressing future fan-out.", ModuleOperationKind.Command, nameof(EventOperations.Disable), [typeof(EventControlCommand), typeof(CancellationToken)], ["events.subscriptions.manage"]),
            ModuleOperation.ForMethod(typeof(EventOperations), "events.deliveries.redrive", "Redrive dead letter", "Audited bounded budget, retaining attempts and pause state.", ModuleOperationKind.Command, nameof(EventOperations.Redrive), [typeof(EventControlCommand), typeof(CancellationToken)], ["events.deliveries.redrive"]),
            ModuleOperation.ForMethod(typeof(EventDispatcher), "events.drain", "Drain event deliveries", "Run the separately authorized consumer service principal within finite bounds; not generic command execution.",
                ModuleOperationKind.Command, nameof(EventDispatcher.Drain), [typeof(EventDrainRequest), typeof(CancellationToken)], ["events.workers.run"]),
            ModuleOperation.ForMethod(typeof(EventCatalog), "events.catalog.list", "List event types", "Inspect registered contracts.",
                ModuleOperationKind.Query, nameof(EventCatalog.ListEventTypes), [typeof(EventCatalogQuery), typeof(CancellationToken)], ["events.catalog.read"]),
            ModuleOperation.ForMethod(typeof(EventCatalog), "events.catalog.get", "Get event type", "Inspect contract/schema metadata.",
                ModuleOperationKind.Query, nameof(EventCatalog.GetEventType), [typeof(string), typeof(CancellationToken)], ["events.catalog.read"]),
            ModuleOperation.ForMethod(typeof(EventCatalog), "events.modules.list", "List event modules", "Inspect declared module event surfaces, including empty surfaces.",
                ModuleOperationKind.Query, nameof(EventCatalog.ListEventModules), [typeof(CancellationToken)], ["events.catalog.read"]),
            ModuleOperation.ForMethod(typeof(EventCatalog), "events.modules.get", "Get module events", "Inspect one module's published/consumed events.",
                ModuleOperationKind.Query, nameof(EventCatalog.GetModuleEvents), [typeof(string), typeof(CancellationToken)], ["events.catalog.read"]),
            ModuleOperation.ForMethod(typeof(EventCatalog), "events.topology.get", "Get event topology", "Inspect configured module relationships; not a runtime trace.",
                ModuleOperationKind.Query, nameof(EventCatalog.GetEventTopology), [typeof(CancellationToken)], ["events.topology.read"])
        ]
    };
}
