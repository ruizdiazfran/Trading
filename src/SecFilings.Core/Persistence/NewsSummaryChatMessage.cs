namespace SecFilings.Core.Persistence;

/// <summary>Pregunta o respuesta en el chat del resumen de una noticia (independiente del análisis A/B).</summary>
public sealed class NewsSummaryChatMessage
{
    public int Id { get; set; }

    public int CompanyNewsItemId { get; set; }

    public CompanyNewsItem NewsItem { get; set; } = null!;

    public bool IsUser { get; set; }

    public string Content { get; set; } = "";

    public string? Model { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
