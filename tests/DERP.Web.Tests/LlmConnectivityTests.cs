using System.Net;
using System.Text.Json;
using DERP.Llm;

namespace DERP.Web.Tests;

public sealed class LlmConnectivityTests
{
    [Test]
    public void Catalog_uses_endpoint_specific_IDs_and_ignores_nontext_models()
    {
        var catalog = LlmModelCatalog.Parse(LlmHttpTestHandler.CatalogJson);
        Assert.That(catalog.ModelsFor("kimi", "https://api.moonshot.ai/v1/").Single().Id, Is.EqualTo("kimi-k3"));
        Assert.That(catalog.ModelsFor("jev", "https://router.example/v1").Single().Id, Is.EqualTo("moonshotai/kimi-k3"));
        Assert.That(catalog.ModelsFor("jev", "https://unknown.example/v1"), Is.Empty);
        Assert.That(catalog.ModelsFor("openai", "https://api.openai.com/v1").Single().Id, Is.EqualTo("gpt-test"));
        Assert.That(LlmModelCatalog.Parse("""{"p":{"api":"https://embed.example/v1","models":{"embed":{"id":"embed","name":"Embed","modalities":{"output":["embedding"]}}}}}""").ModelsFor("jev", "https://embed.example/v1"), Is.Empty);
    }

    [Test]
    public async Task Catalog_downloader_has_no_process_cache_or_credentials_and_reports_failure()
    {
        var handler = new LlmHttpTestHandler();
        using var client = new HttpClient(handler);
        var catalog = new LlmModelCatalog(client, TimeProvider.System);
        Assert.That(LlmModelCatalog.Parse(await catalog.Download()).Providers, Has.Count.EqualTo(3));
        await catalog.Download();
        Assert.That(handler.Calls, Is.EqualTo(2));
        Assert.That(handler.Key, Is.Null);
        handler.Status = HttpStatusCode.ServiceUnavailable;
        Assert.ThrowsAsync<HttpRequestException>(() => catalog.Download());
    }

    [TestCase("openai", "/v1/responses")]
    [TestCase("kimi", "/v1/chat/completions")]
    [TestCase("jev", "/v1/chat/completions")]
    public async Task Health_check_makes_one_bounded_request_and_hides_model_output(string provider, string path)
    {
        var handler = new LlmHttpTestHandler();
        using var client = new HttpClient(handler);
        var result = await new LlmHealthCheck(client).Test(provider, "correct-model-id", "https://provider.example/v1/", "sk-private");
        Assert.That(result.Success, Is.True);
        Assert.That(handler.Calls, Is.EqualTo(1));
        Assert.That(handler.Uri!.AbsolutePath, Is.EqualTo(path));
        Assert.That(handler.Key, Is.EqualTo("sk-private"));
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.That(body.RootElement.GetProperty("model").GetString(), Is.EqualTo("correct-model-id"));
        Assert.That(body.RootElement.GetProperty(provider == "openai" ? "max_output_tokens" : "max_tokens").GetInt32(), Is.EqualTo(512));
        Assert.That(JsonSerializer.Serialize(result), Does.Not.Contain("sk-private"));
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.TooManyRequests)]
    [TestCase(HttpStatusCode.Redirect)]
    public async Task Provider_errors_are_sanitized_and_never_retried(HttpStatusCode status)
    {
        var handler = new LlmHttpTestHandler { Status = status, Response = "sk-private and internal diagnostic text" };
        using var client = new HttpClient(handler);
        var result = await new LlmHealthCheck(client).Test("kimi", "model", "https://provider.example/v1", "sk-private");
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain(((int)status).ToString()).And.Not.Contain("sk-private").And.Not.Contain("internal diagnostic"));
        Assert.That(handler.Calls, Is.EqualTo(1));
    }

    [TestCase("{}")]
    [TestCase("not JSON")]
    [TestCase("{\"choices\":[1]}")]
    public async Task Unexpected_response_is_failure_not_false_readiness(string json)
    {
        using var client = new HttpClient(new LlmHttpTestHandler { Response = json });
        Assert.That((await new LlmHealthCheck(client).Test("kimi", "model", "https://provider.example/v1", "sk-key")).Success, Is.False);
    }

    [Test]
    public async Task Missing_configuration_does_not_make_a_request()
    {
        var handler = new LlmHttpTestHandler();
        using var client = new HttpClient(handler);
        Assert.That((await new LlmHealthCheck(client).Test("kimi", "", "https://provider.example/v1", "sk-key")).Success, Is.False);
        Assert.That(handler.Calls, Is.Zero);
    }

    [TestCase("127.0.0.1", false)]
    [TestCase("10.1.2.3", false)]
    [TestCase("172.16.1.1", false)]
    [TestCase("192.168.0.1", false)]
    [TestCase("169.254.169.254", false)]
    [TestCase("100.100.100.200", false)]
    [TestCase("::1", false)]
    [TestCase("::ffff:127.0.0.1", false)]
    [TestCase("fc00::1", false)]
    [TestCase("fe80::1", false)]
    [TestCase("2001:db8::1", false)]
    [TestCase("2002:7f00:1::", false)]
    [TestCase("8.8.8.8", true)]
    [TestCase("2606:4700:4700::1111", true)]
    public void Test_transport_rejects_nonpublic_destinations(string address, bool allowed) =>
        Assert.That(LlmHttpTransport.IsPublicAddress(IPAddress.Parse(address)), Is.EqualTo(allowed));

    [Test]
    public void Test_transport_disables_redirects_cookies_and_proxies()
    {
        using var handler = LlmHttpTransport.CreateHandler();
        Assert.That(handler.AllowAutoRedirect || handler.UseProxy || handler.UseCookies, Is.False);
        Assert.That(handler.ConnectCallback, Is.Not.Null);
    }
}
