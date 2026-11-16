using System.Text.Json;
using DERP.Abstractions.Onboarding;
using DERP.Web.Onboarding;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace DERP.Web.Pages.Onboarding;

public sealed class DetailsModel(IOnboardingService service, LocalCompanyBinding binding) : OnboardingPageModel(binding)
{
    public OnboardingDetail? Detail { get; private set; }
    public OnboardingPage<OnboardingItemView>? Items { get; private set; }
    public OnboardingPage<OnboardingEntryView>? History { get; private set; }
    public List<OnboardingProgress> Progress { get; } = [];
    [BindProperty(SupportsGet = true)] public int ItemOffset { get; set; }
    [BindProperty(SupportsGet = true)] public int HistoryOffset { get; set; }
    [BindProperty, ValidateNever] public NoteInput Note { get; set; } = new();
    [BindProperty, ValidateNever] public PromotionInput Promotion { get; set; } = new();
    [BindProperty, ValidateNever] public CommandInput Completion { get; set; } = new();
    [BindProperty, ValidateNever] public CommandInput Cancellation { get; set; } = new();
    public sealed class NoteInput
    {
        public Guid CommandId { get; set; } = Guid.NewGuid();
        public Guid ExpectedVersion { get; set; }
        public string ModuleId { get; set; } = "GL";
        public string Text { get; set; } = "";
    }
    public sealed class PromotionInput
    {
        public Guid CommandId { get; set; } = Guid.NewGuid();
        public Guid ExpectedVersion { get; set; }
        public Guid EntryId { get; set; }
        public string ModuleId { get; set; } = "GL";
        public string SectionId { get; set; } = "gl.setup";
        public string Title { get; set; } = "";
        public OnboardingItemKind Kind { get; set; } = OnboardingItemKind.Task;
        public bool Required { get; set; }
        public string Reason { get; set; } = "";
    }
    private async Task Load(Guid id, bool initialize, CancellationToken ct)
    {
        Detail = await service.Detail(CompanyId, id, ct);
        Items = await service.Items(CompanyId, id, 50, ItemOffset, ct);
        History = await service.History(CompanyId, id, limit: 20, offset: HistoryOffset, ct: ct);
        Progress.Clear();
        foreach (var module in Detail.Sections.Select(s => s.ModuleId).Distinct())
            Progress.Add(await service.Progress(CompanyId, id, module, ct));
        if (initialize || Note.ExpectedVersion == Guid.Empty) Note.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize || Promotion.ExpectedVersion == Guid.Empty) Promotion.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize || Completion.ExpectedVersion == Guid.Empty) Completion.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize || Cancellation.ExpectedVersion == Guid.Empty) Cancellation.ExpectedVersion = Detail.Onboarding.Version;
    }
    public async Task OnGetAsync(Guid id, CancellationToken ct) => _ = await Run(() => Load(id, true, ct));
    private async Task<IActionResult> Save(Guid id, Func<Task> action, CancellationToken ct)
    {
        if (ModelState.IsValid && await Run(action)) return RedirectToPage(new { id });
        await Run(() => Load(id, false, ct)); return Page();
    }
    public Task<IActionResult> OnPostNoteAsync(Guid id, CancellationToken ct) => Save(id, async () =>
        await service.Record(CompanyId, id, new(Note.CommandId, Note.ExpectedVersion, Note.ModuleId, null, OnboardingEntryType.Note, JsonSerializer.SerializeToElement(Note.Text)), ct), ct);
    public Task<IActionResult> OnPostPromoteAsync(Guid id, CancellationToken ct) => Save(id, async () =>
        await service.Promote(CompanyId, id, new(Promotion.CommandId, Promotion.ExpectedVersion, Promotion.EntryId, Promotion.ModuleId,
            Promotion.SectionId, Promotion.Title, Promotion.Kind, Promotion.Required, Promotion.Reason), ct), ct);
    public Task<IActionResult> OnPostCompleteAsync(Guid id, CancellationToken ct) => Save(id, async () =>
        await service.Complete(CompanyId, id, new(Completion.CommandId, Completion.ExpectedVersion, Completion.Reason), ct), ct);
    public Task<IActionResult> OnPostCancelAsync(Guid id, CancellationToken ct) => Save(id, async () =>
        await service.Cancel(CompanyId, id, new(Cancellation.CommandId, Cancellation.ExpectedVersion, Cancellation.Reason), ct), ct);
}
