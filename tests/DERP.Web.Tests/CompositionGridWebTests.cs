using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Web.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Grid_labels_real_screen_regions_and_widgets_without_changing_content_or_requiring_debug()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Grid customer"));
        await using var gridFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.PostConfigure<DiagnosticOptions>(o => o.Enabled = true);
            services.AddTransient<IStartupFilter, LoopbackPeer>();
        }));
        using var browser = gridFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
        foreach (var query in new[] { "?grid", "?grid&debug", "?debug", "" })
        {
            using var response = await browser.GetAsync(editor + query);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.That(html, Does.Contain("Grid customer").And.Contain("AR terms and credit").And.Contain("Edit customer"));
            var header = Regex.Match(html, @"(?s)<header class=""app-header"">.*?</header>").Value;
            var footer = Regex.Match(html, @"(?s)<footer class=""app-footer"">.*?</footer>").Value;
            Assert.That(header, Does.Match(@">\s*Trace\s*</button>").And.Not.Match(@">\s*Grid\s*</button>"));
            Assert.That(footer, Does.Contain("Configurable view · Role layout").And.Contain("Edit role layout")
                .And.Match(@">\s*Grid\s*</button>").And.Not.Match(@">\s*Trace\s*</button>"));
            if (query.Contains("grid", StringComparison.Ordinal))
            {
                Assert.That(html, Does.Contain("data-screen-grid=\"sales.customers.detail\"")
                    .And.Contain("Screen · sales.customers.detail").And.Contain("Region · main")
                    .And.Contain("Widget · sales.customer-details").And.Contain("Widget · receivables.customer-terms")
                    .And.Contain("/css/composition-grid.css"));
                Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            }
            else Assert.That(html, Does.Not.Contain("data-screen-grid=").And.Not.Contain("composition-grid.css").And.Not.Contain("composition-grid-label"));
            if (query.Contains("debug", StringComparison.Ordinal)) Assert.That(html, Does.Contain("id=\"derp-diagnostics\""));
            else Assert.That(html, Does.Not.Contain("id=\"derp-diagnostics\"").And.Not.Contain("/js/diagnostics.js"));
        }
        // The default client has no loopback peer and must fail closed even when it requests grid.
        var disabled = await Get(editor + "?grid");
        Assert.That(disabled, Does.Not.Contain("data-screen-grid=").And.Not.Contain("composition-grid-label").And.Not.Contain("diagnostic-toggle-form"));
        // The customer list now has Screen metadata. Use a genuinely conventional page for the disabled-toggle assertion.
        var plain = await browser.GetStringAsync("/learn/glossary");
        Assert.That(plain, Does.Contain("diagnostic-toggle-form").And.Contain("Available on screens with Screen metadata"));
    }

    [TestCase("customers")]
    [TestCase("items")]
    [TestCase("vendors")]
    public async Task Grid_labels_the_master_list_actions_region_only_when_enabled(string list)
    {
        await using var gridFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.PostConfigure<DiagnosticOptions>(o => o.Enabled = true);
            services.AddTransient<IStartupFilter, LoopbackPeer>();
        }));
        using var browser = gridFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
        var path = "/master-data/" + list;
        var withGrid = WebUtility.HtmlDecode(await browser.GetStringAsync(path + "?grid"));
        Assert.That(withGrid, Does.Match("""(?s)<nav[^>]*data-region-key="actions"[^>]*>\s*<div class="composition-grid-region-heading"><span class="composition-grid-label">Region · actions</span>.*?</nav>""")
            .And.Contain("Region · main"));
        Assert.That(WebUtility.HtmlDecode(await browser.GetStringAsync(path)), Does.Not.Contain("Region · actions"));
    }

    [Test]
    public async Task Grid_does_not_restore_or_advertise_permission_denied_widgets()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Grid permission test"));
        await using var gridFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.PostConfigure<DiagnosticOptions>(o => o.Enabled = true);
            services.AddTransient<IStartupFilter, LoopbackPeer>();
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer, DenyArTerms>();
        }));
        using var browser = gridFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
        var html = WebUtility.HtmlDecode(await browser.GetStringAsync(editor + "?grid"));
        Assert.That(html, Does.Contain("Widget · sales.customer-details").And.Contain("Region · main"));
        Assert.That(html, Does.Not.Contain("receivables.customer-terms").And.Not.Contain("AR terms and credit"));
    }
}
