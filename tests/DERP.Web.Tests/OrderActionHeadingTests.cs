using DERP.Web.Pages;

namespace DERP.Web.Tests;

public sealed class OrderActionHeadingTests
{
    [Test]
    public void Typed_action_catalog_covers_every_kind_and_wire_command_without_role_or_status_overrides()
    {
        Assert.That(FinanceActionRegistry.All.Select(a => a.Kind), Is.EquivalentTo(Enum.GetValues<ActionKind>()));
        Assert.That(FinanceActionRegistry.All.Select(a => (a.Command, a.Owner.Id)).Distinct().Count(), Is.EqualTo(FinanceActionRegistry.All.Count));
        foreach (var action in FinanceActionRegistry.All)
        {
            Assert.That(FinanceActionRegistry.FromFinance(action.Command, action.Owner.Id == "payables"), Is.SameAs(action));
            Assert.That(action.Owner.Icon, Is.Not.Empty);
            Assert.That(action.Owner.Color, Is.Not.Empty);
        }
        Assert.That(FinanceActionRegistry.FromFinance("unknown", true), Is.Null);
        Assert.Throws<InvalidOperationException>(() => FinanceActionRegistry.Get((ActionKind)999));
    }

    public static IEnumerable<TestCaseData> FinanceTitles()
    {
        var titles = new Dictionary<string, (string Vendor, string Customer)>
        {
            ["RecordCash"] = ("Record a vendor payment", "Record a customer receipt"),
            ["PostCash"] = ("Review and post the vendor payment", "Review and post the customer receipt"),
            ["AssignCash"] = ("Assign a posted vendor payment to this order", "Assign a posted customer receipt to this order"),
            ["PostInvoice"] = ("Review and post the vendor invoice", "Review and post the customer invoice"),
            ["CancelInvoice"] = ("Cancel the draft vendor invoice", "Cancel the draft customer invoice"),
            ["ApplyCash"] = ("Apply a vendor payment to the invoice", "Apply a customer receipt to the invoice")
        };
        foreach (var action in OrderWorkspace.Actions)
            foreach (var purchasing in new[] { true, false })
                foreach (var funded in new[] { true, false })
                    yield return new TestCaseData(action, purchasing, funded, purchasing ? titles[action].Vendor : titles[action].Customer);
    }

    [TestCaseSource(nameof(FinanceTitles))]
    public void Finance_heading_follows_selected_action_even_when_order_needs_funding(string action, bool purchasing, bool funded, string title)
    {
        var workspace = new OrderWorkspace(Guid.NewGuid(), "000002", "Partner", purchasing, true,
            new("PREPAY", 0, 0, 550, funded ? 550 : 0, true), new([], [], false, false), "PrepareInvoice", new() { Action = action });
        Assert.That(workspace.SelectedAction, Is.Not.Null);
        Assert.That(workspace.SelectedAction!.Title, Is.EqualTo(title));
        Assert.That(workspace.SelectedAction.Explanation, Is.Not.Empty);
        Assert.That(workspace.Panel, Is.Not.Null);
        Assert.That(workspace.Panel!.Definition, Is.SameAs(workspace.SelectedAction));
        Assert.That(workspace.Panel.Definition.Owner, Is.SameAs(DERP.Abstractions.ErpRoles.Get(purchasing ? "payables" : "receivables")));
        Assert.That(workspace.Panel.Definition.Command, Is.EqualTo(action));
        Assert.That(workspace.Panel.Definition.SubmitLabel, Is.Not.Empty);
        Assert.That(workspace.SelectedAction.Title, Does.Not.Contain("Order accounting").And.Not.Contain("Fund this order"));
        if (action is "PostInvoice" or "CancelInvoice" or "ApplyCash")
            Assert.That(workspace.SelectedAction.Explanation, Does.Not.StartWith("Record money"));
    }
}
