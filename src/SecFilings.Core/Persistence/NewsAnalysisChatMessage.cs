namespace SecFilings.Core.Persistence;

/// <summary>Pregunta o respuesta en el chat asociado a una noticia y enfoque A/B.</summary>
public sealed class NewsAnalysisChatMessage
{
    public int Id { get; set; }

    public int CompanyNewsItemId { get; set; }

    public CompanyNewsItem NewsItem { get; set; } = null!;

    public int Lens { get; set; }

    public bool IsUser { get; set; }

    public string Content { get; set; } = "";

    public string? Model { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
