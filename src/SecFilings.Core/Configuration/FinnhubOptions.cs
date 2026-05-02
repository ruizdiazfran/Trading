namespace SecFilings.Core.Configuration;

public sealed class FinnhubOptions
{
    public const string SectionName = "Finnhub";

    /// <summary>
    /// API key de <see href="https://finnhub.io/register"/>. Vacío en repo; User Secrets Finnhub__ApiKey o appsettings.local.json.
    /// </summary>
    public string ApiKey { get; set; } = "";
}
