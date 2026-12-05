using DERP.Abstractions;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.ProcureToPay;

public sealed partial class PurchasingAccounting
{
    private static readonly IReadOnlyDictionary<string, DecisionGraph> LegacyGraphs = BuildGraphs(1);
    private static readonly IReadOnlyDictionary<string, DecisionGraph> Graphs = BuildGraphs(2);

    public static DecisionGraph OperationGraph(string verb, int? version = null)
    {
        if (verb == "SavePurchaseOrderDraft")
        {
            if (version is not (null or 1)) throw new ArgumentException("Unknown draft edit graph version.");
            return DraftEditGraph;
        }
        if (verb == "PrepareExpenseBill")
        {
            if (version is not (null or 1)) throw new ArgumentException("Unknown expense bill graph version.");
            var facts = new[] { ("vendor", "Vendor exists and is active?"), ("date", "Invoice and due dates are valid?"),
                ("number", "Vendor invoice number is available?"), ("value", "1–100 positive expense lines form a valid total?"),
                ("accounts", "All coded accounts are active Expense accounts?") };
            var nodes = facts.Select((f, i) => new DecisionNode(f.Item1, f.Item2,
                i + 1 < facts.Length ? facts[i + 1].Item1 : "prepared", "blocked")).ToList();
            nodes.Insert(0, new("permitted", "Actor may prepare this bill?", "vendor", "denied"));
            return new(verb, 1, "permitted", nodes.AsReadOnly(),
                Array.AsReadOnly(new DecisionOutcome[] { new("prepared", "Draft bill created; no GL effect"),
                    new("blocked", "Preconditions not met"), new("denied", "Permission denied") }));
        }
        if (verb == "PostVendorInvoice" && version is null or 4)
            return new(verb, 4, "permitted", Array.AsReadOnly(new DecisionNode[] {
                new("permitted", "Actor may post this invoice?", "state", "denied"),
                new("state", "Vendor invoice is draft?", "value", "blocked"),
                new("value", "Complete receipt-matched or expense bill lines equal a positive total?", "date", "blocked"),
                new("date", "Accounting date is on or after invoice and any receipt dates?", "accounts", "blocked"),
                new("accounts", "Applicable active control and expense accounts are valid?", "posted", "blocked")
            }), Array.AsReadOnly(new DecisionOutcome[] { new("posted", "Post AP and balanced GL"),
                new("blocked", "Preconditions not met"), new("denied", "Permission denied") }));
        if (verb is "PrepareVendorInvoice" or "PostVendorInvoice" && version is null or 3)
        {
            var prior = Graphs[verb];
            var nodes = prior.Nodes.Select(n => n.Id == "value"
                ? n with { Label = "Matched goods plus vendor freight and tax equal a positive invoice total?",
                    Yes = verb == "PrepareVendorInvoice" ? "charges" : n.Yes }
                : n).ToList();
            if (verb == "PrepareVendorInvoice")
                nodes.Add(new("charges", "Vendor freight and nonrecoverable tax are nonnegative two-decimal amounts?", "prepared", "blocked"));
            else
                nodes = nodes.Select(n => n.Id == "accounts"
                    ? n with { Label = "Active control accounts and separate expense accounts for nonzero vendor charges?" } : n).ToList();
            return new(verb, 3, prior.Start, nodes.AsReadOnly(), prior.Outcomes);
        }
        if (verb == "ApplyVendorPayment" && version is null or 3)
        {
            var prior = Graphs[verb];
            return new(verb, 3, prior.Start, Array.AsReadOnly(prior.Nodes.Select(n => n.Id == "amount" ? n with { Yes = "funding" } : n)
                .Append(new DecisionNode("funding", "Payment is unassigned or assigned to this bill's purchase order?", "applied", "blocked")).ToArray()), prior.Outcomes);
        }
        if (verb == "PostVendorPayment" && version is null or 3)
        {
            var prior = Graphs[verb];
            return new(verb, 3, prior.Start, Array.AsReadOnly(prior.Nodes.Select(n => n.Id == "accounts"
                ? n with { Label = "Distinct active AP liability and Cash asset accounts?" } : n).ToArray()), prior.Outcomes);
        }
        if (verb == "AssignOrderPayment")
        {
            if (version is not (null or 1 or 2)) throw new ArgumentException("Unknown funding graph version.");
            return new(verb, version ?? 2, "permitted", Array.AsReadOnly(new DecisionNode[] {
                new("permitted", "Actor may assign this payment?", "state", "denied"),
                new("state", version == 1 ? "Order is draft or accepted?" : "Order is draft, pending approval or accepted?", "payment", "blocked"),
                new("payment", "Payment is posted for this vendor?", "available", "blocked"),
                new("available", "Entire payment is unassigned and not applied to another order?", "values", "blocked"),
                new("values", "Payment method is supplied?", "assigned", "blocked")
            }), Array.AsReadOnly(new DecisionOutcome[] { new("assigned", "Assign payment"), new("blocked", "Preconditions not met"), new("denied", "Permission denied") }));
        }
        if (verb is "ApprovePurchaseOrder" or "ReturnPurchaseOrder" or "WithdrawPurchaseOrder") return ReviewOperationGraph(verb, version);
        if (verb == "CancelPurchaseOrder" && version is null or 3)
        {
            var prior = Graphs[verb];
            return new(verb, 3, prior.Start, Array.AsReadOnly(prior.Nodes.Select(n => n.Id == "state"
                ? n with { Label = "Order is draft, pending approval, rejected or accepted?" } : n).ToArray()), prior.Outcomes);
        }
        if (verb == "SubmitPurchaseOrder" && version is null or 5) return PurchaseOrder.SubmissionGraph;
        if (verb == "SubmitPurchaseOrder" && version == 4) return PurchaseOrder.SupplierSubmissionGraph;
        if (verb == "SubmitPurchaseOrder" && version == 3) return PurchaseOrder.CreditSubmissionGraph;
        if (verb is "AddPurchaseOrderLine" or "ChangePurchaseOrderLine" && version is null or 3) return LineEditGraph(verb);
        if (verb == "ReceivePurchaseOrder" && version is null or 4)
        {
            var prior = OperationGraph(verb, 3);
            return new(verb, 4, prior.Start,
                Array.AsReadOnly(prior.Nodes.Select(n => n.Id switch
                {
                    "warehouses" => n with { Label = "All selected receiving bins and their warehouses are active?" },
                    "accounts" => n with { Yes = "schedule" },
                    _ => n
                }).Append(new DecisionNode("schedule", "Every bin belongs to the PO line's scheduled receiving warehouse?", "credit", "blocked")).ToArray()), prior.Outcomes);
        }
        if (verb == "ReceivePurchaseOrder" && version == 3)
        {
            var prior = Graphs[verb];
            return new(verb, 3, prior.Start,
                Array.AsReadOnly(prior.Nodes.Select(n => n.Id == "accounts" ? n with { Yes = "credit" } : n)
                    .Append(new DecisionNode("credit", "Current supplier credit permits release or this PREPAY PO is fully funded?", "received", "blocked")).ToArray()), prior.Outcomes);
        }
        if (verb == "SchedulePurchaseOrderLine")
        {
            if (version is not (null or 1)) throw new ArgumentException("Unknown schedule graph version.", nameof(version));
            return ScheduleGraph;
        }
        var definitions = version switch
        {
            null or 2 => Graphs,
            1 => LegacyGraphs,
            _ => throw new ArgumentException("Unknown purchasing graph version.", nameof(version))
        };
        return definitions.TryGetValue(verb, out var graph)
            ? graph : throw new ArgumentException("Unknown purchasing verb.", nameof(verb));
    }

