namespace SecFilings.Core.Persistence;

/// <summary>Noticia de mercado asociada a una empresa de la lista (Finnhub o Alpha Vantage).</summary>
public sealed class CompanyNewsItem
{
    public int Id { get; set; }

    public int WatchlistCompanyId { get; set; }

    public WatchlistCompany Company { get; set; } = null!;

    /// <summary>Fecha de publicación (UTC, solo día para calendario).</summary>
    public DateOnly NewsDate { get; set; }

    public DateTime PublishedAtUtc { get; set; }

    public string Title { get; set; } = "";

    public string? Summary { get; set; }

    public string Url { get; set; } = "";

    /// <summary>Finnhub | AlphaVantage</summary>
    public string ApiSource { get; set; } = "";

    /// <summary>Clave idempotente por origen (p. ej. fh:123 o hash de URL).</summary>
    public string DedupKey { get; set; } = "";

    public DateTime FetchedAtUtc { get; set; }

    public bool IsFavorite { get; set; }

    /// <summary>Texto plano del artículo obtenido por HTTP + extracción HTML (puede estar vacío hasta el primer scrape).</summary>
    public string? ScrapedPlainText { get; set; }

    public DateTime? ScrapedAtUtc { get; set; }

    public string? ScrapeLastError { get; set; }

    /// <summary>Resumen en español generado con Claude (persistido para no repetir la llamada).</summary>
    public string? GeneratedSummarySpanish { get; set; }

    public DateTime? GeneratedSummaryAtUtc { get; set; }

    /// <summary>Última vez que el usuario abrió la ventana de resumen de esta noticia (UTC).</summary>
    public DateTime? SummaryViewedAtUtc { get; set; }

    public ICollection<NewsAnalysis> Analyses { get; set; } = new List<NewsAnalysis>();

    public ICollection<NewsAnalysisChatMessage> ChatMessages { get; set; } = new List<NewsAnalysisChatMessage>();

    public ICollection<NewsSummaryChatMessage> SummaryChatMessages { get; set; } = new List<NewsSummaryChatMessage>();
}
