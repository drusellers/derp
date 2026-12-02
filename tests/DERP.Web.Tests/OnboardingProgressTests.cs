using DERP.Abstractions.Onboarding;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class OnboardingProgressTests
{
    [TestCase(0, 1)]
    [TestCase(1, 3)]
    [TestCase(3, 3)]
    [TestCase(0, 0)]
    public async Task Required_verification_is_prominent_and_separate_from_optional_and_blocked_counts(int verified, int required)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, "/Pages/Onboarding/_Progress.cshtml", false);
        Assert.That(view.Success, Is.True);
        using var writer = new StringWriter();
        var context = new ViewContext(action, view.View!,
            new ViewDataDictionary<OnboardingProgress>(new EmptyModelMetadataProvider(), new ModelStateDictionary())
                { Model = new("GL", required, verified, 4, 1, 2, 3) },
            new TempDataDictionary(http, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions());
        await view.View!.RenderAsync(context);
        var html = writer.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("aria-label=\"GL setup progress\""));
            Assert.That(html, Does.Contain("<dt>Optional verified</dt><dd>1 <span>of 4</span></dd>"));
            Assert.That(html, Does.Contain("<dt>Optional skipped</dt><dd>2</dd>"));
            Assert.That(html, Does.Contain("<dt>Dependency-blocked items</dt><dd>3</dd>"));
            Assert.That(html, Does.Not.Contain("100%").And.Not.Contain("Onboarding complete"));
        });
        if (required == 0)
            Assert.That(html, Does.Contain("No required items").And.Contain("explicitly completing onboarding").And.Not.Contain("<progress"));
        else
        {
            Assert.That(html, Does.Contain($"<strong>{verified}</strong> <span>of {required}</span>"));
            Assert.That(html, Does.Contain($"<progress value=\"{verified}\" max=\"{required}\" aria-label=\"GL required items verified\""));
            Assert.That(html, Does.Contain($"{required - verified} remaining"));
        }
    }
}
