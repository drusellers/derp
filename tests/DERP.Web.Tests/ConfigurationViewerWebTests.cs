using System.Net;
using DERP.Configuration;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Configuration_viewer_filters_scopes_statuses_and_hides_values_without_writes()
    {
        var prefix = "ConfigViewer-" + Guid.NewGuid().ToString("N") + ":";
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([
            new(prefix + "Visible", "<script>alert(1)</script>"),
            new(prefix + "Visible", "other-scope-value", "ViewerEnvironment"),
            new(prefix + "ApiKey", "do-not-disclose-this-secret"),
            new(prefix + "Inactive", "inactive-value"),
            new(prefix + "Deleted", "deleted-value")
        ]);
        var entries = await db.ConfigurationEntries.IgnoreQueryFilters().Where(e => e.Key.StartsWith(prefix)).ToListAsync();
        entries.Single(e => e.Key == prefix + "Inactive").IsActive = false;
        entries.Single(e => e.Key == prefix + "Deleted").IsDeleted = true;
        await db.SaveChangesAsync();
        var versions = entries.ToDictionary(e => e.Id, e => e.Version);
        var path = "/configuration?Search=" + Uri.EscapeDataString(prefix.ToLowerInvariant());
        var hidden = await Get(path);
        Assert.That(hidden, Does.Contain(prefix + "Visible").And.Contain(prefix + "ApiKey")
            .And.Not.Contain(prefix + "Inactive").And.Not.Contain(prefix + "Deleted")
            .And.Not.Contain("other-scope-value").And.Not.Contain("do-not-disclose-this-secret"));
        Assert.That(hidden, Does.Contain("Read-only diagnostics").And.Contain("not effective runtime settings")
            .And.Contain("href=\"/configuration\""));
        using (var response = await client.GetAsync(path))
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var shown = await Get(path + "&ShowValues=true&GlobalOnly=true");
        Assert.That(shown, Does.Contain("&lt;script&gt;").And.Contain("[Redacted]")
            .And.Not.Contain("<script>alert(1)</script>").And.Not.Contain("other-scope-value")
            .And.Not.Contain("do-not-disclose-this-secret"));
        var scoped = await Get(path + "&ShowValues=true&EnvironmentName=ViewerEnvironment");
        Assert.That(scoped, Does.Contain("other-scope-value").And.Not.Contain(prefix + "ApiKey"));
        Assert.That(await Get(path + "&EnvironmentName=viewerenvironment"), Does.Contain("No configuration rows match"));
        Assert.That(await Get(path + "&Status=inactive"), Does.Contain(prefix + "Inactive").And.Not.Contain(prefix + "Deleted"));
        Assert.That(await Get(path + "&Status=deleted"), Does.Contain(prefix + "Deleted").And.Not.Contain(prefix + "Inactive"));
        Assert.That(await Get(path + "&Status=all"), Does.Contain(prefix + "Deleted").And.Contain(prefix + "Inactive"));
        Assert.That(await Get(path + "&GlobalOnly=true&EnvironmentName=ViewerEnvironment"),
            Does.Contain("Choose a named environment or global only"));
        Assert.That(await Get(path + "&PageNumber=0"), Does.Contain("validation-summary-errors"));
        Assert.That(await Get(path + "&Status=invalid"), Does.Contain("validation-summary-errors"));
        Assert.That(await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Key.StartsWith(prefix)).ToDictionaryAsync(e => e.Id, e => e.Version), Is.EquivalentTo(versions));
    }

    [Test]
    public async Task Configuration_viewer_paginates_with_filters_and_values_preserved()
    {
        var prefix = "ConfigPages-" + Guid.NewGuid().ToString("N") + ":";
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync(Enumerable.Range(0, 51)
            .Select(i => new DerpConfigurationValue(prefix + i.ToString("D3"), "value-" + i, "ViewerPages")).ToArray());
        var path = "/configuration?Search=" + prefix + "&EnvironmentName=ViewerPages&Status=all&ShowValues=true";
        var first = await Get(path);
        Assert.That(first, Does.Contain(prefix + "000").And.Contain(prefix + "049").And.Not.Contain(prefix + "050"));
        Assert.That(first, Does.Contain(">Next</a>").And.Contain("PageNumber=2")
            .And.Contain("EnvironmentName=ViewerPages").And.Contain("ShowValues=True"));
        var second = await Get(path + "&PageNumber=2");
        Assert.That(second, Does.Contain(prefix + "050").And.Not.Contain(prefix + "049")
            .And.Contain(">Previous</a>").And.Not.Contain(">Next</a>"));
    }
}
