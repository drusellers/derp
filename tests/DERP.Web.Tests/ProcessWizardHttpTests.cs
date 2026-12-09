using System.Net;
using DERP.Processes;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed class ProcessWizardHttpTests
{
    private sealed class Source(string key) : IProcessWizardSource
    {
        public string Key => key;
        public string SubjectLabel => key == "procure-to-pay" ? "Purchase order" : "Sales order";
        public int Reads;
        public int Finds;
        public bool Denied;
        public OrderLearningFacts Facts = OrderProcessEvaluationTests.Facts(key == "procure-to-pay");
        public Task<Guid?> Find(string number, CancellationToken ct) { Finds++; return Task.FromResult<Guid?>(Facts.OrderId); }
        public Task<WizardAttachment> Resolve(Guid id, CancellationToken ct)
        {
            Reads++;
            if (Denied) throw new UnauthorizedAccessException();
            var definition = key == "procure-to-pay" ? DERP.Web.Pages.ProcessMap.ProcureToPay : DERP.Web.Pages.ProcessMap.OrderToCash;
            return Task.FromResult(OrderWizardPresentation.Attach(Facts with { OrderId = id }, new(key, definition.Version, new(key == "procure-to-pay" ? "purchase.order" : "sales.order", id), OrderProcessEvaluation.Evaluate(Facts)), new("Review current facts", "Independent activities can remain available.")));
        }
    }

    [TestCase(false, "Assisted")]
    [TestCase(true, "Independent")]
    public async Task Disabled_walkthroughs_reject_before_number_lookup_or_document_resolution(bool enabled, string mode)
    {
        var source = new Source("order-to-cash");
        await using var baseline = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["Processes:Enabled"] = enabled.ToString(), ["Processes:LearningMode"] = mode });
        await using var host = baseline.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IProcessWizardSource>(); services.AddSingleton<IProcessWizardSource>(source);
        }));
        using var client = host.CreateClient();
        foreach (var query in new[] { "", "?OrderNumber=000001", "?subjectId=" + Guid.NewGuid(), "?step=missing&subjectId=bad" })
            Assert.That((await client.GetAsync("/processes/order-to-cash" + query)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync("/processes/return-to-refund")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync("/processes/order-to-cash/steps/invoice?OrderNumber=000001")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(source.Reads, Is.Zero); Assert.That(source.Finds, Is.Zero);
    }

    [TestCase("order-to-cash")]
    [TestCase("procure-to-pay")]
    public async Task Shared_shell_attaches_evaluates_refreshes_and_preserves_step_bookmarks_without_commands(string key)
    {
        var source = new Source(key);
        await using var baseline = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["Processes:Enabled"] = "true" });
        await using var host = baseline.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IProcessWizardSource>(); services.AddSingleton<IProcessWizardSource>(source);
        }));
        using var client = host.CreateClient();
        var lesson = await client.GetStringAsync("/processes/" + key + "/steps/invoice");
        Assert.That(lesson, Does.Contain("Attach existing document").And.Contain("Attach an order to evaluate"));
        Assert.That(source.Reads, Is.Zero);
        var path = $"/processes/{key}/steps/invoice?subjectId={source.Facts.OrderId}";
        using var response = await client.GetAsync(path);
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Expected business effects").And.Contain("Actual documents and accounting evidence")
            .And.Contain("data-step-key=\"goods\" data-readiness=\"Available\" data-completion=\"Partial\"")
            .And.Contain("data-step-key=\"apply\" data-readiness=\"Available\"")
            .And.Contain($"subjectId={source.Facts.OrderId}").And.Contain($"/processes/{key}/steps/invoice"));
        Assert.That(html, Does.Not.Contain("method=\"post\" class=\"process-wizard"));
        Assert.That(source.Reads, Is.EqualTo(1));
        source.Facts = source.Facts with { Lifecycle = "Closed", FullGoodsLines = 2, FullInvoicedLines = 2 };
        var refreshed = await client.GetStringAsync(path);
        Assert.That(refreshed, Does.Contain("data-step-key=\"goods\" data-readiness=\"NotApplicable\" data-completion=\"Completed\"")
            .And.Contain("data-step-key=\"apply\" data-readiness=\"Available\""));
        Assert.That(source.Reads, Is.EqualTo(2));
        Assert.That((await client.GetAsync("/processes/" + key + "?step=not-a-step")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync("/processes/" + key + "?subjectId=bad")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.GetAsync("/processes/" + key + "?subjectId=" + Guid.Empty)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        source.Denied = true;
        using var denied = await client.GetAsync("/processes/" + key + "?OrderNumber=000001");
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await denied.Content.ReadAsStringAsync(), Does.Not.Contain(source.Facts.OrderId.ToString()));
    }

    [Test]
    public async Task Legacy_step_bookmarks_redirect_after_authorization_and_route_query_conflicts_are_rejected()
    {
        var source = new Source("order-to-cash");
        await using var baseline = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["Processes:Enabled"] = "true" });
        await using var host = baseline.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IProcessWizardSource>(); s.AddSingleton<IProcessWizardSource>(source);
        }));
        using var client = host.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var id = source.Facts.OrderId;
        using var legacy = await client.GetAsync($"/processes/order-to-cash?subjectId={id}&step=invoice");
        Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(legacy.Headers.Location?.ToString(), Is.EqualTo($"/processes/order-to-cash/steps/invoice?subjectId={id}"));
        Assert.That(source.Reads, Is.EqualTo(1));
        foreach (var path in new[]
        {
            "/processes/order-to-cash/steps/invoice?step=cash",
            "/processes/order-to-cash?step=invoice&step=cash",
            "/processes/order-to-cash/steps/invoice?processKey=procure-to-pay",
            $"/processes/order-to-cash/steps/invoice?subjectId={id}&subjectId={id}"
        })
            Assert.That((await client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), path);
        Assert.That(source.Reads, Is.EqualTo(1), "Conflicting selectors must fail before business reads.");
        Assert.That((await client.GetAsync("/processes/order-to-cash/steps/missing")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync("/processes/order-to-cash/steps")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        source.Denied = true;
        using var denied = await client.GetAsync($"/processes/order-to-cash?subjectId={id}&step=invoice");
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(denied.Headers.Location, Is.Null);
    }

    [Test]
    public async Task RTR_exposes_lessons_and_explicit_unavailable_operations_without_fake_business_attachment()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["Processes:Enabled"] = "true", ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/processes/return-to-refund/steps/credit");
        Assert.That(html, Does.Contain("Return to Refund walkthrough").And.Contain("Learning definition only")
            .And.Contain("Operation unavailable").And.Contain("data-readiness=\"Unavailable\"").And.Contain("over-credit")
            .And.Not.Contain("Attach existing document").And.Not.Contain("Open standard ERP screen for this activity"));
        Assert.That((await client.GetAsync("/processes/return-to-refund?subjectId=" + Guid.NewGuid())).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.GetAsync("/processes/unknown")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
