namespace DERP.Web.UserInterfaceManagement;

/// <summary>Reject invalid code-owned registrations before serving requests; no persistence reads.</summary>
public sealed class UiRegistryValidationService(UiCapabilityRegistry registry) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        registry.Validate();
        return Task.CompletedTask;
    }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
