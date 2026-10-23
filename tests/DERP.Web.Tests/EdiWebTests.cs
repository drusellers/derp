using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.EDI;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed class EdiWebTests
{
    private static string Hidden(string html, string name) => WebUtility.HtmlDecode(
        Regex.Match(html, $"<input[^>]*name=\"{Regex.Escape(name)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value);

    [Test]
    public async Task Enrollment_validates_saves_exports_rejects_stale_edits_and_deactivates()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"derp-edi-web-{Guid.NewGuid():N}");
        try
        {
            var store = new TradingPartnerFileStore(directory);
            await using var parent = new DerpWebApiTests.DerpWebApplicationFactory();
            await using var factory = parent.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TradingPartnerFileStore>();
                services.AddSingleton(store);
            }));
            using var client = factory.CreateClient(new() { AllowAutoRedirect = false });
            var catalog = await client.GetStringAsync("/edi/documents");
            Assert.That(catalog, Does.Contain("No transaction set currently has typed reading").And.Contain("TA1"));
            Assert.That(await client.GetStringAsync("/edi/partners"), Does.Contain("No trading partners enrolled"));
            var html = await client.GetStringAsync("/edi/partners/edit");
            var values = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Hidden(html, "__RequestVerificationToken"),
                ["Input.NewId"] = Hidden(html, "Input.NewId"), ["Input.Version"] = Guid.Empty.ToString(),
                ["Input.Code"] = "ACME", ["Input.Name"] = "Acme <script>", ["Input.IsActive"] = "true",
                ["Input.LocalQualifier"] = "ZZ", ["Input.LocalInterchangeId"] = "DERP", ["Input.LocalApplicationId"] = "DERP",
                ["Input.RemoteQualifier"] = "ZZ", ["Input.RemoteInterchangeId"] = "ACME", ["Input.RemoteApplicationId"] = "ACME",
                ["Input.InterchangeVersion"] = "00501", ["Input.GroupVersion"] = "005010", ["Input.UsageIndicator"] = "T",
                ["Input.TransactionSets"] = "TA1"
            };
            var invalid = await client.PostAsync("/edi/partners/edit", new FormUrlEncodedContent(values));
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(store.List(), Is.Empty);
            values["Input.TransactionSets"] = "850, 855, 850";
            var saved = await client.PostAsync("/edi/partners/edit", new FormUrlEncodedContent(values));
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            var row = store.List().Single();
            var path = $"/edi/partners/edit/{row.Partner.Id}";
            var edit = await client.GetStringAsync(path);
            Assert.That(edit, Does.Contain("Acme &lt;script&gt;").And.Contain("No connection or ERP processing was activated"));
            using var export = await client.GetAsync(path + "?handler=Export");
            Assert.That(export.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var profile = JsonSerializer.Deserialize<TradingPartner>(await export.Content.ReadAsStringAsync(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.DoesNotThrow(profile.Validate);
            Assert.That(profile.TransactionSets, Is.EqualTo(new[] { "850", "855" }));
            Assert.That(await client.GetStringAsync("/edi/partners"), Does.Contain("Acme &lt;script&gt;"));
            values["Input.Version"] = row.Version.ToString();
            values["Input.IsActive"] = "false";
            var deactivated = await client.PostAsync(path, new FormUrlEncodedContent(values));
            Assert.That(deactivated.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await client.GetAsync(path + "?handler=Export")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            var stale = await client.PostAsync(path, new FormUrlEncodedContent(values));
            Assert.That(await stale.Content.ReadAsStringAsync(), Does.Contain("Reload it before saving again"));
            Assert.That(store.List().Single().IsActive, Is.False);
            values.Remove("__RequestVerificationToken");
            Assert.That((await client.PostAsync(path, new FormUrlEncodedContent(values))).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await client.GetAsync($"/edi/partners/edit/{Guid.NewGuid()}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
