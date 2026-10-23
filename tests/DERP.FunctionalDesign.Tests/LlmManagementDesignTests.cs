using DERP.FunctionalDesign;

namespace DERP.FunctionalDesign.Tests;

public sealed class LlmManagementDesignTests
{
    [Test]
    public void V3_is_decision_only_and_historical_versions_retain_legacy_targets()
    {
        var definition = DesignCatalog.Get("llm-configuration", 3);
        Assert.That(definition.Questions.Select(q => q.Id), Is.EqualTo(new[] { "orchestration-intent", "approval-ownership", "custom-metadata-policy", "default-profile-intent" }));
        Assert.That(DesignBindings.ConfigurationKeysFor(definition), Is.Empty);
        Assert.That(definition.Questions.All(q => q.Binding is "llm-policy-decision" or "review-note"), Is.True);
        Assert.That(definition.Markdown, Does.Contain("/llm/profiles").And.Contain("supported executable targets: none"));
        Assert.That(DesignBindings.ConfigurationKeysFor(DesignCatalog.Get("llm-configuration", 1)), Is.EqualTo(new[] { "Llm:DefaultProvider" }));
        Assert.That(DesignBindings.ConfigurationKeysFor(DesignCatalog.Get("llm-configuration", 2)), Is.EqualTo(new[] { "Llm:DefaultProvider" }));
    }
}