    public static IReadOnlyList<ProcessOperation> Operations { get; } = Array.AsReadOnly(new[]
    {
        new ProcessOperation("SchedulePurchaseOrderLine", "Draft / Accepted PO", "Delivery schedule", "Set expected receipt date and warehouse"),
        new ProcessOperation("AssignOrderPayment", "Posted payment", "PO funding", "Assign on-account cash to one PO; no new GL entry"),
        new ProcessOperation("CreatePurchaseOrder", "Vendor", "Draft PO", "Capture intent"),
        new ProcessOperation("AddPurchaseOrderLine", "Draft PO", "Draft PO", "Add agreed quantity and cost"),
        new ProcessOperation("ChangePurchaseOrderLine", "Draft PO", "Draft PO", "Correct agreed quantity and cost"),
        new ProcessOperation("SubmitPurchaseOrder", "Draft PO", "Pending approval", "Validate and submit for explicit review"),
        new ProcessOperation("ApprovePurchaseOrder", "Pending approval", "Accepted PO", "Recheck policy and record approval"),
        new ProcessOperation("ReturnPurchaseOrder", "Pending approval", "Rejected PO", "Return for changes with a reason"),
        new ProcessOperation("WithdrawPurchaseOrder", "Pending approval", "Draft PO", "Withdraw submitted revision"),
        new ProcessOperation("SavePurchaseOrderDraft", "Draft PO", "Draft PO", "Atomically save header and lines"),
        new ProcessOperation("RevisePurchaseOrder", "Rejected PO", "Draft PO", "Allow corrections"),
        new ProcessOperation("CancelPurchaseOrder", "Unreceived PO", "Cancelled PO", "Withdraw commitment"),
        new ProcessOperation("ClosePurchaseOrder", "Fully received and billed PO", "Closed PO", "Finish processing; payment not required"),
        new ProcessOperation("ReceivePurchaseOrder", "Accepted PO", "Purchase receipt + Stock + GL", "Debit inventory / credit received-not-invoiced"),
        new ProcessOperation("PrepareExpenseBill", "Vendor and expense lines", "Draft vendor bill", "Capture expense coding; no PO, receipt or GL effect"),
        new ProcessOperation("PrepareVendorInvoice", "Received quantities", "Draft vendor invoice", "Reserve receipt quantities and retained value"),
        new ProcessOperation("CancelDraftVendorInvoice", "Draft vendor invoice", "Cancelled invoice", "Cancel draft; release any receipt reservations"),
        new ProcessOperation("PostVendorInvoice", "Draft vendor invoice", "Posted AP + GL", "Debit coded expenses or receipt accrual / credit AP"),
        new ProcessOperation("RecordVendorPayment", "Vendor", "Draft payment", "Record payment intent"),
        new ProcessOperation("PostVendorPayment", "Draft payment", "Posted payment + GL", "Debit AP / credit cash"),
        new ProcessOperation("ApplyVendorPayment", "Posted invoice and payment", "Application", "Allocate settlement; no GL effect")
    }.Select(o => o with { Graph = OperationGraph(o.Verb) }).ToArray());

