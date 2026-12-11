using DERP.Data;

namespace DERP.Sales;

public sealed partial class SalesOrder
{
    public Guid? ShipToId { get; private set; }
    public Guid? BillToId { get; private set; }
    public string? ShipToSnapshotJson { get; private set; }
    public string? BillToSnapshotJson { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal ShippingAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal Total { get; private set; }
    public bool TaxRequired { get; private set; }
    public Guid? CurrentTaxCalculationId { get; private set; }
    public Guid? CurrentFreightCalculationId { get; private set; }
    internal void ApplyFreight(Guid id) { Require(OrderStatus.Draft); CurrentFreightCalculationId = id; }

    internal void SetDelivery(Guid shipToId, Guid? billToId, string shipToJson, string? billToJson, decimal shipping)
    {
        Require(OrderStatus.Draft);
        if (shipToId == Guid.Empty || billToId == Guid.Empty) throw new ArgumentException("Select valid addresses.");
        Money(shipping); Money(Subtotal + shipping);
        ShipToId = shipToId; BillToId = billToId; ShipToSnapshotJson = shipToJson; BillToSnapshotJson = billToJson;
        ShippingAmount = shipping; CurrentFreightCalculationId = null; TaxRequired = true; Reprice();
    }
    internal void CaptureImportedAddresses(Guid? shipToId, Guid? billToId, string? shipToJson, string? billToJson)
    {
        Require(OrderStatus.Draft);
        if (shipToId is { } ship)
        {
            SetDelivery(ship, billToId, shipToJson ?? throw new ArgumentException("A ship-to snapshot is required."), billToJson, 0);
            return;
        }
        if (billToId is null || billToId == Guid.Empty || billToJson is null)
            throw new ArgumentException("A reviewed bill-to identity and snapshot are required.");
        BillToId = billToId; BillToSnapshotJson = billToJson;
    }

    internal void ApplyTax(Guid calculationId, decimal amount)
    {
        Require(OrderStatus.Draft); Money(amount);
        if (!TaxRequired || calculationId == Guid.Empty) throw new InvalidOperationException("Configure delivery before calculating tax.");
        var total = Subtotal + ShippingAmount + amount; Money(total);
        CurrentTaxCalculationId = calculationId; TaxAmount = amount; Total = total;
    }
    private void Reprice()
    {
        Subtotal = lines.Sum(l => decimal.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));
        TaxAmount = 0; CurrentTaxCalculationId = null; Total = Subtotal + ShippingAmount; Money(Total);
    }
    private static void Money(decimal amount)
    { if (amount < 0 || amount > 99999999999999999.99m || decimal.Round(amount, 2) != amount) throw new ArgumentException("Amount must be nonnegative numeric(19,2)."); }
}

public sealed class SalesOrderTaxCalculation : Entity<Guid>
{
    private SalesOrderTaxCalculation() { }
    public SalesOrderTaxCalculation(Guid id, Guid orderId, string provider, string version, string providerId,
        bool simulated, string request, string response, string fingerprint, decimal total)
    { Id = id; SalesOrderId = orderId; Provider = provider; ProviderVersion = version; ProviderCalculationId = providerId;
      Simulated = simulated; RequestJson = request; ResponseJson = response; InputFingerprint = fingerprint; Total = total; }
    public Guid SalesOrderId { get; private set; }
    public string Provider { get; private set; } = "";
    public string ProviderVersion { get; private set; } = "";
    public string ProviderCalculationId { get; private set; } = "";
    public bool Simulated { get; private set; }
    public string RequestJson { get; private set; } = "";
    public string ResponseJson { get; private set; } = "";
    public string InputFingerprint { get; private set; } = "";
    public decimal Total { get; private set; }
}

public sealed class SalesOrderTax : Entity<Guid>
{
    private SalesOrderTax() { }
    public SalesOrderTax(Guid order, Guid calculation, Guid? line, string jurisdiction, string type, decimal taxable, decimal rate, decimal amount)
    { Id = Guid.NewGuid(); SalesOrderId = order; CalculationId = calculation; SalesOrderLineId = line;
      Jurisdiction = jurisdiction; TaxType = type; TaxableAmount = taxable; Rate = rate; Amount = amount; }
    public Guid SalesOrderId { get; private set; }
    public Guid CalculationId { get; private set; }
    public Guid? SalesOrderLineId { get; private set; }
    public string Jurisdiction { get; private set; } = "";
    public string TaxType { get; private set; } = "";
    public decimal TaxableAmount { get; private set; }
    public decimal Rate { get; private set; }
    public decimal Amount { get; private set; }
}
