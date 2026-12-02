using DERP.Abstractions.Onboarding;
using DERP.Web.Pages.Onboarding;

namespace DERP.Web.Tests;

public sealed class OnboardingPresentationTests
{
    [TestCase(OnboardingItemStatus.NotStarted, "Not started")]
    [TestCase(OnboardingItemStatus.InProgress, "In progress")]
    [TestCase(OnboardingItemStatus.NeedsReview, "Needs review")]
    [TestCase(OnboardingItemStatus.Completed, "Verified")]
    [TestCase(OnboardingItemStatus.Skipped, "Skipped")]
    public void Item_status_labels_explain_verification_without_exposing_enum_names(OnboardingItemStatus status, string expected) =>
        Assert.That(OnboardingPresentation.Label(status), Is.EqualTo(expected));

    [TestCase(OnboardingStatus.NotStarted, "Not started")]
    [TestCase(OnboardingStatus.InProgress, "In progress")]
    [TestCase(OnboardingStatus.Completed, "Completed")]
    [TestCase(OnboardingStatus.Cancelled, "Cancelled")]
    public void Root_status_retains_its_distinct_completion_meaning(OnboardingStatus status, string expected) =>
        Assert.That(OnboardingPresentation.Label(status), Is.EqualTo(expected));

    [Test]
    public void History_labels_use_readable_words() =>
        Assert.That(OnboardingPresentation.Label(OnboardingEntryType.StatusChange), Is.EqualTo("Status change"));
}
