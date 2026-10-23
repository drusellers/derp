using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Blocked_purchase_transition_renders_recovery_links_and_retains_the_failed_form()
    {
        var number = "RECOVERY-V-" + Guid.NewGuid().ToString("N")[..8];
        await Master("vendors", number, "Recovery vendor");
        var path = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15"
        });
        var html = await Get(path + "?operation=Close");
        var form = OperationFormHtml(html, "order-operation-title");
        var command = Hidden(form, "Input.CommandId");
        using var response = await Post(path, new()
        {
            ["Input.CommandId"] = command, ["Input.Action"] = "Close"
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var retry = await response.Content.ReadAsStringAsync();
        var feedback = Regex.Match(retry, """<section class="validation-summary-errors operation-failure".*?</section>""", RegexOptions.Singleline).Value;
        Assert.Multiple(() =>
        {
            Assert.That(feedback, Does.Contain("Purchase order action blocked").And.Contain("Submit this draft"));
            Assert.That(feedback, Does.Contain("data-failure-code=\"ClosePurchaseOrder.state\""));
            Assert.That(feedback, Does.Contain("operation=Submit").And.Contain("#order-operation-title"));
            Assert.That(feedback, Does.Not.Contain("<li>"));
            Assert.That(Regex.Replace(feedback.Split("<details>")[0], "<[^>]+>", ""), Does.Not.Contain("?"));
            Assert.That(Hidden(OperationFormHtml(retry, "order-operation-title"), "Input.CommandId"), Is.EqualTo(command));
            Assert.That(Hidden(OperationFormHtml(retry, "order-operation-title"), "Input.Action"), Is.EqualTo("Close"));
        });
        var funding = Regex.Match(retry, """<section class="funding-summary".*?</section>""", RegexOptions.Singleline).Value;
        Assert.That(funding, Does.Contain("funding-summary__help").And.Contain("#order-workspace")
            .And.Contain("Record, post and assign cash below"));
    }
}
