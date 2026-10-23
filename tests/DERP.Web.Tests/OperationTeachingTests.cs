using DERP.Web.Pages;

namespace DERP.Web.Tests;

public sealed class OperationTeachingTests
{
    public static IEnumerable<TestCaseData> Forms =>
        DERP.Web.Pages.OrderToCash.Orders.DetailsModel.OperationForms
            .Concat(DERP.Web.Pages.ProcureToPay.Orders.DetailsModel.OperationForms)
            .Concat(DERP.Web.Pages.OrderToCash.Invoices.DetailsModel.OperationForms)
            .Concat(DERP.Web.Pages.ProcureToPay.Invoices.DetailsModel.OperationForms)
            .Select((form, index) => new TestCaseData(form).SetName($"Operation_{index}_{form.Action}_teaches_meaning_and_follow_up"));

    [TestCaseSource(nameof(Forms))]
    public void Every_choice_explains_its_effect_and_follow_up(OperationForm form)
    {
        Assert.Multiple(() =>
        {
            Assert.That(form.Summary, Is.Not.Empty);
            Assert.That(form.Guidance, Is.Not.Empty);
            Assert.That(form.Afterwards, Is.Not.Empty);
            Assert.That(form.ChoiceLabel, Does.StartWith(form.Label + " — ").And.EndWith(form.Summary));
            Assert.That(form.Summary.Length, Is.LessThan(70), "Native option text needs a concise explanation.");
        });
    }
}

public sealed partial class WebWriteTests
{
    private async Task AssertLearningHint(string path, string title, string? selected = null)
    {
        var html = await Get(path);
        var hint = System.Text.RegularExpressions.Regex.Match(html, """<aside class="workflow-hint".*?</aside>""",
            System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.Multiple(() =>
        {
            Assert.That(hint, Does.Contain(title));
            if (hint.Contains("aria-label=", StringComparison.Ordinal))
                Assert.That(hint, Does.Not.Contain("<h3").And.Not.Contain("Where to go next").And.Not.Contain("A learning suggestion"));
            else Assert.That(hint, Does.Contain("not an approval").And.Contain("commands always recheck"));
            if (html.Contains("id=\"order-operation-title\"", StringComparison.Ordinal) || html.Contains("id=\"invoice-operation-title\"", StringComparison.Ordinal))
            {
                Assert.That(html, Does.Contain("What this does").And.Contain("After this action succeeds"));
                Assert.That(html, Does.Contain("Learn what each action means"));
            }
            else Assert.That(html, Does.Contain("recorded-history"), "Terminal orders retain history rather than impossible operation forms.");
        });
        if (selected is not null)
        {
            var heading = path.Contains("/invoices/", StringComparison.Ordinal) ? "invoice-operation-title" : "order-operation-title";
            Assert.That(Hidden(OperationFormHtml(html, heading), "Input.Action"), Is.EqualTo(selected));
            var pipeline = path.StartsWith("/procure-to-pay/", StringComparison.Ordinal) ? "ProcureToPay" : "OrderToCash";
            var document = path.Contains("/invoices/", StringComparison.Ordinal) ? "Invoices" : "Orders";
            AssertProcessDrawer(html, ProcessMap.ResolveAction($"/{pipeline}/{document}/Details", Hidden(html, "Finance.Action", required: false) is { Length: > 0 } finance ? finance : selected)!.CurrentLabel);
        }
    }
}
