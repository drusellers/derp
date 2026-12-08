namespace DERP.Processes;

// Orientation is presentation metadata, never document status or permission to execute an action.
public sealed record ProcessLane(string Id, string Label, string? Role = null);
public sealed record ProcessStage(string Id, string Label, string Lane, int Column, bool IsBranch = false);
public sealed record ProcessEdge(string From, string To, string? Explanation = null);
public sealed record ProcessStep(string Key, string Title, string Stage, string Lesson,
    string? DestinationId, string? Operation = null, bool Optional = false, bool Repeatable = false,
    string? ExpectedEffect = null, string? UnavailableReason = null);
public sealed record ProcessDefinition(string Id, string Label, IReadOnlyList<ProcessLane> Lanes,
    IReadOnlyList<ProcessStage> Stages, IReadOnlyList<ProcessEdge> Edges,
    int Version = 1, string Description = "", IReadOnlyList<string>? Objectives = null,
    IReadOnlyList<ProcessStep>? Steps = null,
    string OrientationNote = "A process map, not a completion checklist or approval. Roles show typical ownership, not permissions.");

public sealed record ProcessSubject(string Type, Guid Id);
public enum StepReadiness { Available, Blocked, NotApplicable, Unavailable }
public enum StepCompletion { NotStarted, Partial, Completed }

// Readiness and completion are independent: a partially completed repeated activity can remain available.
public sealed record StepEvaluation(string StepKey, StepReadiness Readiness, StepCompletion Completion,
    IReadOnlyList<string> Blockers, decimal? CompletedQuantity = null, decimal? TotalQuantity = null);
public sealed record ProcessEvaluation(string ProcessKey, int DefinitionVersion, ProcessSubject Subject,
    IReadOnlyList<StepEvaluation> Steps, string? RecommendedStep = null);
public enum LearningMode { Guided, Assisted, Independent }
public sealed record ProcessPresentation(bool Enabled = false, LearningMode Mode = LearningMode.Assisted)
{
    public bool Visible => Enabled && Mode != LearningMode.Independent;
}

/// <summary>Resolve authorized facts once; evaluate learning progress without executing commands or duplicating business state.</summary>
public interface IGuidedProcess<TContext>
{
    ProcessDefinition Definition { get; }
    Task<TContext> ResolveContext(ProcessSubject subject, CancellationToken ct);
    Task<IReadOnlyList<StepEvaluation>> Evaluate(TContext context, CancellationToken ct);
}
