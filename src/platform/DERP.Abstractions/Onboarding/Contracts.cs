using System.Text.Json;

namespace DERP.Abstractions.Onboarding;

public sealed record StartOnboarding(Guid CommandId, Guid OnboardingId);
public sealed record OnboardingCommand(Guid CommandId, Guid ExpectedVersion, string Reason);
public sealed record RecordOnboardingEntry(Guid CommandId, Guid ExpectedVersion, string ModuleId,
    Guid? ItemId, OnboardingEntryType EntryType, JsonElement Content, OnboardingStage Stage = OnboardingStage.Discovery,
    Guid? SupersedesEntryId = null, string? SourceModuleId = null);
public sealed record PromoteDiscovery(Guid CommandId, Guid ExpectedVersion, Guid EntryId, string ModuleId,
    string SectionId, string Title, OnboardingItemKind Kind, bool Required, string Reason);
public sealed record ChangeOnboardingItem(Guid CommandId, Guid ExpectedVersion, string Reason,
    OnboardingItemStatus? Status = null, string? AssignedTo = null, bool ChangeAssignee = false);
public sealed record LinkOnboardingReference(Guid CommandId, Guid ExpectedVersion, string Reason, OnboardingReference Reference);
public sealed record RegisterOnboardingAttachment(Guid CommandId, Guid ExpectedVersion, Guid EntryId, OnboardingFile File);
public sealed record OnboardingResult(Guid CommandId, Guid OnboardingId, Guid Version, Guid? CreatedId,
    OnboardingStatus Status, DecisionEvaluation Evaluation);
public sealed record OnboardingSummary(Guid Id, Guid CompanyId, OnboardingStatus Status, Guid Version, DateTimeOffset CreatedAt);
public sealed record OnboardingItemView(Guid Id, string ModuleId, string SectionId, OnboardingItemDefinition Definition,
    OnboardingItemStatus Status, string? AssignedTo, OnboardingReference? ConfigurationReference, Guid? SourceEntryId,
    DateTimeOffset? CompletedAt, IReadOnlyList<Guid> Dependencies, OnboardingStage? Stage, Guid Version);
public sealed record OnboardingEntryView(Guid Id, Guid? ItemId, string ModuleId, OnboardingEntryType EntryType,
    JsonElement Content, string AuthorId, DateTimeOffset CreatedAt, long Sequence,
    OnboardingStage Stage, Guid? SupersedesEntryId, string? SourceModuleId);
public sealed record OnboardingAttachmentView(Guid Id, Guid EntryId, OnboardingFile File);
public sealed record OnboardingDetail(OnboardingSummary Onboarding, IReadOnlyList<OnboardingModuleSection> Sections,
    string DefinitionHash, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt);
public sealed record OnboardingProgress(string? ModuleId, int Required, int RequiredCompleted, int Optional,
    int OptionalCompleted, int Skipped, int Blocked)
{
    public bool CanComplete => Required == RequiredCompleted;
}
public sealed record OnboardingPage<T>(IReadOnlyList<T> Rows, int Limit, int Offset);

/// <summary>Company-scoped onboarding commands; operational configuration remains with its owner.</summary>
public interface IOnboardingService
{
    Task<IReadOnlyList<OnboardingModuleSection>> Definitions(Guid companyId, CancellationToken ct = default);
    Task<OnboardingResult> Start(Guid companyId, StartOnboarding request, CancellationToken ct = default);
    Task<OnboardingPage<OnboardingSummary>> List(Guid companyId, int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<OnboardingDetail> Detail(Guid companyId, Guid id, CancellationToken ct = default);
    Task<OnboardingItemView> ItemDetail(Guid companyId, Guid id, Guid itemId, CancellationToken ct = default);
    Task<OnboardingPage<OnboardingItemView>> Items(Guid companyId, Guid id, int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<OnboardingPage<OnboardingEntryView>> History(Guid companyId, Guid id, Guid? itemId = null, int limit = 50, int offset = 0, CancellationToken ct = default);
    Task<IReadOnlyList<OnboardingAttachmentView>> Attachments(Guid companyId, Guid id, Guid entryId, CancellationToken ct = default);
    Task<OnboardingProgress> Progress(Guid companyId, Guid id, string? moduleId = null, CancellationToken ct = default);
    Task<OnboardingResult> Record(Guid companyId, Guid id, RecordOnboardingEntry request, CancellationToken ct = default);
    Task<OnboardingResult> Promote(Guid companyId, Guid id, PromoteDiscovery request, CancellationToken ct = default);
    Task<OnboardingResult> ChangeItem(Guid companyId, Guid id, Guid itemId, ChangeOnboardingItem request, CancellationToken ct = default);
    Task<OnboardingResult> Link(Guid companyId, Guid id, Guid itemId, LinkOnboardingReference request, CancellationToken ct = default);
    Task<OnboardingResult> Verify(Guid companyId, Guid id, Guid itemId, OnboardingCommand request, CancellationToken ct = default);
    Task<OnboardingResult> Complete(Guid companyId, Guid id, OnboardingCommand request, CancellationToken ct = default);
    Task<OnboardingResult> Cancel(Guid companyId, Guid id, OnboardingCommand request, CancellationToken ct = default);
    Task<OnboardingResult> RegisterAttachment(Guid companyId, Guid id, RegisterOnboardingAttachment request, CancellationToken ct = default);
    Task<OperationPreview> Preview(Guid companyId, Guid id, string operation, Guid? itemId = null, CancellationToken ct = default);
}
