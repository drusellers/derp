using DERP.Abstractions;
using DERP.Web.Pages.ScreenManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Tests;

public sealed class ScreenTemplatePageTests
{
    private sealed class TemplateReader(bool allowed) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            Assert.That(operation, Is.EqualTo("ReadScreenLayouts"));
            Assert.That(resourceId, Is.EqualTo(Guid.Empty));
            return Task.FromResult(allowed);
        }
    }

    [Test]
    public async Task Gallery_allows_readers_without_business_services_and_denies_other_users()
    {
        Assert.That(await new TemplatesModel(new TemplateReader(true)).OnGetAsync(default), Is.TypeOf<PageResult>());
        var denied = await new TemplatesModel(new TemplateReader(false)).OnGetAsync(default);
        Assert.That(denied, Is.TypeOf<StatusCodeResult>());
        Assert.That(((StatusCodeResult)denied).StatusCode, Is.EqualTo(403));
        Assert.That(((StatusCodeResult)new TemplatesModel(new TemplateReader(true)).OnPost()).StatusCode, Is.EqualTo(405));
    }
}
