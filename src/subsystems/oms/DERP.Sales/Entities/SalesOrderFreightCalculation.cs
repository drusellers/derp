using DERP.Data;

namespace DERP.Sales;

/// <summary>Immutable simulated quote, not a carrier purchase or cash receipt.</summary>
public sealed class SalesOrderFreightCalculation : Entity<Guid>
{
    private SalesOrderFreightCalculation() { }
    public SalesOrderFreightCalculation(Guid id, Guid orderId, Guid originId, Guid destinationId,
        string provider, string providerVersion, string serviceId, string serviceName, int? days, decimal amount,
        DateOnly plannedShipDate, DateOnly? estimatedDeliveryDate, string originCode, string originName,
        string originAddress, string destinationAddress, string request, string response,
        string? carrierId = null, string? carrierName = null)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || originId == Guid.Empty || destinationId == Guid.Empty
            || amount < 0 || decimal.Round(amount, 2) != amount || days < 1
            || days is > 365 || (days is null) != (estimatedDeliveryDate is null)
            || (days is { } duration && estimatedDeliveryDate != plannedShipDate.AddDays(duration))
            || (carrierId is null) != (carrierName is null))
            throw new ArgumentException("Invalid freight receipt.");
        Id = id; SalesOrderId = orderId; OriginWarehouseId = originId; DestinationId = destinationId;
        Provider = provider; ProviderVersion = providerVersion; ServiceId = serviceId; ServiceName = serviceName;
        CalendarDays = days; Amount = amount; PlannedShipDate = plannedShipDate; EstimatedDeliveryDate = estimatedDeliveryDate;
        CarrierId = carrierId; CarrierName = carrierName;
        OriginCode = originCode; OriginName = originName; OriginAddressJson = originAddress;
        DestinationAddressJson = destinationAddress; RequestJson = request; ResponseJson = response;
    }
    public Guid SalesOrderId { get; private set; }
    public Guid OriginWarehouseId { get; private set; }
    public Guid DestinationId { get; private set; }
    public string Provider { get; private set; } = "";
    public string ProviderVersion { get; private set; } = "";
    public bool Simulated { get; private set; } = true;
    public string Currency { get; private set; } = "USD";
    public string ServiceId { get; private set; } = "";
    public string ServiceName { get; private set; } = "";
    public string? CarrierId { get; private set; }
    public string? CarrierName { get; private set; }
    public int? CalendarDays { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly PlannedShipDate { get; private set; }
    public DateOnly? EstimatedDeliveryDate { get; private set; }
    public string OriginCode { get; private set; } = "";
    public string OriginName { get; private set; } = "";
    public string OriginAddressJson { get; private set; } = "";
    public string DestinationAddressJson { get; private set; } = "";
    public string RequestJson { get; private set; } = "";
    public string ResponseJson { get; private set; } = "";
}
