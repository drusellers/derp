using DERP.Data;
using DERP.Warehouse;

namespace DERP.WarehouseManagement;

public enum OutboundStatus { Draft, Released, InProgress, Ready, Dispatched, Cancelled }
public enum PickWorkStatus { Requested, Released, InProgress, Completed, Cancelled }
public enum PickConfirmationKind { Pick, Unpick, Short }

/// <summary>Physical execution intent, separate from Sales' immutable dispatch result.</summary>
public sealed class OutboundShipment : Entity<Guid>
{
    private OutboundShipment() { }
    internal OutboundShipment(Guid id, Guid orderId, Guid warehouseId, Guid? stagingBinId,
        bool pickingRequired, bool packingRequired)
    {
        Id = id; OrderId = orderId; WarehouseId = warehouseId; StagingBinId = stagingBinId;
        PickingRequired = pickingRequired; PackingRequired = packingRequired;
    }
    public string Number { get; private set; } = "";
    public Guid OrderId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid? StagingBinId { get; private set; }
    public bool PickingRequired { get; private set; }
    public bool PackingRequired { get; private set; }
    public OutboundStatus Status { get; private set; }
    public Guid? DispatchId { get; private set; }
    private readonly List<OutboundLine> lines = [];
    private readonly List<Carton> cartons = [];
    public IReadOnlyCollection<OutboundLine> Lines => lines.AsReadOnly();
    public IReadOnlyCollection<Carton> Cartons => cartons.AsReadOnly();
    internal void AddLine(OutboundLine line) => lines.Add(line);
    internal void Release()
    {
        Require(OutboundStatus.Draft);
        Status = OutboundStatus.Released;
    }
    internal void Start()
    {
        if (Status is not (OutboundStatus.Released or OutboundStatus.InProgress))
            throw new InvalidOperationException("Release this shipment before starting work.");
        Status = OutboundStatus.InProgress;
    }
    internal void RequireEditable()
    {
        if (Status is not (OutboundStatus.Released or OutboundStatus.InProgress))
            throw new InvalidOperationException("Reopen ready work before changing it; dispatched history cannot be edited.");
    }
    internal Carton AddCarton(Guid id, string label)
    {
        RequireEditable();
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        label = label.Trim();
        if (label.Length > 100 || cartons.Any(c => c.Label == label))
            throw new ArgumentException("Use a unique carton label of at most 100 characters within this shipment.");
        var carton = new Carton(id, Id, label); cartons.Add(carton); return carton;
    }
    internal decimal Packed(Guid lineId) => cartons.SelectMany(c => c.Contents).Where(c => c.LineId == lineId).Sum(c => c.Quantity);
    internal void Ready()
    {
        RequireEditable();
        if (lines.Sum(l => l.Executable(PickingRequired)) <= 0
            || PickingRequired && lines.Any(l => l.Picked + l.Shorted != l.Planned))
            throw new InvalidOperationException("Confirm or short all pick quantities before marking ready. At least one unit must ship.");
        if (cartons.Any(c => c.Contents.Count > 0 && !c.IsClosed)
            || lines.Any(l => Packed(l.Id) > l.Executable(PickingRequired))
            || PackingRequired && lines.Any(l => Packed(l.Id) != l.Executable(PickingRequired)))
            throw new InvalidOperationException("Close nonempty cartons and pack the required quantities before marking ready.");
        Status = OutboundStatus.Ready;
    }
    internal void Reopen()
    {
        Require(OutboundStatus.Ready); Status = OutboundStatus.InProgress;
    }
    internal void Dispatch(Guid dispatchId)
    {
        Require(OutboundStatus.Ready); DispatchId = dispatchId; Status = OutboundStatus.Dispatched;
    }
    internal void Cancel()
    {
        if (Status is OutboundStatus.Dispatched or OutboundStatus.Cancelled
            || lines.Any(l => l.Picked != 0) || cartons.SelectMany(c => c.Contents).Any())
            throw new InvalidOperationException("Unpack and unpick before cancellation. Dispatched shipments require compensating transactions.");
        Status = OutboundStatus.Cancelled;
    }
    private void Require(OutboundStatus state)
    {
        if (Status != state) throw new InvalidOperationException($"Shipment must be {state}.");
    }
}

