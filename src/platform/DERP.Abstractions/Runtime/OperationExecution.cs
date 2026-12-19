using System.Diagnostics;
using DERP.Abstractions.Modules;

namespace DERP.Abstractions.Runtime;

public enum OperationInterface { Unknown, Http, Browser, Cli, Mcp, ScheduledJob, Event }
public enum OperationHost { Unknown, Server, Cli }

/// <summary>Code-owned attribution only; never a grant, business record, or invocation payload.</summary>
public sealed record OperationAttribution(string? ModuleKey, string? OperationId, BusinessCapabilityId? CapabilityId,
    OperationInterface Interface, OperationHost Host)
{
    public void ApplyTags(Activity activity) => activity
        .SetTag("derp.module.key", ModuleKey ?? "unknown")
        .SetTag("derp.operation.id", OperationId ?? "unknown")
        .SetTag("derp.capability.id", CapabilityId?.Value ?? "unknown")
        .SetTag("derp.interface", Interface switch
        {
            OperationInterface.Http => "http", OperationInterface.Browser => "browser", OperationInterface.Cli => "cli",
            OperationInterface.Mcp => "mcp", OperationInterface.ScheduledJob => "scheduled-job", OperationInterface.Event => "event",
            _ => "unknown"
        })
        .SetTag("derp.host", Host switch { OperationHost.Server => "server", OperationHost.Cli => "cli", _ => "unknown" });
}

/// <summary>Async-flow attribution independent of sampling. Scopes belong to awaited execution boundaries.</summary>
public static class OperationExecution
{
    public const string SourceName = "DERP.Operations";
    private static readonly ActivitySource Source = new(SourceName);
    private static readonly AsyncLocal<Scope?> Ambient = new();
    private static readonly OperationAttribution Unknown = new(null, null, null, OperationInterface.Unknown, OperationHost.Unknown);

    public static OperationAttribution Current => LiveScope()?.Attribution ?? Unknown;

    private static Scope? LiveScope()
    {
        var current = Ambient.Value;
        // Captured execution contexts cannot claim a completed operation or an ended origin.
        for (var scope = current; scope is not null; scope = scope.Inherited)
            if (scope.IsClosed) return null;
        return current;
    }

    /// <summary>Starts a new origin without inheriting the caller's operation identity.</summary>
    public static IDisposable BeginOrigin(OperationInterface @interface, OperationHost host) =>
        new Scope(Unknown with { Interface = @interface, Host = host }, newOrigin: true);

    /// <summary>Call from the owning application boundary with the same definition contributed to the module.</summary>
    public static IDisposable BeginOperation(string moduleKey, ModuleOperationDefinition operation)
    {
        var inherited = LiveScope();
        var attribution = (inherited?.Attribution ?? Unknown) with
        {
            ModuleKey = moduleKey, OperationId = operation.Id, CapabilityId = operation.BusinessCapabilityId
        };
        return new Scope(attribution, newOrigin: false, inherited);
    }

    private sealed class Scope : IDisposable
    {
        private readonly Scope? previous = Ambient.Value;
        private readonly Activity? activity;
        private int closed;
        public OperationAttribution Attribution { get; }
        public Scope? Inherited { get; }
        public bool IsClosed => Volatile.Read(ref closed) != 0;

        public Scope(OperationAttribution attribution, bool newOrigin, Scope? inherited = null)
        {
            Attribution = attribution;
            Inherited = inherited;
            Ambient.Value = this;
            if (!newOrigin && (activity = Source.StartActivity("operation.execute", ActivityKind.Internal)) is not null)
                attribution.ApplyTags(activity);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            if (ReferenceEquals(Ambient.Value, this)) Ambient.Value = previous;
            activity?.Dispose();
        }
    }
}
