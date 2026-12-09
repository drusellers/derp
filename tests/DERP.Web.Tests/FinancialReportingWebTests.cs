using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
namespace DERP.Web.Tests;
public sealed partial class WebWriteTests
{
    [Test]
    public async Task Statements_and_exact_drillthrough_have_canonical_direct_routes_and_real_posted_totals()
    {
        var path=await Create("/finance/journals/new",new() { ["Input.Description"]="Statement sale",["Input.Date"]="2026-01-15" });
        await Append(path,"1000","100","0"); await Append(path,"4000","0","100");
        var html=await Get(path);
        using(var posted=await Post(path+"?handler=Post",new() { ["version"]=Hidden(html,"version"),["commandId"]=Guid.NewGuid().ToString() })) await AssertRedirect(posted);
        var income=await Get("/finance/income-statement?From=2026-01-01&To=2026-01-31");
        Assert.That(income,Does.Contain("Net income 100.00").And.Contain("/finance/general-ledger?"));
        var balance=await Get("/finance/balance-sheet?To=2026-01-31");
        Assert.That(balance,Does.Contain("Current fiscal-year earnings").And.Contain("Difference 0.00"));
        var detail=await Get("/finance/general-ledger?From=2026-01-01&To=2026-01-31");
        Assert.That(detail,Does.Contain(path).And.Contain("Statement sale"));
        using var unknown=await client.GetAsync("/finance/account-activity/"+Guid.NewGuid()+"?To=2026-01-31");
        Assert.That(unknown.StatusCode,Is.EqualTo(HttpStatusCode.NotFound));
        using var api=await client.GetFromJsonAsync<JsonDocument>("/api/fms/gl/income-statement?from=2026-01-01&to=2026-01-31");
        Assert.That(api!.RootElement.GetProperty("data").GetProperty("netIncome").GetDecimal(),Is.EqualTo(100));
    }
}
