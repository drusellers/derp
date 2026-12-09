using System.Net;
namespace DERP.Web.Tests;
public sealed partial class WebWriteTests
{
    [Test]
    public async Task General_accounting_workspace_uses_real_widgets_and_rejects_unknown_ledger_context()
    {
        var path=await Create("/finance/journals/new",new() { ["Input.Description"]="Workspace pending funding",["Input.Date"]="2026-01-15" });
        var page=await Get("/finance?Date=2026-01-31");
        Assert.That(page,Does.Contain("General Accounting").And.Contain("Financial position").And.Contain("Unposted journals").And.Contain("Fiscal period controls"));
        Assert.That(page,Does.Contain(path).And.Contain("Workspace pending funding").And.Contain("/finance/income-statement").And.Contain("/finance/dimensions"));
        using var unknown=await client.GetAsync("/finance?LedgerId="+Guid.NewGuid());
        Assert.That(unknown.StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
    }
}
