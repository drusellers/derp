using DERP.Abstractions;

namespace DERP.GL;

/// <summary>Versioned manual lifecycle rules. Execution, retained receipts and graph export use this definition.</summary>
public static class GlJournalDecisions
{
    public static IReadOnlyList<string> Operations { get; } = Array.AsReadOnly(new[] { "Create", "CreateAdjustment", "Append", "Validate", "Post", "Cancel", "Reverse" });
    public static DecisionGraph Graph(string operation, int version = 1)
    {
        if (version != 1) throw new ArgumentOutOfRangeException(nameof(version));
        if (operation.EndsWith("Journal", StringComparison.Ordinal)) operation = operation[..^7];
        var checks = operation switch
        {
            "Create" or "CreateAdjustment" => new[] { ("absent", "The journal identity is unused?") },
            "Append" or "Cancel" => [("editable", "The journal is draft or validated?")],
            "Validate" or "Post" => [("editable", "The journal is draft or validated?"), ("posting_rules", "Balance, account and period checks allow posting?")],
            "Reverse" => [("posted", "The original journal is posted?"), ("original", "The journal is not itself a reversal?"),
                ("unreversed", "No full reversal exists?"), ("period", "The requested reversal period allows posting?")],
            _ => throw new ArgumentException("Unknown journal operation.")
        };
        var nodes = new List<DecisionNode> { new("manual", "The journal is owned by manual bookkeeping?", checks[0].Item1, "blocked") };
        nodes.AddRange(checks.Select((check, index) => new DecisionNode(check.Item1, check.Item2,
            index + 1 == checks.Length ? "allowed" : checks[index + 1].Item1, "blocked")));
        return new(operation + "Journal", version, "manual", nodes.AsReadOnly(), [new("allowed", "Operation allowed"), new("blocked", "Operation blocked")]);
    }

    internal static async Task<DecisionEvaluation> Evaluate(GlDbContext db, string operation, JournalEntry? journal, object request, CancellationToken ct)
    {
        var values = new Dictionary<string, bool>
        {
            ["manual"] = journal?.SourceModule is null, ["absent"] = journal is null,
            ["editable"] = journal?.Status is JournalEntryStatus.Draft or JournalEntryStatus.Validated,
            ["posted"] = journal?.Status == JournalEntryStatus.Posted, ["original"] = journal?.ReversesJournalId is null
        };
        string? error = null;
        if (operation is "Validate" or "Post" && journal is not null)
        {
            var preview = await new GlJournalOperations(db).ValidateAsync(journal.Id, ct);
            values["posting_rules"] = preview.CanPost; error = string.Join(" ", preview.Errors);
        }
        if (operation == "Reverse" && journal is not null && request is ReverseJournal reversal)
        {
            values["unreversed"] = !await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(db.JournalEntries, j => j.ReversesJournalId == journal.Id, ct);
            error = await GlPeriodEligibility.Preview(db, reversal.AccountingDate, ct, journal.LedgerId, journal.PostingIntent);
            values["period"] = reversal.AccountingDate != default && error is null;
        }
        var evaluation = Graph(operation).Evaluate(id => values.GetValueOrDefault(id));
        if (evaluation.Outcome != "allowed")
            throw new InvalidOperationException(!string.IsNullOrEmpty(error) ? error : $"{operation} journal is blocked by its current state or ownership.");
        return evaluation;
    }
}
