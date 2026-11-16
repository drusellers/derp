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
    public Guid CompanyId => binding.CompanyId;
    public bool Configured => CompanyId != Guid.Empty;
    protected async Task<bool> Run(Func<Task> action)
    {
        if (!Configured) { ModelState.AddModelError("", "Configure DERP_ONBOARDING_COMPANY_ID for this database before starting onboarding."); return false; }
        try { return await TryWriteAsync(action); }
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
