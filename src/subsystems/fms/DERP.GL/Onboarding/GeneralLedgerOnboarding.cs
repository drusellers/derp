using DERP.Abstractions.Onboarding;

namespace DERP.GL;

public sealed class GeneralLedgerOnboarding : IOnboardingContributor
{
    public string ModuleId => "GL";
    public IEnumerable<OnboardingSectionDefinition> GetSections()
    {
        yield return new()
        {
            Id = "gl.setup", Version = 2, Title = "General Ledger setup",
            Items = [
                new() { Id = "gl.fiscal-year", Version = 2, Title = "Review calendar-year accounting periods", Kind = OnboardingItemKind.Task, Order = 10,
                    RequiresReference = true, AllowedReferences = [new("GL", "accounting-period")],
                    Description = "Create the January–December year in General Ledger, then link a month as representative evidence. Review all twelve periods or use the accounting-periods FDD prerequisite check. Other fiscal calendars remain unsupported; this task never creates, closes or reopens periods." },
                new() { Id = "gl.chart-of-accounts", Title = "Review the chart of accounts", Kind = OnboardingItemKind.Task,
                    Required = true, RequiresReference = true, AllowedReferences = [new("GL", "account")], Order = 20,
                    Description = "Configure accounts in General Ledger. Link an active account as setup evidence and record your chart-wide review rationale. One account does not prove the whole chart is correct." },
                new() { Id = "gl.revenue-policy", Title = "Document revenue recognition policy", Kind = OnboardingItemKind.Decision, Order = 30,
                    Dependencies = ["gl.chart-of-accounts"],
                    Description = "Retain the business decision and verification rationale. This does not implement a revenue-recognition engine." }
            ]
        };
    }
}
