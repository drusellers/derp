using DERP.Warehouse;

namespace DERP.OrderToCash;

public sealed record FreightService(string Id, string Name, int? CalendarDays, decimal Amount,
    string CarrierId = "demo-express", string CarrierName = "Demo Express");
public sealed record FreightRequest(Guid CommandId, Guid OrderId, WarehouseAddressData Origin,
    string DestinationJson, string ServiceId, DateOnly PlannedShipDate, FreightService? Selection = null, ShipViaSelection? ShipVia = null);
public sealed record FreightResult(string Provider, string ProviderVersion, bool Simulated,
    FreightService Service, string Currency, DateOnly? EstimatedDeliveryDate);

public interface IFreightProvider
{
    Task<FreightResult> Quote(FreightRequest request, CancellationToken ct = default);
}

public sealed class SimulatedFreightProvider : IFreightProvider
{
    public const string DefaultService = "three-day";
    public static IReadOnlyList<FreightService> Services => FreightCatalog.Services(FreightCatalog.Defaults);
    public static FreightService Service(string id) => FreightCatalog.Service(FreightCatalog.Defaults, id);
    public Task<FreightResult> Quote(FreightRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        request.Origin.Normalize();
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DestinationJson);
        var service = request.Selection ?? Service(request.ServiceId);
        return Task.FromResult(new FreightResult("simulated", request.Selection is null ? "1" : "2", true, service, "USD",
            service.CalendarDays is { } days ? request.PlannedShipDate.AddDays(days) : null));
    }
}

public static class FreightOptions
{
    public const string OriginKey = "Freight:DefaultOriginWarehouseId";
    public const string ServiceKey = "Freight:DefaultService";
    public static IReadOnlyList<string> Keys { get; } = [OriginKey, ServiceKey, FreightCatalog.Key, ShipViaCatalog.Key, ShipViaCatalog.DefaultKey];
    public static bool Ready(WarehouseFacility warehouse) => warehouse.IsActive && warehouse.Address() is not null;
    public static void Validate(WarehouseFacility warehouse, string service, IReadOnlyList<FreightCarrier>? carriers = null)
    {
        FreightCatalog.Service(carriers ?? FreightCatalog.Defaults, service);
        if (!Ready(warehouse)) throw new ArgumentException("Choose an active origin warehouse with a complete postal address.");
        warehouse.Address()!.Normalize();
    }
}
