using System.Numerics;

namespace DERP.Stock;

/// <summary>A single item/warehouse's quantity and retained monetary value, not a rounded unit cost.</summary>
public sealed record CostPoolBalance(decimal Quantity, decimal Value);
public sealed record CostIssue(CostPoolBalance Remaining, decimal Value);
public sealed record CostTransfer(CostPoolBalance Source, CostPoolBalance Destination, decimal Value);

/// <summary>
/// Pure perpetual moving-average arithmetic. Callers own authorization, locking, date policy,
/// persistence and GL posting. This policy alone does not activate inventory costing.
/// </summary>
public static class MovingAverageCost
{
    private const decimal MaxQuantity = 999999999999999.9999m;
    private const decimal MaxValue = 99999999999999999.99m;

    /// <summary>Add an already allocated/rounded receipt value; do not recompute PO receipt amounts.</summary>
    public static CostPoolBalance Receive(CostPoolBalance pool, decimal quantity, decimal value)
    {
        Validate(pool);
        Quantity(quantity);
        Money(value);
        var result = new CostPoolBalance(checked(pool.Quantity + quantity), checked(pool.Value + value));
        Validate(result);
        return result;
    }

    public static CostIssue Issue(CostPoolBalance pool, decimal quantity)
    {
        Validate(pool);
        Quantity(quantity);
        if (quantity > pool.Quantity)
            throw new InvalidOperationException("Cannot cost an issue exceeding the pool quantity.");

        // Exact scaled integers avoid both decimal product overflow and rounding an average twice.
        // Inputs are nonnegative; half-up is therefore rounding away from zero.
        var cents = new BigInteger(pool.Value * 100m);
        var units = new BigInteger(quantity * 10000m);
        var totalUnits = new BigInteger(pool.Quantity * 10000m);
        var allocated = BigInteger.DivRem(cents * units, totalUnits, out var remainder);
        if (remainder * 2 >= totalUnits) allocated++;
        var value = (decimal)allocated / 100m;
        var remaining = new CostPoolBalance(pool.Quantity - quantity, pool.Value - value);
        Validate(remaining);
        return new CostIssue(remaining, value);
    }

    /// <summary>Carry the exact source allocation into the destination; never reprice a transfer.</summary>
    public static CostTransfer Transfer(CostPoolBalance source, CostPoolBalance destination, decimal quantity)
    {
        var issue = Issue(source, quantity);
        var received = Receive(destination, quantity, issue.Value);
        return new CostTransfer(issue.Remaining, received, issue.Value);
    }

    private static void Validate(CostPoolBalance pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        if (pool.Quantity < 0 || pool.Quantity > MaxQuantity || decimal.Round(pool.Quantity, 4) != pool.Quantity)
            throw new ArgumentOutOfRangeException(nameof(pool), "Pool quantity must be nonnegative numeric(19,4).");
        Money(pool.Value);
        if (pool.Quantity == 0 && pool.Value != 0)
            throw new ArgumentException("An empty pool cannot retain value.", nameof(pool));
    }

    private static void Quantity(decimal quantity)
    {
        if (quantity <= 0 || quantity > MaxQuantity || decimal.Round(quantity, 4) != quantity)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive numeric(19,4).");
    }

    private static void Money(decimal value)
    {
        if (value < 0 || value > MaxValue || decimal.Round(value, 2) != value)
            throw new ArgumentOutOfRangeException(nameof(value), "Value must be nonnegative numeric(19,2).");
    }
}
