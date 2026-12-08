using DERP.Abstractions;

namespace DERP.Web.Pages;

/// <summary>Typed shell input. The enum determines title, copy, owner color/icon and submit vocabulary.</summary>
public sealed record ActionPanelModel(string Id, ActionKind Kind, string? Context = null)
{
    public AccountingStage? AccountingStage { get; init; }
    public FinanceActionDefinition Definition => FinanceActionRegistry.Get(Kind);
    public string HeadingId => Id + "-title";
}
