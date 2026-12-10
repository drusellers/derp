namespace DERP.Web.Pages;

/// <summary>Browser selection only; operations recheck eligibility, reservations and rounding in their transaction.</summary>
public sealed class InvoiceSelectionInput
{
    public string Mode { get; set; } = "All";
    public Dictionary<Guid, decimal?> Quantities { get; set; } = [];

    public IReadOnlyDictionary<Guid, decimal>? Selected()
    {
        if (Mode == "All") return null;
        if (Mode != "Selected") throw new ArgumentException("Choose all remaining or selected invoice quantities.");
        if (Quantities.Any(p => p.Value < 0))
            throw new ArgumentException("Invoice quantities cannot be negative. Use zero or blank to omit a line.");
        var selected = Quantities.Where(p => p.Value > 0).ToDictionary(p => p.Key, p => p.Value!.Value);
        if (selected.Count == 0) throw new ArgumentException("Select at least one positive invoice quantity.");
        return selected;
    }
}

public sealed record InvoiceQuantityRow(Guid Id, string Label, decimal Total, decimal Reserved, decimal Posted)
{
    public decimal Available => Total - Reserved - Posted;
}
public sealed record InvoiceSelectionEditor(InvoiceSelectionInput InvoiceSelection, IReadOnlyList<InvoiceQuantityRow> Rows, bool Purchasing);
