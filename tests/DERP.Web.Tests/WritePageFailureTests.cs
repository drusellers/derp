using DERP.Abstractions;
using DERP.Web.Pages;

namespace DERP.Web.Tests;

public sealed class WritePageFailureTests
{
    private sealed class TestPage(bool describe) : WritePageModel
    {
        public override OperationFailure? Failure => describe && BlockedDecision is { } decision
            ? OrderFinanceFailure.Describe(BlockedOperation!, decision) : null;

        public Task<bool> Block(string operation, string check) => TryWriteAsync(() =>
            throw new OperationBlockedException(operation,
                new DecisionEvaluation("blocked", [new(check, DecisionState.Failed, "Diagnostic question?")])));
    }

    [Test]
    public async Task Invoice_date_banner_uses_recovery_copy_not_exception_or_graph_text()
    {
        var page = new TestPage(true);
        Assert.That(await page.Block("PostVendorInvoice", "date"), Is.False);
        var message = page.ModelState[""]!.Errors.Single().ErrorMessage;
        Assert.That(message, Does.Contain("Invoice posting is blocked.")
            .And.Contain("on or after the invoice date")
            .And.Contain("every matched purchase receipt’s accounting date")
            .And.Not.Contain("?").And.Not.Contain("PostVendorInvoice"));
        Assert.That(page.BlockedOperation, Is.EqualTo("PostVendorInvoice"));
        Assert.That(page.BlockedDecision, Is.Not.Null);
    }

    [Test]
    public async Task Invoice_charge_account_failure_has_structured_setup_link_and_retry_guidance()
    {
        var page = new TestPage(true);
        Assert.That(await page.Block("PostInvoice", "charge_accounts"), Is.False);
        var reason = page.Failure!.Reasons.Single();
        Assert.That(reason.Code, Is.EqualTo("PostInvoice.charge_accounts"));
        Assert.That(reason.Message, Does.Contain("Tax payable").And.Contain("Shipping revenue")
            .And.Contain("Liability").And.Contain("Revenue").And.Contain("return here and retry")
            .And.Contain("remains a draft").And.Not.Contain("Diagnostic question"));
        var helpLink = reason.Actions.Single();
        Assert.That(helpLink.Label, Is.EqualTo("Configure sales posting accounts"));
        Assert.That(helpLink.Page, Is.EqualTo("/Settings/SalesPosting"));
        Assert.That(helpLink.Operation, Is.Null, "Recovery navigates to setup; it must not execute posting.");
    }

    [Test]
    public async Task Unmapped_pages_never_show_diagnostic_questions_as_validation()
    {
        var page = new TestPage(false);
        Assert.That(await page.Block("FutureOperation", "future"), Is.False);
        Assert.That(page.ModelState[""]!.Errors.Single().ErrorMessage,
            Does.Contain("Review the document status").And.Not.Contain("?").And.Not.Contain("FutureOperation"));
    }

    [Test]
    public async Task Invoice_value_banner_explains_the_required_correction()
    {
        var page = new TestPage(true);
        await page.Block("PostVendorInvoice", "value");
        Assert.That(page.ModelState[""]!.Errors.Single().ErrorMessage,
            Does.Contain("complete matched lines and a positive total").And.Not.Contain("?"));
    }
}
