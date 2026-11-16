using DERP.Abstractions.Onboarding;
using DERP.Web.Onboarding;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Onboarding;

public sealed class IndexModel(IOnboardingService service, LocalCompanyBinding binding) : OnboardingPageModel(binding)
{
    public OnboardingPage<OnboardingSummary>? Sessions { get; private set; }
    public Dictionary<Guid, OnboardingProgress> Progress { get; } = [];
    [BindProperty] public Guid CommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid OnboardingId { get; set; } = Guid.NewGuid();
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    private async Task Load(CancellationToken ct)
    {
        Sessions = await service.List(CompanyId, 20, Offset, ct);
        foreach (var row in Sessions.Rows) Progress[row.Id] = await service.Progress(CompanyId, row.Id, ct: ct);
    }
    public async Task OnGetAsync(CancellationToken ct) => _ = await Run(() => Load(ct));
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid && await Run(async () => await service.Start(CompanyId, new(CommandId, OnboardingId), ct)))
            return RedirectToPage("Details", new { id = OnboardingId });
        await Run(() => Load(ct)); return Page();
    }
}
