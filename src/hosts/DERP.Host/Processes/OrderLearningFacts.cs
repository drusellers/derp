using DERP.Abstractions;
using DERP.PaymentTerms;
using DERP.Processes;

namespace DERP.Web.Processes;

public sealed record ProcessDocumentLink(string Label, string Page, Guid Id, string Kind);

// Presentation projections only: no persisted process status, command validation or transaction ownership.
public sealed record OrderLearningFacts(Guid OrderId, string Number, string Partner, string Lifecycle, bool Purchasing,
    bool EntryCaptured, int Lines, int ScheduledLines, int FullGoodsLines, bool AnyGoods, int AllocatedLines, bool AnyAllocated,
    int FullInvoicedLines, bool AnyInvoiced, int DraftInvoices, int PostedInvoices, decimal OpenInvoiceBalance,
    bool CanPrepare, decimal OrderTotal, CreditCheck Credit, OrderFinanceSnapshot Finance,
    IReadOnlyList<OperationPreview> Previews, IReadOnlySet<string> Permissions, IReadOnlyList<ProcessDocumentLink> Documents)
{
    public bool Accepted => Lifecycle == "Accepted";
    public bool Closed => Lifecycle == "Closed";
    public bool Cancelled => Lifecycle == "Cancelled";
    public bool Editable => Lifecycle is "Draft" or "Rejected";
    public IReadOnlyList<OrderCashRow> RelatedCash => Finance.Cash.Where(c => c.SourceOrderId == OrderId || c.AssignedOrderId == OrderId || c.AppliedHere).ToArray();
}

