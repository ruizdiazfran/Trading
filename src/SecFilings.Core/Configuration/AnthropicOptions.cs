namespace SecFilings.Core.Configuration;

public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    /// <summary>
    /// Vacío en repo; rellenar con User Secrets, variable de entorno Anthropic__ApiKey o appsettings.local.json.
    /// </summary>
    public string ApiKey { get; set; } = "";

    public string Model { get; set; } = "claude-sonnet-4-20250514";

    /// <summary>Límite aproximado de caracteres del documento enviado al modelo.</summary>
    public int MaxDocumentChars { get; set; } = 120_000;

    public int MaxOutputTokens { get; set; } = 4096;
}