    private static string Success(string verb) => verb switch
    {
        "AssignOrderPayment" => "assigned",
        "SchedulePurchaseOrderLine" => "scheduled",
        "CreatePurchaseOrder" => "created",
        "AddPurchaseOrderLine" or "ChangePurchaseOrderLine" => "edited",
        "RevisePurchaseOrder" => "revised",
        "CancelPurchaseOrder" or "CancelDraftVendorInvoice" => "cancelled",
        "ClosePurchaseOrder" => "closed",
        "ReceivePurchaseOrder" => "received",
        "PrepareVendorInvoice" or "PrepareExpenseBill" => "prepared",
        "PostVendorInvoice" or "PostVendorPayment" => "posted",
        "RecordVendorPayment" => "recorded",
        "ApplyVendorPayment" => "applied",
        _ => throw new ArgumentException("Unknown purchasing verb.", nameof(verb))
    };

    // Retain these definitions verbatim for historical rendering; newer operation-specific graphs are selected above.
    private static IReadOnlyDictionary<string, DecisionGraph> BuildGraphs(int version)
    {
        var definitions = new Dictionary<string, (string Id, string Label)[]>
        {
            ["CreatePurchaseOrder"] = [("vendor", "Vendor exists and is active?"), ("date", "Valid order date?")],
            ["AddPurchaseOrderLine"] = [("state", "Purchase order is draft?")],
            ["ChangePurchaseOrderLine"] = [("state", "Purchase order is draft?")],
            ["RevisePurchaseOrder"] = [("state", "Purchase order is rejected?")],
            ["CancelPurchaseOrder"] = [("state", "Purchase order can be cancelled?"), ("documents", "No purchase receipts or active invoices?")],
            ["ClosePurchaseOrder"] = [("state", "Purchase order is accepted?"), ("received", "All ordered quantities received?"), ("billed", "All receipt quantities invoiced and no draft invoice?")],
            ["ReceivePurchaseOrder"] = [("state", "Purchase order is accepted?"), ("quantity", "Valid selection within remaining quantities?"), ("warehouses", "All incoming warehouses are active?"), ("date", "Accounting date is on or after order date?"), ("value", "Receipt has a positive value within money precision?"), ("accounts", "Distinct active inventory, accrual, AP and cash accounts?")],
            ["PrepareVendorInvoice"] = [("state", "Purchase order is accepted?"), ("quantity", "Selection contains only unreserved received quantities?"), ("date", "Invoice and due dates are valid?"), ("number", "Vendor invoice number is available?"), ("value", "Selected receipt value produces a positive invoice total?")],
            ["CancelDraftVendorInvoice"] = [("state", "Vendor invoice is draft?")],
            ["PostVendorInvoice"] = [("state", "Vendor invoice is draft?"), ("value", "Complete invoice has a positive total?"), ("date", "Accounting date is on or after invoice and receipt dates?"), ("accounts", "Posting accounts are valid?")],
            ["RecordVendorPayment"] = [("vendor", "Vendor exists?"), ("values", "Valid payment date, positive money and reference?")],
            ["PostVendorPayment"] = [("state", "Payment is draft?"), ("date", "Accounting date is on or after payment date?"), ("accounts", "Posting accounts are valid?")],
            ["ApplyVendorPayment"] = [("documents", "Both documents are posted?"), ("vendor", "Documents have the same vendor?"), ("date", "Application is on or after both accounting dates?"), ("amount", "Positive amount within both remaining balances?")]
        };
        if (version == 2)
        {
            var matching = definitions["PrepareVendorInvoice"];
            definitions["PrepareVendorInvoice"] = [.. matching.Take(matching.Length - 1),
                ("rounding", "Split allocates positive value and retains value for remaining quantity? If not, consolidate the remaining quantity."), matching[^1]];
        }
        var graphs = definitions.ToDictionary(d => d.Key, d =>
        {
            var success = version == 1 ? "ready" : Success(d.Key);
            var nodes = d.Value.Select((n, i) => new DecisionNode(n.Id, n.Label,
                i + 1 == d.Value.Length ? success : d.Value[i + 1].Id, "blocked")).ToList();
            var outcomes = new List<DecisionOutcome> { new(success, version == 1 ? "Proceed" : success), new("blocked", "Preconditions not met") };
            if (version == 2)
            {
                nodes.Insert(0, new("permitted", "Actor may perform this operation?", d.Value[0].Id, "denied"));
                outcomes.Add(new("denied", "Permission denied; unchanged"));
            }
            return new DecisionGraph(d.Key, version, nodes[0].Id, nodes.AsReadOnly(), outcomes.AsReadOnly());
        });
        graphs.Add("SubmitPurchaseOrder", version == 1 ? PurchaseOrder.LegacySubmissionGraph : PurchaseOrder.PermissionSubmissionGraph);
        return graphs;
    }

