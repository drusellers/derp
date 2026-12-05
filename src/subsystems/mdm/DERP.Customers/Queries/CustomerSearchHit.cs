namespace DERP.Customers;

/// <summary>A read-only customer search projection. Scores are relative to the current query, not probabilities.</summary>
public sealed record CustomerSearchHit
{
    public Guid Id { get; init; }
    public required string Number { get; init; }
    public required string Name { get; init; }
    public string? ContactName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public bool IsActive { get; init; }
    public float Score { get; init; }
}
