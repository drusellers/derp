using System.Net;

namespace DERP.Web.Tests;

internal sealed class LlmHttpTestHandler : HttpMessageHandler
{
    internal const string CatalogJson = """
        {
          "openai":{"models":{"gpt-test":{"id":"gpt-test","name":"GPT Test","modalities":{"output":["text"]}}}},
          "moonshotai":{"api":"https://api.moonshot.ai/v1","models":{"kimi-k3":{"id":"kimi-k3","name":"Kimi K3","modalities":{"output":["text"]}}}},
          "router":{"api":"https://router.example/v1","models":{"moonshotai/kimi-k3":{"id":"moonshotai/kimi-k3","name":"Kimi on router","modalities":{"output":["text"]}}}}
        }
        """;
    internal string? CatalogJsonOverride { get; set; }
    internal int Calls { get; private set; }
    internal string? Body { get; private set; }
    internal Uri? Uri { get; private set; }
    internal string? Key { get; private set; }
    internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    internal string Response { get; set; } = """{"choices":[{"message":{"content":"OK"}}],"output":[{"content":[{"text":"OK"}]}]}""";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        Uri = request.RequestUri;
        Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Key = request.Headers.Authorization?.Parameter;
        return new(Status) { Content = new StringContent(request.RequestUri?.Host == "models.dev" ? CatalogJsonOverride ?? CatalogJson : Response) };
    }
}
