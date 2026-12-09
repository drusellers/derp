using DERP.Data;
using DERP.Abstractions;
using System.Text.Json;

namespace DERP.Planning;

public sealed record ProposalCoverage(Guid OrderId, Guid LineId, decimal Quantity);
public sealed record ProposalSelection(Guid ProposalId, Guid Version, decimal Quantity, [property: System.Text.Json.Serialization.JsonRequired] decimal UnitCost);
public sealed record ProposalRefresh(Guid CommandId, Guid ItemId, Guid WarehouseId, DateOnly PlanningDate);
public sealed record ProposalConversion(Guid CommandId, Guid ItemId, Guid WarehouseId, DateOnly PlanningDate,
    Guid VendorId, DateOnly OrderDate, IReadOnlyList<ProposalSelection> Selections);
public sealed record ProposalResult(Guid CommandId, DecisionEvaluation Evaluation, IReadOnlyList<Guid> ProposalIds,
    Guid? PurchaseOrderId = null);
public sealed record ProposalException(string Code, Guid SourceId, decimal Quantity, string Explanation);
public sealed record ProposalPlan(ShortagePreview Snapshot, ShortageCalculation Calculation, IReadOnlyList<ProposalException> Exceptions);
public sealed record ProposalDetail(PurchaseProposal Proposal, IReadOnlyList<ProposalAllocation> Allocations,
    IReadOnlyList<ProposalOperation> History)
{
    public ProposalStockChangeSummary StockChanges { get; init; } = ProposalStockChangeSummary.Empty;
}

/// <summary>A retained recommendation, not stock reservation or a commercial commitment.</summary>
public sealed class PurchaseProposal : Entity<Guid>
{
    private PurchaseProposal() { }
    internal PurchaseProposal(Guid itemId, Guid warehouseId, DateOnly date, decimal quantity,
        Guid refreshId, string coverage, string evidence)
    {
        Id = Guid.NewGuid(); ItemId = itemId; WarehouseId = warehouseId; NeedDate = date;
        Quantity = quantity; RefreshId = refreshId; CoverageJson = coverage; EvidenceJson = evidence;
    }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly NeedDate { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal ConvertedQuantity { get; private set; }
    public bool Superseded { get; private set; }
    public Guid RefreshId { get; private set; }
    public Guid? SupersededById { get; private set; }
    public string CoverageJson { get; private set; } = "";
    public string EvidenceJson { get; private set; } = "";
    public decimal Remaining => Superseded ? 0 : Quantity - ConvertedQuantity;
    internal void Supersede(Guid commandId) { Superseded = true; SupersededById = commandId; }
    internal void Convert(decimal quantity)
    {
        if (quantity <= 0 || quantity > Remaining) throw new InvalidOperationException("Proposal quantity is no longer available.");
        ConvertedQuantity += quantity;
    }
    public IReadOnlyList<ProposalCoverage> Coverage() => JsonSerializer.Deserialize<ProposalCoverage[]>(CoverageJson)!;
}

/// <summary>Immutable demand-to-PO-line linkage; current PO state determines whether intent still covers demand.</summary>
public sealed class ProposalAllocation : Entity<Guid>
{
    private ProposalAllocation() { }
    internal ProposalAllocation(Guid proposalId, Guid commandId, Guid orderId, Guid lineId, decimal quantity, string coverage)
    {
        Id = Guid.NewGuid(); ProposalId = proposalId; CommandId = commandId;
        PurchaseOrderId = orderId; PurchaseOrderLineId = lineId; Quantity = quantity; CoverageJson = coverage;
    }
    public Guid ProposalId { get; private set; }
    public Guid CommandId { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public decimal Quantity { get; private set; }
    public string CoverageJson { get; private set; } = "";
}

public sealed class ProposalOperation : Entity<Guid>
{
    private ProposalOperation() { }
    internal ProposalOperation(Guid id, Guid item, Guid warehouse, string verb, string actor, string request,
        string evidence, ProposalResult result)
    {
        Id = id; ItemId = item; WarehouseId = warehouse; Operation = verb; Actor = actor; Request = request;
        EvidenceJson = evidence; ResultJson = JsonSerializer.Serialize(result);
    }
    public long Sequence { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string EvidenceJson { get; private set; } = "";
    public string ResultJson { get; private set; } = "";
    public ProposalResult Result() => JsonSerializer.Deserialize<ProposalResult>(ResultJson)!;
}

internal sealed class ProposalScope : Entity<Guid>
{
    private ProposalScope() { }
    internal ProposalScope(Guid item, Guid warehouse) { Id = Guid.NewGuid(); ItemId = item; WarehouseId = warehouse; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid? LastRefreshId { get; private set; }
    public string? LastObservedSnapshot { get; private set; }
    internal void Observe(Guid refreshId, string snapshot) { LastRefreshId = refreshId; LastObservedSnapshot = snapshot; }
}
