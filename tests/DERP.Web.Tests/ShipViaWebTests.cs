using System.Net;
using DERP.OrderToCash;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Ship_via_management_saves_blank_new_row_and_rejects_stale_and_unroutable_configuration()
    {
        var html = await Get("/settings/ship-via");
        Assert.That(html, Does.Contain("Ship Via").And.Contain("Standard").And.Contain("Two Day").And.Contain("Next Day"));
        var request = new Dictionary<string, string>
        {
            ["ExpectedVersion"] = Hidden(html, "ExpectedVersion"), ["DefaultShipViaId"] = "standard"
        };
        for (var i = 0; i < ShipViaCatalog.Defaults.Count; i++)
        {
            var policy = ShipViaCatalog.Defaults[i];
            request[$"Policies[{i}].Id"] = policy.Id;
            request[$"Policies[{i}].Name"] = policy.Name;
            request[$"Policies[{i}].MaximumCalendarDays"] = policy.MaximumCalendarDays.ToString();
            request[$"Policies[{i}].AllowedServiceIds"] = string.Join(", ", policy.AllowedServiceIds);
            request[$"Policies[{i}].IsActive"] = "true";
        }
        request["Policies[3].Id"] = "";
        request["Policies[3].Name"] = "";
        request["Policies[3].MaximumCalendarDays"] = "3";
        request["Policies[3].AllowedServiceIds"] = "";
        using (var saved = await Post("/settings/ship-via", request)) await AssertRedirect(saved);
        using (var stale = await Post("/settings/ship-via", request))
        {
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(await stale.Content.ReadAsStringAsync(), Does.Contain("Reload the page before saving"));
        }
        html = await Get("/settings/ship-via");
        request["ExpectedVersion"] = Hidden(html, "ExpectedVersion");
        request["Policies[0].AllowedServiceIds"] = "first-class";
        using var invalid = await Post("/settings/ship-via", request);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("No active carrier service meets Ship Via"));
        Assert.That(await Get("/settings/ship-via"), Does.Contain("one-day, two-day, three-day"));
    }
}
