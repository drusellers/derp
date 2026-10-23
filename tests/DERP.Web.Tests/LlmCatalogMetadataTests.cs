using DERP.Llm;
using System.Text.Json;

namespace DERP.Web.Tests;

public sealed class LlmCatalogMetadataTests
{
    public const string Catalog = """
        {"openai":{"name":"OpenAI","models":{"model/test":{"id":"model/test","name":"Test",
          "modalities":{"output":["text"]},"reasoning":true,"tool_call":false,
          "reasoning_options":[{"type":"effort","values":["low","high"]}],
          "cost":{"input":0,"output":0.01234567,"cache_read":0.001,"tiers":[{"input":2,"tier":{"size":32000,"type":"context"}}]},
          "limit":{"context":100000,"output":2048},"future_field":{"retain":true}}}}}
        """;

    [Test]
    public void Metadata_preserves_provider_IDs_prices_unknowns_tiers_and_efforts()
    {
        var model = LlmModelCatalog.Parse(Catalog).Providers.Single().Models.Single();
        Assert.That(model.Id, Is.EqualTo("model/test"));
        var facts = ModelFacts.Parse(model.Metadata);
        Assert.Multiple(() =>
        {
            Assert.That(facts.InputPrice, Is.Zero);
            Assert.That(facts.OutputPrice, Is.EqualTo(0.01234567m));
            Assert.That(facts.CacheWritePrice, Is.Null);
            Assert.That(facts.ToolCall, Is.False);
            Assert.That(facts.StructuredOutput, Is.Null);
            Assert.That(facts.NonFlatPricing, Is.True);
            Assert.That(facts.Efforts, Is.EqualTo(new[] { "low", "high" }));
            Assert.That(facts.ContextLimit, Is.EqualTo(100000));
            Assert.That(model.Metadata, Does.Contain("future_field"));
        });
    }

    [TestCase("{}")]
    [TestCase("[]")]
    [TestCase("{\"p\":{\"models\":{}}}")]
    public void Empty_or_invalid_catalog_is_not_published(string json) => Assert.Throws<JsonException>(() => LlmModelCatalog.Parse(json));

    [Test]
    public void Reasoning_flag_does_not_invent_supported_efforts() =>
        Assert.That(ModelFacts.Parse("""{"reasoning":true}""").Efforts, Is.Null);
}
