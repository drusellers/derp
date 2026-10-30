using System.Text.RegularExpressions;
using DERP.Abstractions;

namespace DERP.Web.Pages;

/// <summary>Read-only presentation of an already-authorized evaluation; never executes a graph.</summary>
public sealed record ActionPreview(string Process, OperationPreview Preview)
{
    public string Title => Humanize(Preview.Operation);
    public string Outcome => Humanize(Preview.Evaluation.Outcome);
    public string Status => Preview.Evaluation.Outcome.ToLowerInvariant() switch
    {
        "blocked" or "denied" or "error" => "blocked",
        "rejected" => "rejected",
        "accepted" or "ready" or "revised" or "cancelled" or "closed" or "prepared" or "posted"
            or "recorded" or "applied" or "assigned" or "scheduled" or "received" or "shipped"
            or "created" or "edited" or "refreshed" or "converted" => "ready",
        _ => "unknown"
    };
    public string Icon => Status switch { "blocked" => "×", "rejected" => "!", "ready" => "✓", _ => "−" };
    // Link only to catalogued definitions; process disambiguates shared operation names.
    public bool HasGraph => Setup.DecisionGraphsModel.Catalog.Any(e => e.Process == Process && e.Graph.Id == Preview.GraphId);
    private static string Humanize(string value)
    {
        var words = Regex.Replace(value, "(?<=[a-z0-9])(?=[A-Z])", " ").ToLowerInvariant();
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
