using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace DERP.Llm;

public sealed record LlmTestResult(bool Success, string Message, long ElapsedMilliseconds);

/// <summary>One explicit, bounded, billable request. Never retries or exposes raw provider bodies.</summary>
public sealed class LlmHealthCheck(HttpClient client)
{
    public async Task<LlmTestResult> Test(string provider, string model, string baseUrl, string apiKey, CancellationToken ct = default)
    {
        if (!LlmOptions.Providers.Contains(provider) || string.IsNullOrWhiteSpace(model) || !LlmOptions.ValidModel(model)
            || string.IsNullOrWhiteSpace(baseUrl) || !LlmOptions.ValidBaseUrl(baseUrl) || string.IsNullOrWhiteSpace(apiKey)
            || apiKey.Length > 4096 || apiKey.Any(char.IsWhiteSpace) || apiKey.Any(char.IsControl))
            return new(false, "Save a model, HTTPS API base URL and API key before testing.", 0);
        var watch = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        // Responses supports newer OpenAI models; other connections use OpenAI-compatible chat completions.
        var responses = provider == "openai";
        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + (responses ? "/responses" : "/chat/completions"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = responses
            ? JsonContent.Create(new { model, input = "Reply with only OK.", max_output_tokens = 512, store = false })
            : JsonContent.Create(new { model, messages = new[] { new { role = "user", content = "Reply with only OK." } }, max_tokens = 512 });
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var explanation = (int)response.StatusCode switch
                {
                    401 or 403 => "Authentication or access denied. Check the key and model permissions.",
                    404 => "Model or API endpoint not found. Check the model ID and API base URL.",
                    429 => "Rate limit or quota exceeded. Check provider billing and retry later.",
                    _ => "Provider rejected the request. Check model/API compatibility and provider availability."
                };
                return new(false, $"HTTP {(int)response.StatusCode}: {explanation}", watch.ElapsedMilliseconds);
            }
            await response.Content.LoadIntoBufferAsync(256 * 1024, timeout.Token);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            var root = json.RootElement;
            var hasText = responses
                ? root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array
                    && output.EnumerateArray().Any(item => item.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array
                        && content.EnumerateArray().Any(part => part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(text.GetString())))
                : root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array
                    && choices.EnumerateArray().Any(choice => choice.TryGetProperty("message", out var message)
                        && message.TryGetProperty("content", out var text) && text.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(text.GetString()));
            return new(hasText, hasText ? "Connection succeeded — model returned text. This request may incur token charges."
                : "Provider responded but returned no text within the test's 512-token budget. Check model compatibility; reasoning models may need more tokens.", watch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { return new(false, "Test timed out after 30 seconds. The provider may still charge for the request.", watch.ElapsedMilliseconds); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or ArgumentException)
        { return new(false, "Connection failed, destination was blocked, or the provider returned an invalid/oversized response. Check the public HTTPS endpoint and model.", watch.ElapsedMilliseconds); }
    }
}
