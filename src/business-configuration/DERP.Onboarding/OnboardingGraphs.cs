using DERP.Abstractions;

namespace DERP.Onboarding;

public static class OnboardingGraphs
{
    public static DecisionGraph Get(string operation, int version = 1)
    {
        if (version != 1 || !new[] { "Start", "Record", "Promote", "ChangeItem", "Link", "Verify", "Complete", "Cancel", "RegisterAttachment" }.Contains(operation))
            throw new ArgumentException("Unknown onboarding operation/version.");
        var gates = operation switch
        {
            "Verify" => new[] { ("active", "Onboarding is active?"), ("editable", "Item is editable?"), ("dependencies", "All dependencies are completed?"), ("content", "Required answer or decision is recorded?"), ("reference", "Required configuration reference is present and valid?") },
            "Complete" => [("active", "Onboarding is active?"), ("required", "All required items have been verified?")],
            "Start" => [("available", "No active onboarding exists?")],
            _ => new[] { ("active", "Onboarding is active?") }
        };
        return new("onboarding." + operation, version, "permitted",
            new[] { new DecisionNode("permitted", "Actor may perform this operation?", gates[0].Item1, "denied") }
            .Concat(gates.Select((g, i) => new DecisionNode(g.Item1, g.Item2, i + 1 == gates.Length ? "allowed" : gates[i + 1].Item1, "blocked"))).ToArray(),
            [new("allowed", "Allowed"), new("blocked", "Resolve onboarding prerequisites"), new("denied", "Permission denied")]);
    }
}
