using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Web.Pages;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DERP.Web.Tests;

public sealed class WorkspaceRoleTests
{
    [Test]
    public void Role_resolution_defaults_validates_and_prefers_explicit_open_work_query()
    {
        var context = new DefaultHttpContext();
        Assert.That(WorkspaceRole.Resolve(context.Request).Id, Is.EqualTo("sales"));
        context.Request.Headers.Cookie = WorkspaceRole.CookieName + "=warehouse";
        Assert.That(WorkspaceRole.Resolve(context.Request).Id, Is.EqualTo("warehouse"));
        context.Request.Path = "/open-work";
        context.Request.QueryString = new("?role=planning");
        Assert.That(WorkspaceRole.Resolve(context.Request).Id, Is.EqualTo("planning"));
        context.Request.Headers.Cookie = WorkspaceRole.CookieName + "=invalid";
        context.Request.QueryString = QueryString.Empty;
        Assert.That(WorkspaceRole.Resolve(context.Request).Id, Is.EqualTo("sales"));
    }

    [TestCase("sales")]
    [TestCase("purchasing")]
    [TestCase("planning")]
    [TestCase("warehouse")]
    [TestCase("receivables")]
    [TestCase("payables")]
    [TestCase("accounting")]
    [TestCase("setup")]
    [TestCase("administrator")]
    public async Task Header_has_all_roles_and_native_antiforgery_form_and_post_redirects(string selectedRole)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = await client.GetStringAsync("/");
        var form = Regex.Match(html, """<form[^>]*id="workspace-role-form".*?</form>""", RegexOptions.Singleline).Value;
        Assert.That(form, Does.Contain("handler=SelectRole").And.Contain("method=\"post\""));
        Assert.That(form, Does.Contain("class=\"role-picker\"").And.Contain("<selectedcontent>").And.Contain("data-role-apply"));
        foreach (var role in ErpRoles.All)
        {
            Assert.That(form, Does.Contain($"value=\"{role.Id}\"").And.Contain($"label=\"{role.Name}\""));
            Assert.That(form, Does.Contain(WebUtility.HtmlEncode(role.Responsibility)));
        }
        var token = Regex.Match(form, """name="__RequestVerificationToken" type="hidden" value="([^"]+)""").Groups[1].Value;
        Assert.That(token, Is.Not.Empty);
        using var response = await client.PostAsync("/open-work?handler=SelectRole", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["workspaceRole"] = selectedRole, ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token)
        }));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/open-work?role=" + selectedRole));
        Assert.That(response.Headers.GetValues("Set-Cookie").Single(), Does.Contain("derp.workspace-role=" + selectedRole).And.Contain("httponly").And.Contain("samesite=lax"));
        html = await client.GetStringAsync("/");
        Assert.That(html, Does.Contain($"value=\"{selectedRole}\" selected=\"selected\""));
        using var noToken = await client.PostAsync("/open-work?handler=SelectRole", new FormUrlEncodedContent(new Dictionary<string, string> { ["workspaceRole"] = "sales" }));
        Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("http", false)]
    [TestCase("https", true)]
    public void Preference_cookie_is_secure_only_over_https(string scheme, bool secure)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        var model = new OpenWorkModel(null!) { PageContext = new PageContext { HttpContext = context } };
        Assert.That(model.OnPostSelectRole("sales"), Is.TypeOf<RedirectToPageResult>());
        var cookie = context.Response.Headers.SetCookie.ToString();
        Assert.That(cookie.Contains("; secure", StringComparison.Ordinal), Is.EqualTo(secure));
        Assert.That(cookie, Does.Contain("httponly").And.Contain("samesite=lax").And.Contain("max-age="));
    }

    [Test]
    public async Task Invalid_explicit_role_and_invalid_post_are_rejected_without_cookie()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/open-work";
        context.Request.QueryString = new("?role=unknown");
        var model = new OpenWorkModel(null!) { PageContext = new PageContext { HttpContext = context } };
        Assert.That(await model.OnGetAsync(CancellationToken.None), Is.TypeOf<BadRequestResult>());
        Assert.That(model.OnPostSelectRole("unknown"), Is.TypeOf<BadRequestResult>());
        Assert.That(context.Response.Headers.SetCookie, Is.Empty);
    }
}
