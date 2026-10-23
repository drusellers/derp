using System.Text.Json;
using DERP.Abstractions;

namespace DERP.Web.Pages;

/// <summary>Presentation of retained evidence only; never re-evaluates a decision.</summary>
public sealed record RecordedHistoryEntry(DateTimeOffset At, string Operation, string Outcome,
    string Actor, int DefinitionVersion, string Before, string After, string TraceJson, string EvidenceJson)
{
    public IReadOnlyList<DecisionStep> Steps()
    {
        try
        {
            return JsonSerializer.Deserialize<DecisionEvaluation>(TraceJson)?.Steps ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
