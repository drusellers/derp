using System.Text.Json;
using DERP.FunctionalDesign;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.FunctionalDesign;

public sealed class DetailsModel(FunctionalDesignOperations design, GlDbContext gl) : WritePageModel
{
    public DesignDetail? Detail { get; private set; }
    public IReadOnlyList<Account> GlAccounts { get; private set; } = [];
    public IEnumerable<Account> AccountsFor(DesignQuestion question) =>
        GlAccounts.Where(a => a.Type == DesignBindings.ReferenceType(question.Binding));
    public DesignPlan? Plan { get; private set; }
    public IReadOnlySet<string> Active { get; private set; } = new HashSet<string>();
    [BindProperty(SupportsGet = true)] public string? EditQuestion { get; set; }
    [BindProperty] public AnswerInput Input { get; set; } = new();
    [BindProperty] public string? AnswerMarkdown { get; set; }
    [BindProperty] public Guid ImportCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid ApplyCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid ExpectedVersion { get; set; }
    [BindProperty] public string? PlanFingerprint { get; set; }
    public sealed class AnswerInput
    {
        public Guid CommandId { get; set; }
        public Guid Version { get; set; }
        public string? QuestionId { get; set; }
        public string? Value { get; set; }
        public List<string> Choices { get; set; } = [];
        public bool Reviewed { get; set; }
        public string? Notes { get; set; }
    }
    public async Task OnGetAsync(Guid id, CancellationToken ct) { ModelState.Clear(); await TryWriteAsync(async () => await Load(id, ct)); }
    public async Task<IActionResult> OnGetExportAsync(Guid id, CancellationToken ct) => Content(await design.Export(id, ct), "text/markdown; charset=utf-8");
    public async Task<IActionResult> OnPostAnswerAsync(Guid id, CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            var detail = await design.Detail(id, ct);
            var q = detail.Definition.Questions.SingleOrDefault(q => q.Id == Input.QuestionId) ?? throw new ArgumentException("Unknown question.");
            JsonElement value;
            try
            {
                value = q.Kind switch
                {
                    "multiple" => Input.Choices.Count == 0 ? JsonSerializer.SerializeToElement<object?>(null) : JsonSerializer.SerializeToElement(Input.Choices),
                    "boolean" or "json" => JsonSerializer.Deserialize<JsonElement>(string.IsNullOrWhiteSpace(Input.Value) ? "null" : Input.Value),
                    _ => JsonSerializer.SerializeToElement(string.IsNullOrWhiteSpace(Input.Value) ? null : Input.Value)
                };
            }
            catch (JsonException ex) { throw new ArgumentException("Enter a valid JSON answer for this structured question.", ex); }
            await design.SaveAnswers(id, new(Input.CommandId, Input.Version, [new(q.Id, value, Input.Reviewed, Input.Notes)]), ct);
        })) return RedirectToPage(new { id });
        await TryWriteAsync(async () => await Load(id, ct)); return Page();
    }
    public async Task<IActionResult> OnPostImportAsync(Guid id, CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            try { await design.Import(id, new(ImportCommandId, AnswerMarkdown ?? ""), ct); }
            catch (JsonException ex) { throw new ArgumentException("The Markdown answer metadata is invalid JSON.", ex); }
        })) return RedirectToPage(new { id });
        await TryWriteAsync(async () => await Load(id, ct)); return Page();
    }
    public async Task<IActionResult> OnPostApplyAsync(Guid id, CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () => await design.Apply(id, new(ApplyCommandId, ExpectedVersion, PlanFingerprint ?? ""), ct)))
            return RedirectToPage(new { id });
        await TryWriteAsync(async () => await Load(id, ct)); return Page();
    }
    private async Task Load(Guid id, CancellationToken ct)
    {
        Detail = await design.Detail(id, ct); Plan = await design.Preview(id, ct);
        Active = DesignDocuments.Active(Detail.Definition, Detail.Session.Answers());
        if (Detail.Definition.Questions.Any(q => q.Reference == "gl-account"))
            GlAccounts = await gl.Accounts.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Number).ToListAsync(ct);
    }
}
