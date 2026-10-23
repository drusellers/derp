using DERP.Llm;

namespace DERP.Web.Tests;

public sealed class LlmOptionsTests
{
    [TestCase("https://api.example/v1", true)]
    [TestCase("", true)]
    [TestCase("http://api.example/v1", false)]
    [TestCase("https://user:secret@api.example/v1", false)]
    [TestCase("https://api.example/v1?key=secret", false)]
    [TestCase("https://api.example/v1#fragment", false)]
    [TestCase("https://api.example/white space", false)]
    [TestCase("https://api.example/\n", false)]
    [TestCase("/v1", false)]
    [TestCase("javascript:alert(1)", false)]
    [TestCase(null, false)]
    public void Base_URLs_are_bounded_HTTPS_API_roots(string? value, bool valid) =>
        Assert.That(LlmOptions.ValidBaseUrl(value), Is.EqualTo(valid));

    [TestCase("none", true)]
    [TestCase("openai", true)]
    [TestCase("kimi", true)]
    [TestCase("jev", true)]
    [TestCase("invented", false)]
    [TestCase(null, false)]
    public void Default_provider_is_an_exact_owner_whitelist(string? value, bool valid) =>
        Assert.That(LlmOptions.ValidProvider(value), Is.EqualTo(valid));

    [Test]
    public void Unknown_targets_and_unbounded_values_are_rejected_without_echoing_secrets()
    {
        Assert.Throws<ArgumentException>(() => LlmOptions.Key("invented", "ApiKey"));
        Assert.Throws<ArgumentException>(() => LlmOptions.Key("openai", "Arbitrary"));
        Assert.That(LlmOptions.ValidModel(new string('m', 201)), Is.False);
        Assert.That(LlmOptions.ValidModel("model\nname"), Is.False);
        Assert.That(LlmOptions.ValidBaseUrl("https://example/" + new string('x', 2048)), Is.False);
        var providers = LlmOptions.Providers.Select(p => new LlmProviderEdit { Provider = p }).ToList();
        foreach (var secret in new[] { "key with spaces", "sk-\nprivate", new string('s', 4097) })
        {
            providers[0].ApiKey = secret;
            var ex = Assert.Throws<ArgumentException>(() => LlmOptions.Validate("none", providers));
            Assert.That(ex!.Message, Does.Not.Contain(secret));
            Assert.That(providers[0].ToString(), Does.Not.Contain(secret));
        }
    }
}
