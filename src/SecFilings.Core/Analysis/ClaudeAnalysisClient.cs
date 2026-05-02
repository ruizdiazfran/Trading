using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SecFilings.Core.Configuration;

namespace SecFilings.Core.Analysis;

public sealed class ClaudeAnalysisClient : IDisposable
{
    private const string ApiUrl = "https://api.anthropic.com/v1/messages";
    private const string AnthropicVersion = "2023-06-01";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;
    private readonly AnthropicOptions _options;

    public ClaudeAnalysisClient(AnthropicOptions options, HttpClient? http = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new ArgumentException("Anthropic ApiKey no configurada.", nameof(options));

        _http = http ?? new HttpClient();
        _http.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", _options.ApiKey);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.TryAddWithoutValidation("anthropic-version", AnthropicVersion);
    }

    public async Task<string> AnalyzeAsync(
        AnalysisLens lens,
        string documentText,
        CancellationToken cancellationToken = default)
    {
        var system = AnalysisPrompts.GetSystemPrompt(lens);
        var body = documentText;
        if (body.Length > _options.MaxDocumentChars)
            body = body[.._options.MaxDocumentChars] + "\n\n[…texto truncado por límite configurado…]";

        var userContent = "Documento (texto extraído):\n\n" + body;

        return await SendMessagesAsync(
                system,
                new[] { new Message("user", userContent) },
                _options.MaxOutputTokens,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string> AnalyzeNewsArticleAsync(
        AnalysisLens lens,
        string articlePlainText,
        CancellationToken cancellationToken = default)
    {
        var system = AnalysisPrompts.GetNewsArticleSystemPrompt(lens);
        var body = articlePlainText ?? "";
        if (body.Length > _options.MaxDocumentChars)
            body = body[.._options.MaxDocumentChars] + "\n\n[…texto truncado por límite configurado…]";

        var userContent = "Artículo de prensa (texto extraído de la web):\n\n" + body;

        return await SendMessagesAsync(
                system,
                new[] { new Message("user", userContent) },
                _options.MaxOutputTokens,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Resume y traduce al español a partir del título y extracto guardados (sin scrapear la URL).
    /// </summary>
    public async Task<string> SummarizeNewsInSpanishAsync(
        string headline,
        string? summarySnippet,
        string articleUrl,
        CancellationToken cancellationToken = default)
    {
        headline = (headline ?? "").Trim();
        summarySnippet = string.IsNullOrWhiteSpace(summarySnippet) ? null : summarySnippet.Trim();
        if (summarySnippet != null && summarySnippet.Length > 8000)
            summarySnippet = summarySnippet[..8000] + "\n\n[…extracto truncado…]";

        articleUrl = (articleUrl ?? "").Trim();

        var system =
            "Eres un editor financiero. Respondes solo en español, con tono neutral y factual. " +
            "No inventes datos que no aparezcan en el texto proporcionado.";

        var user =
            "Genera un resumen breve (3 a 6 viñetas con guión). " +
            "Si el texto original está en otro idioma, traduce el contenido al español en esas viñetas. " +
            "Si el extracto es insuficiente, dilo en una viñeta y resume solo lo que consta.\n\n" +
            $"Titular: {headline}\n\n" +
            $"Extracto o resumen de la API:\n{(summarySnippet ?? "—")}\n\n" +
            $"Enlace (referencia, no visites URLs): {articleUrl}";

        var maxOut = Math.Clamp(_options.MaxOutputTokens, 512, 4096);
        return await SendMessagesAsync(
                system,
                new[] { new Message("user", user) },
                maxOut,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Conversación multi-turno. <paramref name="messages"/> debe alternar user/assistant y terminar en user.
    /// </summary>
    public async Task<string> FollowUpChatAsync(
        string systemPrompt,
        IReadOnlyList<(string Role, string Content)> messages,
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
            throw new ArgumentException("Se requiere al menos un mensaje.", nameof(messages));

        var arr = messages.Select(m => new Message(m.Role, m.Content)).ToArray();
        var maxOut = Math.Min(Math.Max(_options.MaxOutputTokens, 1024), 8192);
        return await SendMessagesAsync(systemPrompt, arr, maxOut, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> SendMessagesAsync(
        string systemPrompt,
        Message[] messages,
        int maxTokens,
        CancellationToken cancellationToken)
    {
        var payload = new MessagesRequest(_options.Model, maxTokens, SystemPrompt: systemPrompt, Messages: messages);

        var json = JsonSerializer.Serialize(payload, SerializerOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Anthropic HTTP {(int)response.StatusCode}: {responseText}");

        return ExtractAssistantText(responseText);
    }

    private static string ExtractAssistantText(string responseText)
    {
        using var outDoc = JsonDocument.Parse(responseText);
        var root = outDoc.RootElement;
        if (root.TryGetProperty("error", out var err))
        {
            var msg = err.TryGetProperty("message", out var m) ? m.GetString() : err.GetRawText();
            throw new InvalidOperationException($"Anthropic: {msg}");
        }

        if (!root.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Respuesta Anthropic inesperada (sin content).");

        var sb = new StringBuilder();
        foreach (var block in content.EnumerateArray())
        {
            if (block.TryGetProperty("type", out var t) &&
                t.GetString() == "text" &&
                block.TryGetProperty("text", out var txt))
            {
                sb.Append(txt.GetString());
            }
        }

        var result = sb.ToString().Trim();
        return string.IsNullOrEmpty(result) ? responseText : result;
    }

    public void Dispose() => _http.Dispose();

    private sealed record Message(string Role, string Content);

    private sealed record MessagesRequest(
        string Model,
        [property: JsonPropertyName("max_tokens")] int MaxTokens,
        [property: JsonPropertyName("system")] string SystemPrompt,
        Message[] Messages);
}
