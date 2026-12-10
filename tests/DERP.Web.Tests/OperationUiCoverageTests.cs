using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class OperationUiCoverageTests
{
    [TestCase("OrderToCash/Orders/Details")]
    [TestCase("OrderToCash/Orders/Charges")]
    [TestCase("OrderToCash/Orders/New")]
    [TestCase("OrderToCash/Invoices/Details")]
    [TestCase("OrderToCash/Receipts/Details")]
    [TestCase("OrderToCash/Receipts/New")]
    [TestCase("ProcureToPay/Orders/Details")]
    [TestCase("ProcureToPay/Orders/New")]
    [TestCase("ProcureToPay/Invoices/Details")]
    [TestCase("ProcureToPay/Payments/Details")]
    [TestCase("ProcureToPay/Payments/New")]
    [TestCase("Planning/Proposals/Index")]
    [TestCase("Onboarding/Index")]
    [TestCase("Onboarding/Details")]
    [TestCase("Onboarding/Item")]
    [TestCase("FunctionalDesign/Index")]
    [TestCase("FunctionalDesign/Details")]
    [TestCase("Finance/Journals/New")]
    [TestCase("Finance/Journals/Details")]
    public void Workflow_pages_consistently_present_commands_as_named_operation_forms(string page)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var path = Path.Combine(root!.FullName, "src/hosts/DERP.Host/Pages", page + ".cshtml");
        var source = File.ReadAllText(path);
        if (page == "OrderToCash/Orders/Charges")
            source += File.ReadAllText(Path.Combine(root.FullName, "src/hosts/DERP.Host/Pages/Shared/_OrderDeliveryActions.cshtml"));
        var forms = Regex.Matches(source, """<form\b[^>]*method="post"[^>]*>""");
        Assert.That(forms, Is.Not.Empty);
        foreach (Match form in forms)
        {
            Assert.That(form.Value, Does.Contain("class=\"decision-action__form\""), page);
            Assert.That(form.Value, Does.Contain("aria-labelledby="), page);
            Assert.That(form.Value, Does.Contain("autocomplete=\"off\""), page);
        }
        Assert.That(Regex.IsMatch(source, """class="decision-action(?:\s|")""")
            || source.Contains("class=\"@(Model.Guided ? \"decision-action department-action\" : \"decision-action\")\"", StringComparison.Ordinal), Is.True,
            "Static or explicitly conditional Razor operation styling must retain decision-action.");
        Assert.That(source, Does.Not.Contain("Execute operation"));
        if (page.StartsWith("Finance/", StringComparison.Ordinal))
            Assert.That(source, Does.Contain("Business-rule action").And.Not.Contain("_DecisionActionHeader"));
        else
            Assert.That(source, Does.Contain("_DecisionActionHeader"));
    }
}
