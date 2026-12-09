using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
namespace DERP.Web.Tests;
public sealed partial class WebWriteTests
{
    [Test]
    public async Task Financial_dimensions_have_real_maintenance_and_canonical_unknown_identity_behavior()
    {
        var page = await Get("/finance/dimensions"); Assert.That(page, Does.Contain("Create a dimension"));
        var id = Guid.NewGuid();
        using (var created = await Post("/finance/dimensions", new() { ["action"]="create", ["id"]=id.ToString(), ["code"]="dept", ["name"]="Department" }))
            await AssertRedirect(created);
        Assert.That(await Get("/finance/dimensions/"+id), Does.Contain("DEPT").And.Contain("Department"));
        using var missing = await client.GetAsync("/finance/dimensions/"+Guid.NewGuid());
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
