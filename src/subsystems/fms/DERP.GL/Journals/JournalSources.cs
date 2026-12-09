namespace DERP.GL;

public sealed record JournalSource(string Id, string Name);

/// <summary>Registered code-owned origins. Null SourceModule remains the compatible manual representation.</summary>
public static class JournalSources
{
    public static IReadOnlyList<JournalSource> All { get; } = Array.AsReadOnly(new[]
    {
        new JournalSource("manual", "Manual bookkeeping"), new("receivables", "Receivables"),
        new("purchasing.receipts", "Purchase receipt accrual"), new("payables.invoices", "Vendor invoices"),
        new("payables.payments", "Vendor payments")
    });

    internal static void Require(string? source)
    {
        if (!All.Any(s => s.Id == (source ?? "manual")))
            throw new ArgumentException("The financial journal source is not registered.");
    }
}
