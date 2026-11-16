using DERP.Abstractions;
using DERP.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Viewer = DERP.Web.Pages.Configuration.IndexModel;

namespace DERP.Web.Tests;

public sealed class ConfigurationViewerTests
{
    [TestCase("Llm:OpenAi:ApiKey", true)]
    [TestCase("Database:ConnectionStrings:Derp", true)]
    [TestCase("Service:client_secret", true)]
    [TestCase("Service:access-token", true)]
    [TestCase("Email:Provider", false)]
    public void Sensitive_keys_are_redacted(string key, bool expected) =>
        Assert.That(Viewer.IsSensitiveKey(key), Is.EqualTo(expected));

    [Test]
    public async Task Read_permission_is_required_before_database_access()
    {
        await using var db = new ConfigurationDbContext(new DbContextOptionsBuilder<ConfigurationDbContext>()
            .UseNpgsql("Host=localhost;Database=not_contacted").Options);
        var page = new Viewer(db, new Denied());
        Assert.That(await page.OnGetAsync(default), Is.TypeOf<StatusCodeResult>().With.Property("StatusCode").EqualTo(403));
    }

    private sealed class Denied : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            Assert.That(operation, Is.EqualTo("ReadConfiguration"));
            return Task.FromResult(false);
        }
    }
}
