using DERP.Abstractions.Modules;

namespace DERP.ModuleManagement;

internal static class ModuleInterfaceCoverageProjection
{
    private static readonly ModuleInterface[] Interfaces = Enum.GetValues<ModuleInterface>();

    public static ModuleInterfaceCoverage Build(ModuleDefinition module, IReadOnlyList<ModuleSurfaceContribution> surfaces,
        IReadOnlySet<ModuleInterface> assessed, IReadOnlyList<string> unavailable)
    {
        var bindings = surfaces.Where(s => s.OperationId is not null).ToLookup(s => (s.OperationId, s.Channel));
        var rows = (from operation in module.Operations.OrderBy(o => o.Id, StringComparer.Ordinal)
                    from channel in Interfaces
                    select Describe(operation, channel)).ToArray();
        var required = rows.Where(r => r.Expectation == InterfaceExpectation.Required).ToArray();
        var unassessed = Count(InterfaceCoverageState.Unassessed);
        return new(Array.AsReadOnly(rows), new(required.Length, required.Length - unassessed,
            Count(InterfaceCoverageState.Supported), Count(InterfaceCoverageState.Partial), Count(InterfaceCoverageState.Missing), unassessed));

        int Count(InterfaceCoverageState state) => required.Count(r => r.State == state);

        ModuleInterfaceCoverageRow Describe(ModuleOperationDefinition operation, ModuleInterface channel)
        {
            var name = channel.ToString().ToLowerInvariant();
            var expectation = operation.InterfaceExpectations.SingleOrDefault(e => e.Interface == channel);
            var entries = bindings[(operation.Id, name)];
            var verified = entries.Where(s => s.BindingVerified && s.Executable).ToArray();
            var declared = entries.Where(s => !s.BindingVerified).ToArray();
            var unavailableReason = unavailable.FirstOrDefault(u => u == name || u.StartsWith(name + ":", StringComparison.Ordinal));
            (InterfaceCoverageState state, string? reason) result;
            if (verified.Length > 0)
            {
                var limits = verified.All(s => s.CoverageLimit is not null)
                    ? string.Join("; ", verified.Select(s => s.CoverageLimit).Distinct(StringComparer.Ordinal)) : null;
                var drift = expectation is { Expectation: InterfaceExpectation.Excluded or InterfaceExpectation.NotApplicable }
                    ? $"Verified adapter contradicts the declared exception: {expectation.Reason}" : null;
                result = (limits is null ? InterfaceCoverageState.Supported : InterfaceCoverageState.Partial,
                    drift is null ? limits : limits is null ? drift : drift + " " + limits);
            }
            else if (expectation is { Expectation: InterfaceExpectation.Excluded or InterfaceExpectation.NotApplicable })
                result = (expectation.Expectation == InterfaceExpectation.Excluded ? InterfaceCoverageState.Excluded
                    : InterfaceCoverageState.NotApplicable, expectation.Reason);
            else if (unavailableReason is not null || !assessed.Contains(channel))
                result = (InterfaceCoverageState.Unassessed, unavailableReason is null ? "This host did not inspect this interface."
                    : $"Interface inspection unavailable ({unavailableReason}).");
            else if (expectation?.Expectation == InterfaceExpectation.Required)
                result = (InterfaceCoverageState.Missing, "Expected by the owner; no verified executable binding in this host.");
            else
                result = (InterfaceCoverageState.Unassessed, "The owner has not declared an expectation and no binding was verified.");

            return new(module.QualifiedKey, operation.Id, operation.BusinessCapabilityId, channel, expectation?.Expectation,
                result.state, result.reason, Array.AsReadOnly(verified.Select(s => s.Id).ToArray()),
                Array.AsReadOnly(declared.Select(s => s.Id).ToArray()));
        }
    }
}
