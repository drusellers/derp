using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.GL;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed class FinancialBooksWebTests
{
    [Test]
    public async Task Explicit_books_setup_uses_real_routes_and_API_and_creates_no_implicit_periods()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_financial_books_web_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["ConnectionStrings:Derp"] = settings.ConnectionString });
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var html = await client.GetStringAsync("/finance/books");
            static string Hidden(string html, string name) => WebUtility.HtmlDecode(Regex.Match(html,
                "<input(?=[^>]*name=\"" + Regex.Escape(name) + "\")(?=[^>]*value=\"([^\"]*)\")[^>]*>").Groups[1].Value);
            var values = new Dictionary<string, string>();
            foreach (var name in new[] { "CommandId", "LegalEntityId", "LedgerId", "ChartOfAccountsId", "FiscalCalendarId", "__RequestVerificationToken" })
                values[name] = Hidden(html, name);
            values["LegalEntityName"] = "Distribution LLC"; values["LedgerName"] = "US Primary";
            values["ChartName"] = "US chart"; values["CalendarName"] = "Calendar year"; values["AccountingPolicy"] = "US GAAP";
            var withoutToken = values.Where(v => v.Key != "__RequestVerificationToken").ToDictionary(v => v.Key, v => v.Value);
            using (var denied = await client.PostAsync("/finance/books", new FormUrlEncodedContent(withoutToken)))
                Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using var saved = await client.PostAsync("/finance/books", new FormUrlEncodedContent(values));
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await saved.Content.ReadAsStringAsync());
            var path = $"/finance/ledgers/{values["LedgerId"]}";
            Assert.That(saved.Headers.Location!.OriginalString, Is.EqualTo(path));
            Assert.That(await client.GetStringAsync(path), Does.Contain("US Primary").And.Contain("Distribution LLC"));
            using (var unknown = await client.GetAsync($"/finance/ledgers/{Guid.NewGuid()}")) Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using (var unknown = await client.GetAsync($"/api/fms/gl/ledgers/{Guid.NewGuid()}")) Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using var listed = await client.GetFromJsonAsync<JsonDocument>("/api/fms/gl/ledgers");
            Assert.That(listed!.RootElement.GetProperty("data").GetArrayLength(), Is.EqualTo(1));
            var gl = contexts.OfType<GlDbContext>().Single();
            Assert.That(await gl.Accounts.CountAsync(), Is.Zero);
            Assert.That(await gl.AccountingPeriods.CountAsync(), Is.Zero);
            Assert.That(await gl.JournalEntries.CountAsync(), Is.Zero);
            Assert.That(await gl.FinancialBooksOperations.CountAsync(), Is.EqualTo(1));
            using var csrf = await client.PostAsJsonAsync("/api/fms/gl/books", new { commandId = Guid.NewGuid() });
            Assert.That(csrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        finally
        {
            foreach (var db in contexts) await db.DisposeAsync();
            await using var cleanup = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", settings.ConnectionString));
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