public static class OrderProcessEvaluation
{
    public static IReadOnlyList<StepEvaluation> Evaluate(OrderLearningFacts facts)
    {
        var f = facts;
        bool Permit(string key) => f.Permissions.Contains(key);
        bool Preview(string verb, string outcome) => f.Previews.Any(p => p.Operation == verb && p.Evaluation.Outcome == outcome);
        StepCompletion Progress(bool done, bool partial = false) => done ? StepCompletion.Completed : partial ? StepCompletion.Partial : StepCompletion.NotStarted;
        StepEvaluation Step(string key, StepReadiness readiness, StepCompletion completion, string reason = "", decimal? done = null, decimal? total = null) =>
            new(key, readiness, completion, reason.Length == 0 ? [] : [reason], done, total);
        StepReadiness Available(bool value) => value ? StepReadiness.Available : StepReadiness.Blocked;
        var fullGoods = f.Lines > 0 && f.FullGoodsLines == f.Lines;
        var fullBilling = f.Lines > 0 && f.FullInvoicedLines == f.Lines;
        var related = f.RelatedCash;
        var postedCash = related.Where(c => c.Status == "Posted").Sum(c => c.Amount);
        var cashPartial = related.Count > 0;
        var approvalVerb = f.Purchasing ? "ApprovePurchaseOrder" : "ApproveOrder";
        var submitVerb = f.Purchasing ? "SubmitPurchaseOrder" : "SubmitOrder";
        var closeVerb = f.Purchasing ? "ClosePurchaseOrder" : "CloseOrder";
        var steps = new List<StepEvaluation>
        {
            Step("entry", f.Editable ? Available(Permit("edit")) : StepReadiness.NotApplicable,
                Progress(f.EntryCaptured, f.Lines > 0), f.Editable && !Permit("edit") ? "You do not have permission to edit this order." : ""),
            Step("approval", f.Cancelled || f.Accepted || f.Closed ? StepReadiness.NotApplicable : Available(Preview(submitVerb, "submitted") || Preview(approvalVerb, "accepted")),
                Progress(f.Accepted || f.Closed), f.Accepted || f.Closed ? "Approval is retained in the order lifecycle; no new approval is needed."
                    : "Use the order's decision preview to resolve submission/approval blockers. Rejected orders must be revised, not treated as merchandise returns."),
            Step("schedule", f.Editable || f.Accepted ? Available(Permit("schedule")) : StepReadiness.NotApplicable,
                Progress(f.Lines > 0 && f.ScheduledLines == f.Lines, f.ScheduledLines > 0), "Scheduling is optional planning, not proof of availability or a required process sequence.", f.ScheduledLines, f.Lines),
            Step("prepayment", !f.Credit.Prepay || f.Credit.OrderTotal <= 0 || f.Cancelled ? StepReadiness.NotApplicable : Available(Permit("assign") || Permit("cash")),
                !f.Credit.Prepay || f.Credit.OrderTotal <= 0 ? StepCompletion.NotStarted : Progress(f.Credit.ReleaseAllowed, f.Credit.Funded > 0),
                !f.Credit.Prepay ? "This order uses NetDays terms, so the PREPAY branch does not apply." : "Posted order funding is distinct from invoice settlement. Commands recheck release rules.", f.Credit.Prepay ? f.Credit.Funded : null, f.Credit.Prepay ? f.Credit.OrderTotal : null)
        };
        if (!f.Purchasing) steps.Add(Step("allocation", f.Cancelled || fullGoods ? StepReadiness.NotApplicable : Available(f.Accepted && f.Credit.ReleaseAllowed && Permit("allocate")),
            Progress(!fullGoods && f.Lines > 0 && f.AllocatedLines == f.Lines - f.FullGoodsLines, f.AnyAllocated),
            "Current outstanding lines with full allocation are counted; completed shipping is not used to invent historical allocation evidence.", f.AllocatedLines, f.Lines - f.FullGoodsLines));
        steps.AddRange([
            Step("goods", f.Cancelled || fullGoods ? StepReadiness.NotApplicable : Available(f.Accepted && f.Credit.ReleaseAllowed && Permit("goods")),
                Progress(fullGoods, f.AnyGoods), fullGoods ? "All order lines have their full posted physical quantities. Billing and settlement are evaluated separately."
                    : !f.Credit.ReleaseAllowed ? "The authorized credit/funding check blocks release. Resolve it in the standard workspace." : "Open the physical operation to select bins/quantities and evaluate stock and execution-policy checks.", f.FullGoodsLines, f.Lines),
            Step("invoice", f.DraftInvoices > 0 ? StepReadiness.Available : fullBilling || f.Cancelled ? StepReadiness.NotApplicable : Available(f.CanPrepare && Permit("prepare")),
                Progress(fullBilling, f.AnyInvoiced || f.DraftInvoices > 0), f.DraftInvoices > 0 ? "Draft invoices exist; review/post them in their owning screens. Draft reservations are not posted billing."
                    : f.CanPrepare ? "Prepare remaining eligible quantities. Posting is a separate operation with its own checks." : "No additional eligible quantities are currently available to prepare. Review existing invoices and their source quantities.", f.FullInvoicedLines, f.Lines),
            Step("cash", Available(Permit("cash")), f.OrderTotal <= 0 ? StepCompletion.NotStarted
                    : Progress(!f.Finance.MoreCash && postedCash >= f.OrderTotal, cashPartial),
                f.Finance.MoreCash ? "The cash inquiry is bounded; inspect the full cash list before drawing conclusions."
                    : "Progress counts posted cash with an origin, assignment or application link to this order, not all partner cash. This is not a funding or settlement balance.", postedCash, f.OrderTotal),
            Step("apply", f.PostedInvoices == 0 ? StepReadiness.Blocked : f.OpenInvoiceBalance <= 0 ? StepReadiness.NotApplicable : Available(Permit("apply")),
                Progress(f.PostedInvoices > 0 && f.OpenInvoiceBalance == 0, f.OpenInvoiceBalance > 0 && f.Documents.Any(d => d.Kind == "application")),
                f.PostedInvoices == 0 ? "There are no posted invoices to settle yet." : f.OpenInvoiceBalance == 0 ? "Current posted invoices are settled. Future invoices may require additional applications."
                    : "Apply posted cash to current open invoices. This remains available after order closure and while other order activities continue."),
            Step("close", f.Cancelled || f.Closed ? StepReadiness.NotApplicable : Available(Preview(closeVerb, "closed")), Progress(f.Closed),
                "Closure checks full physical processing and billing, not settlement. Review the authoritative close preview."),
            Step("accounting", Available(f.Documents.Any(d => d.Kind == "journal")), StepCompletion.NotStarted,
                "Journal references are evidence, not a recorded review or reconciliation. Selecting this lesson never marks accounting complete.")
        ]);
        return steps.AsReadOnly();
    }
}