    private static DecisionEvaluation Evaluate(string verb, params (string Id, bool Passed)[] facts) =>
        OperationGraph(verb).Evaluate(id => id == "permitted" || facts.Single(f => f.Id == id).Passed);

    private static DecisionEvaluation Ready(DecisionEvaluation evaluation)
    {
        var verb = evaluation.GraphId ?? throw new InvalidOperationException("Missing graph identity.");
        var allowed = verb == "SubmitPurchaseOrder"
            ? evaluation.Outcome == "submitted"
            : evaluation.Outcome == Success(verb);
        if (!allowed) throw new OperationBlockedException(verb, evaluation);
        return evaluation;
    }

    private async Task<DecisionEvaluation> EvaluateOrder(PurchasingSession s, PurchaseOrder order, string verb, CancellationToken ct)
    {
        if (verb is "SubmitPurchaseOrder" or "ApprovePurchaseOrder")
        {
            var approval = verb == "ApprovePurchaseOrder";
            var active = order.Status == (approval ? PurchaseOrderStatus.PendingApproval : PurchaseOrderStatus.Draft)
                && await s.Vendors.Vendors.AnyAsync(v => v.Id == order.VendorId && v.IsActive, ct);
            var credit = active && order.Lines.Count > 0 ? await Credit(s, order, ct) : null;
            var itemIds = order.Lines.Select(l => l.ItemId).Distinct().ToArray();
            var linked = await s.Purchasing.SupplierItems.CountAsync(l => l.VendorId == order.VendorId && itemIds.Contains(l.ItemId), ct);
            return order.EvaluateSubmission(active, true, credit?.CreditAllowed ?? true, linked == itemIds.Length, approval);
        }
        if (verb is "ReturnPurchaseOrder" or "WithdrawPurchaseOrder")
            return ReviewOperationGraph(verb).Evaluate(id => id == "permitted" || order.Status == PurchaseOrderStatus.PendingApproval);
        if (verb is "AddPurchaseOrderLine" or "ChangePurchaseOrderLine")
            throw new ArgumentException("Use the selection-aware line edit preview with an item or line and cost.");
        if (verb == "RevisePurchaseOrder") return Evaluate(verb, ("state", order.Status == PurchaseOrderStatus.Rejected));
        if (verb is not ("CancelPurchaseOrder" or "ClosePurchaseOrder")) throw new ArgumentException("Not a PO lifecycle verb.");
        var receipts = await s.Purchasing.Receipts.Where(r => r.PurchaseOrderId == order.Id).Include(r => r.Lines).ToListAsync(ct);
        var invoices = await s.Payables.Invoices.Where(i => i.PurchaseOrderId == order.Id && i.Status != DocumentStatus.Cancelled).Include(i => i.Lines).ToListAsync(ct);
        if (verb == "CancelPurchaseOrder") return Evaluate(verb,
            ("state", order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Rejected or PurchaseOrderStatus.Accepted or PurchaseOrderStatus.PendingApproval),
            ("documents", receipts.Count == 0 && invoices.Count == 0));
        return Evaluate(verb, ("state", order.Status == PurchaseOrderStatus.Accepted),
            ("received", order.Lines.Count > 0 && order.Lines.All(l => receipts.SelectMany(r => r.Lines).Where(r => r.PurchaseOrderLineId == l.Id).Sum(r => r.Quantity) == l.Quantity)),
            ("billed", invoices.All(i => i.Status == DocumentStatus.Posted) && receipts.SelectMany(r => r.Lines).All(r => invoices.SelectMany(i => i.Lines).Where(l => l.PurchaseReceiptLineId == r.Id).Sum(l => l.Quantity) == r.Quantity)));
    }
}
