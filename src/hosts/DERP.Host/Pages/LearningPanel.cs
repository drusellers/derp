namespace DERP.Web.Pages;

/// <summary>Read-only learning content with a shared browser visibility preference.</summary>
public sealed record LearningPanel(string Id, string Title, string ContentPartial)
{
    public const string CookieName = "derp.learning";
}
