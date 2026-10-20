namespace DERP.Abstractions;

/// <summary>Business rejection with the same decision trace used to render the operation graph.</summary>
public sealed class OperationBlockedException(string operation, DecisionEvaluation evaluation)
    : InvalidOperationException($"{operation} blocked: {evaluation.Steps.FirstOrDefault(s => s.State == DecisionState.Failed)?.Explanation}")
{
    public string Operation { get; } = operation;
    public DecisionEvaluation Evaluation { get; } = evaluation;
}

