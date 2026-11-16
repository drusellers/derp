using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Onboarding;
using DERP.FunctionalDesign;
using DERP.Web.Onboarding;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace DERP.Web.Pages.Onboarding;

public sealed class ItemModel(IOnboardingService service, LocalCompanyBinding binding, FunctionalDesignOperations design,
    IOperationAuthorizer authorizer) : OnboardingPageModel(binding)
{
    public OnboardingDetail? Detail { get; private set; }
    public OnboardingItemView? Item { get; private set; }
    public OnboardingPage<OnboardingEntryView>? History { get; private set; }
    public List<OnboardingItemView> Dependencies { get; } = [];
    public OperationPreview? Preview { get; private set; }
    public string? ReferenceUrl { get; private set; }
    [BindProperty(SupportsGet = true)] public int HistoryOffset { get; set; }
    [BindProperty, ValidateNever] public EntryInput Entry { get; set; } = new();
    [BindProperty, ValidateNever] public ChangeInput Change { get; set; } = new();
    [BindProperty, ValidateNever] public ReferenceInput Reference { get; set; } = new();
    [BindProperty, ValidateNever] public CommandInput Verification { get; set; } = new();
    public sealed class EntryInput
    {
        public Guid CommandId { get; set; } = Guid.NewGuid();
        public Guid ExpectedVersion { get; set; }
        public OnboardingEntryType Type { get; set; } = OnboardingEntryType.Note;
        public string Text { get; set; } = "";
        public string[] Choices { get; set; } = [];
        public OnboardingStage Stage { get; set; } = OnboardingStage.Requirement;
        public Guid? SupersedesEntryId { get; set; }
    }
    public sealed class ChangeInput
    {
        public Guid CommandId { get; set; } = Guid.NewGuid();
        public Guid ExpectedVersion { get; set; }
        public OnboardingItemStatus Status { get; set; } = OnboardingItemStatus.InProgress;
        public string? AssignedTo { get; set; }
        public bool ChangeAssignee { get; set; }
        public string Reason { get; set; } = "";
    }
    public sealed class ReferenceInput
    {
        public Guid CommandId { get; set; } = Guid.NewGuid();
        public Guid ExpectedVersion { get; set; }
        public string Type { get; set; } = "GL/account";
        public Guid Id { get; set; }
        public string Reason { get; set; } = "";
    }
    private async Task Load(Guid id, Guid itemId, bool initialize, CancellationToken ct)
    {
        Detail = await service.Detail(CompanyId, id, ct);
        Item = await service.ItemDetail(CompanyId, id, itemId, ct);
        History = await service.History(CompanyId, id, itemId, 20, HistoryOffset, ct);
        Dependencies.Clear();
        foreach (var dependency in Item.Dependencies) Dependencies.Add(await service.ItemDetail(CompanyId, id, dependency, ct));
        if (Item.ConfigurationReference is { } reference)
        {
            ReferenceUrl = (reference.ModuleId, reference.Kind) switch
            {
                ("GL", "account") => "/finance/accounts/" + reference.Id,
                ("GL", "accounting-period") => "/finance/periods/" + reference.Id,
                ("FDD", "interview") => "/functional-design/" + reference.Id,
                _ => null
            };
            if (reference.ModuleId == "GL" && reference.Kind == "account" && !await authorizer.IsAllowed("ReadAccount", reference.Id, ct)) ReferenceUrl = null;
            if (reference.ModuleId == "GL" && reference.Kind == "accounting-period"
                && !await authorizer.IsAllowed("ReadAccountingPeriods", reference.Id, ct)) ReferenceUrl = null;
            if (reference.ModuleId == "FDD" && reference.Kind == "interview"
                && !await authorizer.IsAllowed("ReadFunctionalDesign", reference.Id, ct)) ReferenceUrl = null;
            if (reference.ModuleId == "FDD" && reference.Kind == "receipt")
            {
                // Resolve receipt to its owner through FDD, never guess a session URL from a receipt UUID.
                // Retained evidence remains readable when its owning record is unavailable.
                try { ReferenceUrl = "/functional-design/" + (await design.Receipt(reference.Id, ct)).SessionId; }
                catch (Exception ex) when (ex is UnauthorizedAccessException or KeyNotFoundException) { ReferenceUrl = null; }
            }
        }
        if (initialize || Entry.ExpectedVersion == Guid.Empty) Entry.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize || Change.ExpectedVersion == Guid.Empty) Change.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize || Reference.ExpectedVersion == Guid.Empty) Reference.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize || Verification.ExpectedVersion == Guid.Empty) Verification.ExpectedVersion = Detail.Onboarding.Version;
        if (initialize)
        {
            Change.Status = Item.Status == OnboardingItemStatus.Completed ? OnboardingItemStatus.InProgress : Item.Status;
            Change.AssignedTo = Item.AssignedTo;
            if (Item.Definition.AllowedReferences.FirstOrDefault() is { } allowed)
                Reference.Type = allowed.ModuleId + "/" + allowed.Kind;
        }
    }
    public async Task OnGetAsync(Guid id, Guid itemId, CancellationToken ct) => _ = await Run(() => Load(id, itemId, true, ct));
    public async Task OnGetPreviewAsync(Guid id, Guid itemId, CancellationToken ct) => _ = await Run(async () =>
    {
        await Load(id, itemId, true, ct);
        Preview = await service.Preview(CompanyId, id, "Verify", itemId, ct);
    });
    private async Task<IActionResult> Save(Guid id, Guid itemId, Func<Task> action, CancellationToken ct)
    {
        if (ModelState.IsValid && await Run(action)) return RedirectToPage(new { id, itemId });
        await Run(() => Load(id, itemId, false, ct)); return Page();
    }
    public Task<IActionResult> OnPostEntryAsync(Guid id, Guid itemId, CancellationToken ct) => Save(id, itemId, async () =>
    {
        var item = await service.ItemDetail(CompanyId, id, itemId, ct);
        JsonElement content;
        try
        {
            content = Entry.Type == OnboardingEntryType.Answer ? item.Definition.AnswerKind switch
            {
                OnboardingAnswerKind.Boolean or OnboardingAnswerKind.Number => JsonSerializer.Deserialize<JsonElement>(Entry.Text),
                OnboardingAnswerKind.MultipleChoice => JsonSerializer.SerializeToElement(Entry.Choices),
                _ => JsonSerializer.SerializeToElement(Entry.Text)
            } : JsonSerializer.SerializeToElement(Entry.Text);
        }
        catch (JsonException) { throw new ArgumentException("Enter a valid typed answer."); }
        await service.Record(CompanyId, id, new(Entry.CommandId, Entry.ExpectedVersion, item.ModuleId, itemId, Entry.Type, content, Entry.Stage, Entry.SupersedesEntryId), ct);
    }, ct);
    public Task<IActionResult> OnPostChangeAsync(Guid id, Guid itemId, CancellationToken ct) => Save(id, itemId, async () =>
        await service.ChangeItem(CompanyId, id, itemId, new(Change.CommandId, Change.ExpectedVersion, Change.Reason, Change.Status, Change.AssignedTo, Change.ChangeAssignee), ct), ct);
    public Task<IActionResult> OnPostLinkAsync(Guid id, Guid itemId, CancellationToken ct) => Save(id, itemId, async () =>
    {
        var type = Reference.Type.Split('/');
        if (type.Length != 2) throw new ArgumentException("Choose a supported reference type.");
        await service.Link(CompanyId, id, itemId, new(Reference.CommandId, Reference.ExpectedVersion, Reference.Reason,
            new(type[0], type[1], Reference.Id)), ct);
    }, ct);
    public Task<IActionResult> OnPostVerifyAsync(Guid id, Guid itemId, CancellationToken ct) => Save(id, itemId, async () =>
        await service.Verify(CompanyId, id, itemId, new(Verification.CommandId, Verification.ExpectedVersion, Verification.Reason), ct), ct);
}
