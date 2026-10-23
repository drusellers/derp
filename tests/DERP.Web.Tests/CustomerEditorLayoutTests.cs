using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed class CustomerEditorLayoutTests
{
    [Test]
    public async Task New_customer_groups_identity_contact_and_status_before_related_setup()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/master-data/customers/new");
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("<h1>New customer</h1>"));
            Assert.That(html, Does.Contain("Save the customer before adding addresses or payment settings."));
            Assert.That(Regex.Matches(html, "<fieldset>").Count, Is.EqualTo(3));
            Assert.That(html, Does.Contain("<legend>Customer details</legend>"));
            Assert.That(html, Does.Contain("<legend>Primary contact</legend>"));
            Assert.That(html, Does.Contain("<legend>Account status</legend>"));
            Assert.That(html.IndexOf("name=\"Input.Name\"", StringComparison.Ordinal),
                Is.LessThan(html.IndexOf("name=\"Input.Number\"", StringComparison.Ordinal)));
            Assert.That(html, Does.Contain("name=\"Input.NewId\""));
            Assert.That(html, Does.Contain("name=\"Input.Version\""));
            Assert.That(html, Does.Contain("name=\"__RequestVerificationToken\""));
            Assert.That(html, Does.Not.Contain("stable UUID"));
            Assert.That(html, Does.Not.Contain("id=\"customer-setup-title\""));
        });
    }
}
