using DERP.GL;
using DERP.ProcureToPay;

namespace DERP.FunctionalDesign.Tests;

public sealed class PurchaseInvoiceChargesDesignTests
{
    private static readonly DesignDefinition Definition = DesignCatalog.Get("purchase-invoice-charges", 1);
    private static DesignSession Interview(string freight = "6100", string tax = "6200")
    {
        var session = new DesignSession(Guid.NewGuid(), "Purchase invoices", Definition, "Development");
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("freight-expense", freight),
            DesignDocumentTests.Answer("purchase-tax-expense", tax)
        ]);
        return session;
    }
    private static DesignFacts Facts(AccountType type = AccountType.Expense, bool active = true) => new("test", [], [
        new("gl-account", "6100", Guid.NewGuid(), Guid.NewGuid(), active, type),
        new("gl-account", "6200", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Expense)
    ], []);

    [Test]
    public void Purchase_charge_definition_round_trips_and_maps_only_owned_keys()
    {
        var session = Interview();
        Assert.That(DesignDocuments.ReadAnswers(DesignDocuments.Export(session)).Answers, Has.Count.EqualTo(2));
        var plan = DesignBindings.Plan(session, Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(PurchaseInvoiceChargesPolicy.Roles.Select(r => r.Key)));
        Assert.That(DesignBindings.ConfigurationKeysFor(Definition), Is.EquivalentTo(plan.Changes.Select(c => c.Key)));
        Assert.That(plan.Changes.All(c => c.EnvironmentName == "Development"), Is.True);
    }
    [TestCase("6100", "6100", AccountType.Expense, true)]
    [TestCase("MISSING", "6200", AccountType.Expense, true)]
    [TestCase("6100", "6200", AccountType.Liability, true)]
    [TestCase("6100", "6200", AccountType.Expense, false)]
    public void Duplicate_missing_wrong_type_or_inactive_accounts_block_setup(string freight, string tax, AccountType type, bool active)
    {
        var plan = DesignBindings.Plan(Interview(freight, tax), Definition, Facts(type, active), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.False);
    }
    [Test]
    public void Account_version_changes_stale_the_review()
    {
        var session = Interview(); var facts = Facts();
        var plan = DesignBindings.Plan(session, Definition, facts, DateTimeOffset.UtcNow);
        var changed = facts with { References = facts.References.Select(r => r with { Version = Guid.NewGuid() }).ToArray() };
        Assert.That(DesignBindings.Plan(session, Definition, changed, DateTimeOffset.UtcNow).Fingerprint, Is.Not.EqualTo(plan.Fingerprint));
    }
}
