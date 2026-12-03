using System.Data.Common;
using DERP.Abstractions;
using DERP.Migrations;
using DERP.PaymentTerms;
using DERP.Receivables;
using DERP.Web.Widgets.Receivables;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class TermsReadCounter : DbCommandInterceptor
    {
        public int Reads;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Reads++;
            return ValueTask.FromResult(result);
        }
    }
    private sealed class DenyArTerms : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ReadCustomerFinancialSettings");
    }

    [Test]
    public async Task AR_terms_widget_reads_seeded_PREPAY_policy_without_modifying_financial_settings()
    {
        var editor = CustomerTabPath(await Master("customers", null, "AR default customer"));
        var id = Guid.Parse(editor.Split('/').Last());
        var counter = new TermsReadCounter();
        using var db = new ReceivablesDbContext(new DbContextOptionsBuilder<ReceivablesDbContext>(
            ModuleContexts.Options<ReceivablesDbContext>("receivables", connectionString)).AddInterceptors(counter).Options);
        // Migrations install an AFTER INSERT trigger that already creates PREPAY / zero for each customer.
        var before = await db.FinancialSettings.AsNoTracking().SingleAsync(s => s.Id == id);
        var html = await Get(editor + "/detail");
        Assert.That(html, Does.Contain("data-widget-key=\"sales.customer-details\"")
            .And.Contain("data-widget-key=\"receivables.customer-terms\"")
            .And.Contain("AR terms and credit").And.Contain("PREPAY")
            .And.Contain("Zero credit does not mean unlimited credit")
            .And.Contain(editor + "/edit#customer-terms"));
        Assert.That(html.IndexOf("data-widget-key=\"sales.customer-details\"", StringComparison.Ordinal),
            Is.LessThan(html.IndexOf("data-widget-key=\"receivables.customer-terms\"", StringComparison.Ordinal)));
        counter.Reads = 0;
        var summary = await new CustomerTermsInquiry(db, new DERP.Web.Development.DevWorkflowAuthorizer()).Get(id);
        Assert.That(counter.Reads, Is.EqualTo(1));
        Assert.That(summary.TermCode, Is.EqualTo("PREPAY"));
        Assert.That(summary.Kind, Is.EqualTo(PaymentTermKind.Prepay));
        Assert.That(summary.CreditLimit, Is.Zero);
        Assert.That(summary.HasCustomerSettings, Is.True);
        Assert.That(db.ChangeTracker.Entries(), Is.Empty);
        var after = await db.FinancialSettings.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.That(after.Version, Is.EqualTo(before.Version));
        Assert.That(after.ModifiedAt, Is.EqualTo(before.ModifiedAt));
    }

    [TestCase(30)]
    [TestCase(0)]
    public async Task AR_terms_widget_displays_configured_term_and_limit_as_read_only_defaults(int days)
    {
        var editor = CustomerTabPath(await Master("customers", null, "Configured AR customer"));
        var id = Guid.Parse(editor.Split('/').Last());
        var code = "WIDGET-" + days;
        using (var defined = await Post("/settings/payment-terms", new()
        {
            ["Input.Id"] = Guid.NewGuid().ToString(), ["Input.Code"] = code,
            ["Input.Description"] = "<em>Net " + days + "</em>", ["Input.Kind"] = "NetDays", ["Input.Days"] = days.ToString()
        })) await AssertRedirect(defined);
        var form = CustomerTermsForm(await Get(editor + "/edit"));
        using (var saved = await Post(InlineAddressAction(form), new()
        {
            ["TermsInput.TermCode"] = code, ["TermsInput.CreditLimit"] = "1234.56", ["TermsInput.Version"] = Hidden(form, "TermsInput.Version")
        })) await AssertRedirect(saved);

        using var db = new ReceivablesDbContext(ModuleContexts.Options<ReceivablesDbContext>("receivables", connectionString));
        var before = await db.FinancialSettings.AsNoTracking().SingleAsync(s => s.Id == id);
        var html = await Get(editor + "/detail");
        Assert.That(html, Does.Contain(code).And.Contain("&lt;em&gt;Net " + days + "&lt;/em&gt;")
            .And.Contain("Due " + days + " days after the invoice date.").And.Contain("1,234.56")
            .And.Contain("Existing order and invoice terms are retained").And.Contain("Zero credit does not mean unlimited"));
        Assert.That(html, Does.Not.Contain("<em>").And.Not.Contain("No customer-specific settings.").And.Not.Contain("Full order funding"));
        var after = await db.FinancialSettings.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.That(after.Version, Is.EqualTo(before.Version));
        Assert.That(after.CreditLimit, Is.EqualTo(1234.56m));
    }

    [Test]
    public async Task AR_terms_permission_denial_omits_only_the_AR_contribution_without_constructing_its_loader()
    {
        var editor = CustomerTabPath(await Master("customers", null, "No AR permission"));
        await using var restricted = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer, DenyArTerms>();
            services.RemoveAll<CustomerTermsWidget>();
            services.AddScoped<CustomerTermsWidget>(_ => throw new InvalidOperationException("AR loader must not be constructed."));
        }));
        using var browser = restricted.CreateClient();
        var html = await browser.GetStringAsync(editor + "/detail");
        Assert.That(html, Does.Contain("data-widget-key=\"sales.customer-details\"").And.Contain("Primary contact"));
        Assert.That(html, Does.Not.Contain("data-widget-key=\"receivables.customer-terms\"").And.Not.Contain("AR terms and credit"));

        using var db = new ReceivablesDbContext(new DbContextOptionsBuilder<ReceivablesDbContext>().Options);
        // Direct callers cannot bypass the owner authorization boundary, even without the UI pipeline.
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new CustomerTermsInquiry(db, new DenyArTerms()).Get(Guid.NewGuid()));
    }
}
