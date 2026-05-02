namespace SecFilings.Core.Configuration;

public sealed class SecFilingsOptions
{
    public const string SectionName = "SecFilings";

    /// <summary>
    /// User-Agent con identificación de contacto, requerido por data.sec.gov.
    /// </summary>
    public string UserAgent { get; set; } = "";
}
