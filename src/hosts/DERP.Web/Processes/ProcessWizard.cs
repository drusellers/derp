using DERP.Processes;
using DERP.Purchasing;
using DERP.Sales;
using DERP.Web.Pages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Processes;

public sealed record WizardMetric(string Label, string Value);
public sealed record WizardAttachment(string SubjectLabel, string Number, string Partner, IReadOnlyList<WizardMetric> Metrics,
    ProcessEvaluation Evaluation, WorkflowHint Hint, IReadOnlyList<ProcessDocumentLink> Documents,
    IReadOnlyDictionary<string, WizardDestination> Destinations, string? RecommendedStep = null, string? Notice = null,
    IReadOnlyList<DERP.Abstractions.OperationPreview>? Previews = null);
public sealed record WizardDestination(string Page, Dictionary<string, string> Values, string? Fragment = null);

public interface IProcessWizardSource
{
    string Key { get; }
    string SubjectLabel { get; }
    Task<Guid?> Find(string number, CancellationToken ct);
    Task<WizardAttachment> Resolve(Guid id, CancellationToken ct);
}
public sealed class SalesWizardSource(SalesDbContext orders, ProcessEvaluator<SalesProcessContext> evaluator) : IProcessWizardSource
{
    public string Key => "order-to-cash";
    public string SubjectLabel => "Sales order";
    public Task<Guid?> Find(string number, CancellationToken ct) => orders.SalesOrders.AsNoTracking().Where(o => o.Number == number).Select(o => (Guid?)o.Id).SingleOrDefaultAsync(ct);
    public async Task<WizardAttachment> Resolve(Guid id, CancellationToken ct)
    {
        var subject = new ProcessSubject("sales.order", id);
        var context = await evaluator.Context(subject, ct);
        return OrderWizardPresentation.Attach(context.Facts, await evaluator.Evaluate(subject, ct), context.Hint);
    }
}
public sealed class PurchasingWizardSource(PurchasingDbContext orders, ProcessEvaluator<PurchasingProcessContext> evaluator) : IProcessWizardSource
{
    public string Key => "procure-to-pay";
    public string SubjectLabel => "Purchase order";
    public Task<Guid?> Find(string number, CancellationToken ct) => orders.PurchaseOrders.AsNoTracking().Where(o => o.Number == number).Select(o => (Guid?)o.Id).SingleOrDefaultAsync(ct);
    public async Task<WizardAttachment> Resolve(Guid id, CancellationToken ct)
    {
        var subject = new ProcessSubject("purchase.order", id);
        var context = await evaluator.Context(subject, ct);
        return OrderWizardPresentation.Attach(context.Facts, await evaluator.Evaluate(subject, ct), context.Hint);
    }
}

// Request-scoped orchestration of presentation only. There are deliberately no command handlers here.
public sealed class ProcessWizard(IEnumerable<IProcessWizardSource> sources, ProcessPresentation presentation)
{
    private readonly IReadOnlyDictionary<string, IProcessWizardSource> byKey = sources.ToDictionary(s => s.Key, StringComparer.Ordinal);
    public bool Supports(string key) => byKey.ContainsKey(key);
    public string SubjectLabel(string key) => byKey.TryGetValue(key, out var source) ? source.SubjectLabel : "Business document";
    public async Task<Guid?> Find(string key, string number, CancellationToken ct)
    {
        if (!presentation.Visible) throw new InvalidOperationException("Guided processes are disabled.");
        if (number.Length is < 1 or > 50) throw new ArgumentException("Enter an existing order number (at most 50 characters).");
        return await byKey[key].Find(number.Trim(), ct);
    }
    public Task<WizardAttachment> Resolve(string key, Guid id, CancellationToken ct)
    {
        if (!presentation.Visible) throw new InvalidOperationException("Guided processes are disabled.");
        if (id == Guid.Empty || !byKey.TryGetValue(key, out var source)) throw new ArgumentException("Select a supported process and real order.");
        return source.Resolve(id, ct);
    }

}
