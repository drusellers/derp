using System.Text.Json.Serialization;

namespace DERP.Abstractions.Modules;

[JsonConverter(typeof(JsonStringEnumConverter<ModuleInterface>))]
public enum ModuleInterface
{
    [JsonStringEnumMemberName("http")] Http,
    [JsonStringEnumMemberName("cli")] Cli,
    [JsonStringEnumMemberName("ui")] Ui,
    [JsonStringEnumMemberName("mcp")] Mcp
}

[JsonConverter(typeof(JsonStringEnumConverter<InterfaceExpectation>))]
public enum InterfaceExpectation
{
    [JsonStringEnumMemberName("required")] Required,
    [JsonStringEnumMemberName("excluded")] Excluded,
    [JsonStringEnumMemberName("not-applicable")] NotApplicable
}

/// <summary>Owner policy, not evidence that an interface exists or is callable by a given user.</summary>
public sealed record ModuleInterfaceExpectation(ModuleInterface Interface, InterfaceExpectation Expectation, string? Reason = null);

[JsonConverter(typeof(JsonStringEnumConverter<InterfaceCoverageState>))]
public enum InterfaceCoverageState
{
    [JsonStringEnumMemberName("supported")] Supported,
    [JsonStringEnumMemberName("partial")] Partial,
    [JsonStringEnumMemberName("missing")] Missing,
    [JsonStringEnumMemberName("excluded")] Excluded,
    [JsonStringEnumMemberName("not-applicable")] NotApplicable,
    [JsonStringEnumMemberName("unassessed")] Unassessed
}

public sealed record ModuleInterfaceCoverageRow(string ModuleKey, string OperationId, BusinessCapabilityId? BusinessCapabilityId,
    ModuleInterface Interface, InterfaceExpectation? Expectation, InterfaceCoverageState State, string? Reason,
    IReadOnlyList<string> VerifiedSurfaceIds, IReadOnlyList<string> DeclaredSurfaceIds);

/// <summary>Only required and assessed pairs enter the denominator; unassessed required pairs are reported separately.</summary>
public sealed record ModuleInterfaceCoverageTotals(int Required, int AssessedRequired, int Supported, int Partial, int Missing, int UnassessedRequired);

public sealed record ModuleInterfaceCoverage(IReadOnlyList<ModuleInterfaceCoverageRow> Rows, ModuleInterfaceCoverageTotals Totals);
