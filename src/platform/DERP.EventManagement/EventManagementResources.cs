using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class EventManagementResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        new("events.events", "DERP.EventManagement", "Integration events", "Immutable scoped CloudEvents and indexed business references.", DataClass.Transaction, "Event UUID", [], "Trusted transactional publication only; no administrative fabrication/edit/delete or event sourcing."),
        new("events.subscriptions", "DERP.EventManagement", "Event subscriptions", "Code-owned identities with audited operational pause/resume.", DataClass.Configuration, "Subscription UUID and stable key", ["events.events"], "Pause stops new claims, not fan-out; unavailable code is never executable."),
        new("events.deliveries", "DERP.EventManagement", "Event deliveries", "Durable leased at-least-once delivery state.", DataClass.Transaction, "Delivery UUID; unique event/subscription", ["events.events", "events.subscriptions"], "Only audited dead-letter redrive; lifetime attempt history is retained."),
        new("events.attempts", "DERP.EventManagement", "Delivery attempts", "Retained technical execution outcomes.", DataClass.Transaction, "Attempt UUID and delivery/lifetime number", ["events.deliveries"], "No lease tokens, raw exceptions or payloads in metadata; no CRUD.")
    ]);
}
