namespace DERP.Web.Pages;

// Presentation only: these stages neither approve nor execute a business operation.
public enum AccountingPhase { Prepare, ReviewPost }

public sealed record AccountingStage(AccountingPhase Phase, string Document)
{
    public int Number => Phase == AccountingPhase.Prepare ? 1 : 2;
    public string Explanation => Phase == AccountingPhase.Prepare
        ? $"Save the {Document} as a draft for review. This does not post accounting. Next, review and post this same document."
        : $"The {Document} draft is saved, but not posted. Review the party, amounts and accounting date before posting its accounting effect.";
}
