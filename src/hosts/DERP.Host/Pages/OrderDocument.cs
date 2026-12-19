using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;

namespace DERP.Web.Pages;

// Presentation contracts only. Sales and Purchasing retain their own models and command boundaries.
public sealed record OrderDocument(Guid Id, string Number, string Partner, string PartnerPage, Guid PartnerId,
    DateOnly Date, string Status, decimal Total, string ProcessPage, string DocumentPage,
    IReadOnlyList<OrderDocumentLine> Lines, IReadOnlyList<OrderDocumentHistory> History,
    IReadOnlyList<OperationPreview> Checks, Guid Version, Guid? SubmissionId,
    string? SubmittedBy, DateTimeOffset? SubmittedAt, string? CustomerReference = null, OrderReviewInput? Attempt = null, IReadOnlyList<OrderDocumentLink>? Related = null, IReadOnlyList<string>? CommercialDetails = null)
{
    public SalesOrderDeliveryPanel? Delivery { get; init; }
    public SalesOrderLineInput Line { get; init; } = new() { Quantity = 1 };
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> LineItems { get; init; } = [];
    public bool AddingLine { get; init; }
    public string LifecycleLabel => Status == "PendingApproval" ? "Pending approval"
        : Status == "Rejected" && History.LastOrDefault(h => h.Outcome is "returned" or "rejected")?.Outcome == "returned"
            ? "Returned for changes" : Status;
    public Guid CommandIdFor(string action) => Attempt?.Action == action ? Attempt.CommandId : Guid.NewGuid();
    public Guid CommandVersionFor(string action) => Attempt?.Action == action ? Attempt.ExpectedVersion : Version;
}
public sealed record OrderReviewPanel(Guid Id, Guid Version, Guid SubmissionId, string DocumentPage,
    string? SubmittedBy, DateTimeOffset? SubmittedAt, IReadOnlyList<OperationPreview> Checks, bool ProcessView = false, OrderReviewInput? Attempt = null);
public sealed record OrderDocumentLink(string Page, Guid Id, string Label);
public sealed record OrderDocumentLine(int Number, string Item, Guid ItemId, decimal Quantity, decimal Price)
{
    public DERP.Planning.DraftLinePromise? Promise { get; init; }
}
public sealed record OrderDocumentHistory(string Operation, string Outcome, string Actor, DateTimeOffset At, string? Reason);
public sealed class OrderEditorInput
{
    public Guid CommandId { get; set; }
    public Guid ExpectedVersion { get; set; }
    [Required] public DateOnly? Date { get; set; }
    [StringLength(50)] public string? CustomerReference { get; set; }
    public List<OrderEditorLine> Lines { get; set; } = [];
}
public sealed class OrderEditorLine
{
    public Guid? Id { get; set; }
    [Required, StringLength(50)] public string ItemNumber { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public decimal Price { get; set; }
}
public sealed class SalesOrderLineInput
{
    public Guid CommandId { get; set; }
    [Required] public Guid? ItemId { get; set; }
    [Required] public decimal? Quantity { get; set; }
    public decimal? Price { get; set; }
}
public sealed class OrderReviewInput
{
    public Guid CommandId { get; set; }
    public Guid ExpectedVersion { get; set; }
    public Guid SubmissionId { get; set; }
    [Required] public string Action { get; set; } = "";
    [StringLength(1000)] public string? Reason { get; set; }
}
public sealed class OrderRegisterRow
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public string Partner { get; set; } = "";
    public Guid PartnerId { get; set; }
    public DateOnly Date { get; set; }
    public int Status { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
}
