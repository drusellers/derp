using DERP.Abstractions.Onboarding;
using DERP.Data;

namespace DERP.Onboarding;

public sealed class CompanyOnboarding : Entity<Guid>
{
    public Guid CompanyId { get; internal set; }
    public OnboardingStatus Status { get; internal set; }
    public DateTimeOffset? StartedAt { get; internal set; }
    public DateTimeOffset? CompletedAt { get; internal set; }
    public string DefinitionSnapshot { get; internal set; } = "[]";
    public string DefinitionHash { get; internal set; } = "";
}

public sealed class OnboardingItem : Entity<Guid>
{
    public Guid CompanyId { get; internal set; }
    public Guid OnboardingId { get; internal set; }
    public string DefinitionId { get; internal set; } = "";
    public int DefinitionVersion { get; internal set; }
    public string ModuleId { get; internal set; } = "";
    public string SectionId { get; internal set; } = "";
    public string Title { get; internal set; } = "";
    public string? Description { get; internal set; }
    public OnboardingItemKind Kind { get; internal set; }
    public bool Required { get; internal set; }
    public int Order { get; internal set; }
    public string DefinitionSnapshot { get; internal set; } = "{}";
    public string DefinitionHash { get; internal set; } = "";
    public OnboardingItemStatus Status { get; internal set; }
    public string? AssignedTo { get; internal set; }
    public string? ConfigurationReference { get; internal set; }
    public DateTimeOffset? CompletedAt { get; internal set; }
    public Guid? SourceEntryId { get; internal set; }
    public OnboardingStage? Stage { get; internal set; }
}

public sealed class OnboardingEntry : Entity<Guid>
{
    public Guid CompanyId { get; internal set; }
    public Guid OnboardingId { get; internal set; }
    public Guid? ItemId { get; internal set; }
    public string ModuleId { get; internal set; } = "";
    public string? SourceModuleId { get; internal set; }
    public OnboardingEntryType EntryType { get; internal set; }
    public OnboardingStage Stage { get; internal set; }
    public string Content { get; internal set; } = "{}";
    public string AuthorId { get; internal set; } = "";
    public long Sequence { get; internal set; }
    public Guid? SupersedesEntryId { get; internal set; }
}
public sealed class OnboardingAttachment : Entity<Guid>
{
    public Guid CompanyId { get; internal set; }
    public Guid OnboardingId { get; internal set; }
    public Guid EntryId { get; internal set; }
    public string ObjectKey { get; internal set; } = "";
    public string Filename { get; internal set; } = "";
    public string ContentType { get; internal set; } = "";
    public long? Size { get; internal set; }
    public string? Checksum { get; internal set; }
}
public sealed class OnboardingItemDependency
{
    public Guid CompanyId { get; internal set; }
    public Guid OnboardingId { get; internal set; }
    public Guid ItemId { get; internal set; }
    public Guid DependsOnItemId { get; internal set; }
}
public sealed class OnboardingOperation : Entity<Guid>
{
    public Guid CompanyId { get; internal set; }
    public Guid OnboardingId { get; internal set; }
    public string Operation { get; internal set; } = "";
    public string RequestHash { get; internal set; } = "";
    public string ActorId { get; internal set; } = "";
    public string Result { get; internal set; } = "{}";
    public string Evidence { get; internal set; } = "{}";
}
public sealed class LocalCompanyBinding
{
    public int Id { get; internal set; } = 1;
    public Guid CompanyId { get; internal set; }
}
