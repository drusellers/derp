namespace DERP.Abstractions.Onboarding;

public enum OnboardingStatus { NotStarted, InProgress, Completed, Cancelled }
public enum OnboardingItemKind { Question, Task, Decision }
public enum OnboardingItemStatus { NotStarted, InProgress, NeedsReview, Completed, Skipped }
public enum OnboardingEntryType { Note, Answer, Decision, StatusChange }
public enum OnboardingStage { Discovery, Requirement, Decision, Configuration, Verification }
public enum OnboardingAnswerKind { Text, Boolean, Number, SingleChoice, MultipleChoice }

public interface IOnboardingContributor
{
    string ModuleId { get; }
    IEnumerable<OnboardingSectionDefinition> GetSections();
}

public sealed record OnboardingSectionDefinition
{
    public required string Id { get; init; }
    public int Version { get; init; } = 1;
    public required string Title { get; init; }
    public int Order { get; init; }
    public IReadOnlyList<OnboardingItemDefinition> Items { get; init; } = [];
}

public sealed record OnboardingItemDefinition
{
    public required string Id { get; init; }
    public int Version { get; init; } = 1;
    public required string Title { get; init; }
    public string? Description { get; init; }
    public OnboardingItemKind Kind { get; init; }
    public bool Required { get; init; }
    public int Order { get; init; }
    public OnboardingAnswerKind? AnswerKind { get; init; }
    public IReadOnlyList<string> Options { get; init; } = [];
    public IReadOnlyList<string> Dependencies { get; init; } = [];
    public bool RequiresReference { get; init; }
    public IReadOnlyList<OnboardingReferenceType> AllowedReferences { get; init; } = [];
}
public sealed record OnboardingModuleSection(string ModuleId, OnboardingSectionDefinition Section);
