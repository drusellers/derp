using DERP.Processes;
using DERP.Web.Pages;

namespace DERP.Web.Processes;

// OTC/PTP adapters project order facts into the generic wizard shell. Future subjects supply their own metrics and destinations.
public static class OrderWizardPresentation
{
    public static WizardAttachment Attach(OrderLearningFacts facts, ProcessEvaluation evaluation, WorkflowHint hint)
    {
        var metrics = new WizardMetric[]
        {
            new("Authoritative order lifecycle", facts.Lifecycle),
            new("Physical processing", $"{facts.FullGoodsLines} / {facts.Lines} fully processed lines"),
            new("Billing", $"{facts.FullInvoicedLines} / {facts.Lines} fully posted lines · {facts.DraftInvoices} draft invoices"),
            new("Current posted invoice balance", facts.OpenInvoiceBalance.ToString("0.00"))
        };
        var destinations = evaluation.Steps.ToDictionary(step => step.StepKey, step => Destination(step.StepKey, facts), StringComparer.Ordinal);
        return new(facts.Purchasing ? "Purchase order" : "Sales order", facts.Number, facts.Partner, metrics, evaluation, hint,
            facts.Documents, destinations, Recommend(facts, evaluation, hint),
            facts.Finance.MoreCash || facts.Finance.MoreInvoices ? "Finance document lists are bounded. Review the owning ERP screens for all documents; incomplete lists do not prove completion." : null,
            facts.Previews);
    }
    private static string Recommend(OrderLearningFacts facts, ProcessEvaluation evaluation, WorkflowHint hint)
    {
        var preferred = hint.Fragment == "order-delivery" ? "entry" : hint.Fragment == "order-approval" ? "approval"
            : hint.Finance is "RecordCash" or "PostCash" or "AssignCash" ? "prepayment"
            : hint.Finance == "ApplyCash" ? "apply" : hint.Finance == "PostInvoice" ? "invoice"
            : hint.Operation switch { "Submit" => "approval", "Revise" => "entry", "Schedule" => "schedule", "Ship" or "Receive" => "goods", "PrepareInvoice" => "invoice", "Close" => "close", _ => null };
        if (facts.Cancelled) return "accounting";
        return preferred is not null && evaluation.Steps.Any(s => s.StepKey == preferred && s.Readiness == StepReadiness.Available)
            ? preferred : evaluation.RecommendedStep ?? "entry";
    }

    public static WizardDestination Destination(string step, OrderLearningFacts facts)
    {
        var root = facts.Purchasing ? "/ProcureToPay" : "/OrderToCash";
        var values = new Dictionary<string, string> { ["id"] = facts.OrderId.ToString() };
        WizardDestination Order(string? operation = null, string? finance = null, string? fragment = null)
        {
            if (operation is not null) values["operation"] = operation;
            if (finance is not null) values["finance"] = finance;
            return new(root + "/Orders/Details", values, fragment);
        }
        switch (step)
        {
            case "entry": return Order(facts.Lifecycle == "Rejected" ? "Revise" : null);
            case "approval": return Order(facts.Lifecycle == "Draft" ? "Submit" : null, fragment: "order-approval");
            case "schedule": return Order("Schedule");
            case "prepayment": return Order(finance: OrderWizardFacts.FinanceSuggestion(facts) ?? "RecordCash", fragment: "order-workspace");
            case "allocation": return new("/Warehouse/Fulfill", values);
            case "goods": return new(facts.Purchasing ? "/Warehouse/Receive" : "/Warehouse/Fulfill", values);
            case "invoice":
                if (facts.Finance.Invoices.FirstOrDefault(i => i.Status == "Draft") is { } invoice)
                    return new(root + "/Invoices/Details", new() { ["id"] = invoice.Id.ToString() });
                return Order("PrepareInvoice");
            case "cash":
                if (facts.RelatedCash.FirstOrDefault(c => c.Status == "Draft") is { } cash)
                    return new(root + (facts.Purchasing ? "/Payments/Details" : "/Receipts/Details"), new() { ["id"] = cash.Id.ToString() });
                return new(root + (facts.Purchasing ? "/Payments/New" : "/Receipts/New"), new() { ["sourceOrderId"] = facts.OrderId.ToString() });
            case "apply":
                if (facts.Finance.Invoices.FirstOrDefault(i => i.Status == "Posted" && i.Remaining > 0) is { } open)
                    return new(root + "/Invoices/Details", new() { ["id"] = open.Id.ToString(), ["operation"] = "Apply" });
                return Order(finance: "ApplyCash", fragment: "order-workspace");
            case "close": return Order("Close");
            case "accounting":
                if (facts.Documents.FirstOrDefault(d => d.Kind == "journal") is { } journal)
                    return new(journal.Page, new() { ["id"] = journal.Id.ToString() });
                return new("/Finance/Journals/Index", new());
            default: throw new ArgumentException("Unknown instructional step.");
        }
    }
}
