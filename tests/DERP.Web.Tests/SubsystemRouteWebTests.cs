using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Customers;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task Mdm_address_routes_preserve_antiforgery_and_versions_without_legacy_aliases(bool shipTo)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customerPath = await Master("customers", "ROUTE-" + suffix, "Subsystem route customer");
        var customerId = Guid.Parse(Regex.Match(customerPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var id = Guid.NewGuid();
        var kind = shipTo ? "ship-tos" : "bill-tos";
        var path = $"/api/mdm/customers/{customerId}/{kind}/{id}";
        var request = new SaveCustomerAddress(id, "MAIN", new("Address", "1 Main St", null, "Austin", "TX", "78701", "US"));
        using (var noToken = await client.PutAsJsonAsync(path, request))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using (var legacy = await client.PutAsJsonAsync($"/api/customers/{customerId}/{kind}/{id}", request))
                Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using (var saved = await client.PutAsJsonAsync(path, request))
                Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
            using (var stale = await client.PutAsJsonAsync(path, request with { Version = Guid.NewGuid() }))
                Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using var addresses = await client.GetFromJsonAsync<JsonDocument>($"/api/mdm/customers/{customerId}/addresses");
            var rows = addresses!.RootElement.GetProperty("data").GetProperty(shipTo ? "shipTos" : "billTos");
            Assert.That(rows.GetArrayLength(), Is.EqualTo(1));
            Assert.That(rows[0].GetProperty("id").GetGuid(), Is.EqualTo(id));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }
}
