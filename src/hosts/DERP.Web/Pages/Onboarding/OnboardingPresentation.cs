using DERP.Abstractions.Onboarding;

namespace DERP.Web.Pages.Onboarding;

public static class OnboardingPresentation
{
    public static string Label(Enum value) => value switch
    {
        OnboardingStatus.NotStarted or OnboardingItemStatus.NotStarted => "Not started",
        OnboardingStatus.InProgress or OnboardingItemStatus.InProgress => "In progress",
        OnboardingItemStatus.NeedsReview => "Needs review",
        OnboardingItemStatus.Completed => "Verified",
        OnboardingEntryType.StatusChange => "Status change",
        _ => value.ToString()
    };

    public static string StatusIcon(Enum value) => value switch
    {
        OnboardingStatus.InProgress or OnboardingItemStatus.InProgress => "M12 8v4l3 3",
        OnboardingItemStatus.NeedsReview => "M12 8v4M12 16h.01",
        OnboardingStatus.Completed or OnboardingItemStatus.Completed => "m8 12 3 3 5-6",
        OnboardingStatus.Cancelled => "m9 9 6 6m0-6-6 6",
        OnboardingItemStatus.Skipped => "M8 12h8",
        _ => ""
    };
}
