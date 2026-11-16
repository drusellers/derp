using DERP.Abstractions.Onboarding;
using DERP.GL;

namespace DERP.Onboarding.Tests;

public sealed class GeneralLedgerTests
{
    [Test]
    public void General_ledger_definitions_are_usable_without_onboarding_implementation_dependencies()
    {
        var sections = new OnboardingCatalog([new GeneralLedgerOnboarding()]).Snapshot();
        var items = sections.Single().Section.Items;
        Assert.That(items.Select(i => i.Id), Does.Contain("gl.chart-of-accounts"));
        Assert.That(items.Single(i => i.Id == "gl.chart-of-accounts").RequiresReference, Is.True);
        Assert.That(items.Single(i => i.Id == "gl.chart-of-accounts").AllowedReferences, Is.EqualTo(new[] { new OnboardingReferenceType("GL", "account") }));
        Assert.That(items.Single(i => i.Id == "gl.revenue-policy").Dependencies, Does.Contain("gl.chart-of-accounts"));
        var fiscal = items.Single(i => i.Id == "gl.fiscal-year");
        Assert.That(fiscal.Version, Is.EqualTo(2));
        Assert.That(fiscal.RequiresReference, Is.True);
        Assert.That(fiscal.AllowedReferences, Is.EqualTo(new[] { new OnboardingReferenceType("GL", "accounting-period") }));
        Assert.That(typeof(GeneralLedgerOnboarding).Assembly.GetReferencedAssemblies().Any(a => a.Name == "DERP.Onboarding"), Is.False);
    }
}
