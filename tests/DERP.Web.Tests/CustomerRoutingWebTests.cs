using System.Net;
namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Customer_record_uses_only_the_canonical_route_with_explicit_maintenance()
    {
        var target = await Master("customers", "ROUTE-CUSTOMER", "Customer routing");
        var path = CustomerTabPath(target);
        var edit = path + "/edit";
        Assert.That(target, Is.EqualTo(edit), "Creation stays in explicit maintenance for contact/address/terms setup.");
        var list = await Get("/master-data/customers");
        Assert.That(list, Does.Contain("href=\"" + path + "\"").And.Contain("href=\"/master-data/customers/new\""));
        Assert.That(list, Does.Not.Contain("/master-data/customers/new?id="));
        var main = await Get(path);
        Assert.That(main, Does.Contain("data-screen-template=\"master\"").And.Contain("data-widget-key=")
            .And.Contain("href=\"" + edit + "\"").And.Contain("href=\"" + path + "/layout\""));
        Assert.That(main, Does.Not.Contain("name=\"Input.Name\""));
        using var legacy = await client.GetAsync(path + "/detail");
        Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var legacyLayout = await client.GetAsync(path + "/detail/layout");
        Assert.That(legacyLayout.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var editor = await Get(edit);
        Assert.That(editor, Does.Contain("name=\"Input.Name\"").And.Contain("href=\"" + path + "\""));
        using var saved = await Post(edit, new()
        {
            ["Input.Version"] = Hidden(editor, "Input.Version"), ["Input.Number"] = "ROUTE-CUSTOMER",
            ["Input.Name"] = "Updated customer routing", ["Input.IsActive"] = "true"
        });
        Assert.That(await AssertRedirect(saved), Is.EqualTo(edit));
        Assert.That(await Get(path), Does.Contain("Updated customer routing"));
        var creation = await Get("/master-data/customers/new");
        Assert.That(Hidden(creation, "Input.NewId"), Is.Not.EqualTo(Guid.Empty.ToString()));
        using var readonlyPost = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.That(readonlyPost.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }
}
