using System.Data;
using DERP.Abstractions;
using Npgsql;

namespace DERP.Planning;

public sealed record PlanningIssue(string Code, Guid DocumentId, Guid? LineId, decimal? Quantity, string Explanation);
public sealed record StockEvidence(Guid MovementId, Guid Version);
public sealed record ShortagePreview(Guid ItemId, string ItemNumber, string StockingUnit, Guid WarehouseId,
    DateOnly PlanningDate, DateTimeOffset EvaluatedAt, Guid ItemVersion, Guid WarehouseVersion,
    decimal OnHand, IReadOnlyList<StockEvidence> StockEvidence, IReadOnlyList<PlanningSupply> Supply,
    IReadOnlyList<SupplierLeadTime> Suppliers, ShortageCalculation Calculation, IReadOnlyList<PlanningIssue> Issues)
{
    public bool IsComplete => Issues.Count == 0;
}

/// <summary>Current-snapshot, advisory planning. No historical as-of balance, reservations, writes or automatic buying.</summary>
public sealed class PlanningOperations(NpgsqlDataSource dataSource, TimeProvider timeProvider, IOperationAuthorizer authorizer)
{
    public async Task<ShortagePreview> PreviewShortages(Guid itemId, Guid warehouseId, DateOnly planningDate, CancellationToken ct = default)
    {
        if (itemId == Guid.Empty || warehouseId == Guid.Empty || planningDate == default)
            throw new ArgumentException("Item, warehouse and planning date are required.");
        await Require("ReadPlanning", itemId, ct);
        await Require("ReadPlanning", warehouseId, ct);
        await Require("ReadStock", itemId, ct);
        await Require("ReadStock", warehouseId, ct);
        await Require("ReadSupplierItems", itemId, ct);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync(ct);
        var preview = await PreviewInTransaction(connection, transaction, itemId, warehouseId, planningDate, ct);
        await transaction.CommitAsync(ct);
        return preview;
    }

    // Proposal commands use the very same facts/netting inside their serializable write transaction.
    internal async Task<ShortagePreview> PreviewInTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid itemId, Guid warehouseId, DateOnly planningDate, CancellationToken ct)
    {
        var scope = new PlanningScope(itemId, warehouseId);
        var facts = await new PlanningFactReader(connection, transaction, authorizer)
            .Read([scope], planningDate, timeProvider.GetUtcNow(), true, ct, includeIntent: false);
        return facts[scope].Snapshot;
    }

    private async Task Require(string operation, Guid resourceId, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, resourceId, ct)) throw new UnauthorizedAccessException("Planning access denied; no partial plan is returned.");
    }
}
