using DERP.Abstractions.Onboarding;
using Microsoft.AspNetCore.Mvc;
using DERP.Web.Onboarding;

namespace DERP.Web.Pages.Onboarding;

public abstract class OnboardingPageModel(LocalCompanyBinding binding) : WritePageModel
{
    public override void OnPageHandlerExecuting(Microsoft.AspNetCore.Mvc.Filters.PageHandlerExecutingContext context)
    {
        Response.Headers.CacheControl = "no-store";
        base.OnPageHandlerExecuting(context);
    }
    public Guid CompanyId { get; private set; }
    public bool Configured => CompanyId != Guid.Empty;
    protected async Task<bool> Run(Func<Task> action)
    {
        try
        {
            CompanyId = await binding.Resolve(HttpContext.RequestAborted);
            if (!Configured) { ModelState.AddModelError("", "Initialize this database with mise run starter:company before starting onboarding."); return false; }
            return await TryWriteAsync(action);
        }
        catch (UnauthorizedAccessException) { Response.StatusCode = 403; ModelState.AddModelError("", "Onboarding access denied. Check the database company binding."); }
        catch (KeyNotFoundException) { Response.StatusCode = 404; ModelState.AddModelError("", "Onboarding record was not found."); }
        return false;
    }
    public sealed class CommandInput
    {
        public Guid CommandId { get; set; } = Guid.NewGuid();
        public Guid ExpectedVersion { get; set; }
        public string Reason { get; set; } = "";
    }
}
