namespace SecFilings.Core.Persistence;

/// <summary>Análisis (p. ej. Claude) sobre el texto scrapeado de una noticia.</summary>
public sealed class NewsAnalysis
{
    public int Id { get; set; }

    public int CompanyNewsItemId { get; set; }

    public CompanyNewsItem NewsItem { get; set; } = null!;

    public int Lens { get; set; }

    public string ResultText { get; set; } = "";

    public string? Model { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
