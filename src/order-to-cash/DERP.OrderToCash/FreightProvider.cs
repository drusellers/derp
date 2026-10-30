using DERP.Locations;

namespace DERP.OrderToCash;

public sealed record FreightService(string Id, string Name, int CalendarDays, decimal Amount);
public sealed record FreightRequest(Guid CommandId, Guid OrderId, LocationAddressData Origin,
    string DestinationJson, string ServiceId, DateOnly PlannedShipDate);
public sealed record FreightResult(string Provider, string ProviderVersion, bool Simulated,
    FreightService Service, string Currency, DateOnly EstimatedDeliveryDate);

public interface IFreightProvider
{
    Task<FreightResult> Quote(FreightRequest request, CancellationToken ct = default);
}

public sealed class SimulatedFreightProvider : IFreightProvider
{
    public const string DefaultService = "three-day";
    public static IReadOnlyList<FreightService> Services { get; } = Array.AsReadOnly(new[]
    {
        new FreightService("one-day", "1 day", 1, 30m),
        new FreightService("two-day", "2 days", 2, 20m),
        new FreightService("three-day", "3 days", 3, 10m)
    });
    public static FreightService Service(string id) => Services.SingleOrDefault(s => s.Id == id)
        ?? throw new ArgumentException("Choose a supported simulated freight service.");
    public Task<FreightResult> Quote(FreightRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        request.Origin.Normalize();
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DestinationJson);
        var service = Service(request.ServiceId);
        return Task.FromResult(new FreightResult("simulated", "1", true, service, "USD",
            request.PlannedShipDate.AddDays(service.CalendarDays)));
    }
}

public static class FreightOptions
{
    public const string OriginKey = "Freight:DefaultOriginLocationId";
    public const string ServiceKey = "Freight:DefaultService";
    public static IReadOnlyList<string> Keys { get; } = [OriginKey, ServiceKey];
    public static bool Ready(Location location) => location.IsActive && location.Address() is not null;
    public static void Validate(Location location, string service)
    {
        SimulatedFreightProvider.Service(service);
        if (!Ready(location)) throw new ArgumentException("Choose an active origin location with a complete postal address.");
        location.Address()!.Normalize();
    }
}