public sealed class OutboundLine : Entity<Guid>
{
    private OutboundLine() { }
    internal OutboundLine(Guid shipmentId, Guid orderLineId, Guid itemId, Guid sourceBinId, decimal planned,
        string itemNumber, string description, string stockingUnit)
    {
        Id = Guid.NewGuid(); ShipmentId = shipmentId; OrderLineId = orderLineId;
        ItemId = itemId; SourceBinId = sourceBinId; Planned = planned;
        ItemNumber = itemNumber; Description = description; StockingUnit = stockingUnit;
    }
    public Guid ShipmentId { get; private set; }
    public Guid OrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid SourceBinId { get; private set; }
    public string ItemNumber { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string StockingUnit { get; private set; } = "";
    public decimal Planned { get; private set; }
    public decimal Picked { get; private set; }
    public decimal Shorted { get; private set; }
    public decimal Executable(bool picking) => picking ? Picked : Planned - Shorted;
    internal void Confirm(PickConfirmationKind kind, decimal quantity)
    {
        AllocationPolicy.RequireQuantity(quantity);
        switch (kind)
        {
            case PickConfirmationKind.Pick when quantity <= Planned - Picked - Shorted: Picked += quantity; break;
            case PickConfirmationKind.Unpick when quantity <= Picked: Picked -= quantity; break;
            case PickConfirmationKind.Short when quantity <= Planned - Picked - Shorted: Shorted += quantity; break;
            default: throw new InvalidOperationException("Confirmation exceeds outstanding work.");
        }
    }
}

/// <summary>Picking-specific assignment. Other task types can share conventions without sharing this entity.</summary>
public sealed class PickTicket : Entity<Guid>
{
    private PickTicket() { }
    internal PickTicket(Guid shipmentId) { Id = Guid.NewGuid(); ShipmentId = shipmentId; }
    public string Number { get; private set; } = "";
    public Guid ShipmentId { get; private set; }
    public string? AssignedTo { get; private set; }
    public PickWorkStatus Status { get; private set; }
    internal void Release() { Status = PickWorkStatus.Released; }
    internal void Assign(string worker)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worker);
        if (worker.Trim().Length > 200 || Status is not (PickWorkStatus.Released or PickWorkStatus.InProgress))
            throw new InvalidOperationException("Assign released or active picking work to a valid worker.");
        AssignedTo = worker.Trim();
    }
    internal void Start(string worker)
    {
        if (Status is not (PickWorkStatus.Released or PickWorkStatus.InProgress) || AssignedTo != worker)
            throw new InvalidOperationException("Claim or assign the ticket before starting it.");
        Status = PickWorkStatus.InProgress;
    }
    internal void Complete() => Status = PickWorkStatus.Completed;
    internal void Reopen() => Status = PickWorkStatus.InProgress;
    internal void Cancel() => Status = PickWorkStatus.Cancelled;
}

public sealed class PickConfirmation : Entity<Guid>
{
    private PickConfirmation() { }
    internal PickConfirmation(Guid commandId, Guid ticketId, Guid lineId, PickConfirmationKind kind,
        decimal quantity, DateOnly date, string reason, Guid? movementId, Guid? grantId)
    {
        Id = commandId; TicketId = ticketId; LineId = lineId; Kind = kind;
        Quantity = quantity; Date = date; Reason = reason; MovementId = movementId; ResultGrantId = grantId;
    }
    public Guid TicketId { get; private set; }
    public Guid LineId { get; private set; }
    public PickConfirmationKind Kind { get; private set; }
    public decimal Quantity { get; private set; }
    public DateOnly Date { get; private set; }
    public string Reason { get; private set; } = "";
    public Guid? MovementId { get; private set; }
    public Guid? ResultGrantId { get; private set; }
}

public sealed class Carton : Entity<Guid>
{
    private Carton() { }
    internal Carton(Guid id, Guid shipmentId, string label) { Id = id; ShipmentId = shipmentId; Label = label; }
    public Guid ShipmentId { get; private set; }
    public string Label { get; private set; } = "";
    public bool IsClosed { get; private set; }
    private readonly List<CartonContent> contents = [];
    public IReadOnlyCollection<CartonContent> Contents => contents.AsReadOnly();
    internal void SetQuantity(Guid lineId, decimal quantity)
    {
        if (IsClosed) throw new InvalidOperationException("Reopen the carton before changing its contents.");
        if (quantity < 0) throw new ArgumentException("Use a nonnegative packed quantity.");
        if (quantity != 0) AllocationPolicy.RequireQuantity(quantity);
        var content = contents.SingleOrDefault(c => c.LineId == lineId);
        if (quantity == 0) { if (content is not null) contents.Remove(content); }
        else if (content is null) contents.Add(new CartonContent(Id, lineId, quantity));
        else content.SetQuantity(quantity);
    }
    internal void SetClosed(bool closed)
    {
        if (closed && contents.Count == 0) throw new InvalidOperationException("Pack the carton before closing it.");
        IsClosed = closed;
    }
}

public sealed class CartonContent : Entity<Guid>
{
    private CartonContent() { }
    internal CartonContent(Guid cartonId, Guid lineId, decimal quantity)
    { Id = Guid.NewGuid(); CartonId = cartonId; LineId = lineId; Quantity = quantity; }
    public Guid CartonId { get; private set; }
    public Guid LineId { get; private set; }
    public decimal Quantity { get; private set; }
    internal void SetQuantity(decimal quantity) => Quantity = quantity;
}

public sealed class WarehouseCommand : Entity<Guid>
{
    private WarehouseCommand() { }
    internal WarehouseCommand(Guid id, Guid resourceId, string operation, string request, string actor, string result)
    { Id = id; ResourceId = resourceId; Operation = operation; Request = request; Actor = actor; ResultJson = result; }
    public Guid ResourceId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public string ResultJson { get; private set; } = "";
}
