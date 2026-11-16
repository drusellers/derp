using DERP.Configuration;
using DERP.GL;
using DERP.ProcureToPay;

namespace DERP.FunctionalDesign.Tests;

public sealed class PurchasePostingDesignTests
{
    private static readonly DesignDefinition Definition = DesignCatalog.Get("purchasing-posting", 1);
    private static DesignSession Interview(string inventory = "1200", string accrual = "2100", string ap = "2000", string cash = "1000")
    {
        var session = new DesignSession(Guid.NewGuid(), "Purchasing", Definition, "Development");
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("inventory", inventory), DesignDocumentTests.Answer("receipt-accrual", accrual),
            DesignDocumentTests.Answer("payables", ap), DesignDocumentTests.Answer("cash", cash)
        ]);
        return session;
    }
    private static DesignFacts Facts(bool active = true) => new("test", [], [
        new("gl-account", "1200", Guid.NewGuid(), Guid.NewGuid(), active, AccountType.Asset),
        new("gl-account", "2100", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Liability),
        new("gl-account", "2000", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Liability),
        new("gl-account", "1000", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Asset)
    ], []);

    [Test]
    public void Purchasing_definition_round_trips_and_maps_only_four_owned_roles()
    {
        var session = Interview();
        Assert.That(DesignDocuments.ReadAnswers(DesignDocuments.Export(session)).Answers, Has.Count.EqualTo(4));
        var plan = DesignBindings.Plan(session, Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(PurchasePostingPolicy.Roles.Select(r => r.Key)));
        Assert.That(DesignBindings.ConfigurationKeysFor(Definition), Does.Contain("Sales:Accounts:Cash"));
        Assert.That(plan.Changes.All(c => c.EnvironmentName == "Development"), Is.True);
    }

    [TestCase("MISSING", "2100", "2000", "1000", true)]
    [TestCase("1200", "2100", "2100", "1000", true)]
    [TestCase("2100", "1200", "2000", "1000", true)]
    [TestCase("1200", "2100", "2000", "1000", false)]
    public void Invalid_roles_block_review(string inventory, string accrual, string ap, string cash, bool active)
    {
        Assert.That(DesignBindings.Plan(Interview(inventory, accrual, ap, cash), Definition, Facts(active), DateTimeOffset.UtcNow).CanApply, Is.False);
    }

    [Test]
    public void Shared_cash_and_posted_controls_are_checked_and_fingerprinted()
    {
        var session = Interview();
        var facts = Facts() with { Configuration = [new ConfigurationEntry { Key = "Sales:Accounts:Cash", NormalizedKey = ConfigurationKeys.NormalizeKey("Sales:Accounts:Cash"), Value = "1200" }] };
        Assert.That(DesignBindings.Plan(session, Definition, facts, DateTimeOffset.UtcNow).CanApply, Is.False);
        facts = Facts();
        var before = DesignBindings.Plan(session, Definition, facts, DateTimeOffset.UtcNow);
        var used = facts with { UsedPurchaseControls = new Dictionary<string, IReadOnlyList<string>> { ["Purchasing:Accounts:Inventory"] = ["1199"] } };
        var after = DesignBindings.Plan(session, Definition, used, DateTimeOffset.UtcNow);
        Assert.That(after.CanApply, Is.False);
        Assert.That(after.Fingerprint, Is.Not.EqualTo(before.Fingerprint));
        Assert.That(after.Items.Any(i => i.Explanation.Contains("posted activity")), Is.True);
    }

    [TestCase("Purchasing:Accounts:Inventory", "1200")]
    [TestCase("Purchasing:Accounts:ReceivedNotInvoiced", "2100")]
    [TestCase("Purchasing:Accounts:Payables", "2000")]
    public void Each_posted_control_mapping_cannot_move(string key, string old)
    {
        var values = PurchasePostingPolicy.Roles.ToDictionary(r => r.Key, r => r.Key == key ? "NEW" : "");
        var errors = PurchasePostingPolicy.Errors(values, [], null,
            new Dictionary<string, IReadOnlyList<string>> { [key] = [old] });
        Assert.That(errors.Any(e => e.Contains("posted activity")), Is.True);
    }
}
