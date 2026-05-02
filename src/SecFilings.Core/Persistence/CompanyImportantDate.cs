namespace SecFilings.Core.Persistence;

/// <summary>Fecha relevante de una empresa vigilada (p. ej. resultados, dividendo), persistida tras cargar desde una fuente externa.</summary>
public sealed class CompanyImportantDate
{
    public int Id { get; set; }

    public int WatchlistCompanyId { get; set; }

    public WatchlistCompany Company { get; set; } = null!;

    public DateOnly EventDate { get; set; }

    public string Category { get; set; } = "";

    public string Title { get; set; } = "";

    public string? Notes { get; set; }

    /// <summary>Origen de los datos (p. ej. Finnhub) o «Propio» si lo creó el usuario.</summary>
    public string Source { get; set; } = "";

    /// <summary>Evento añadido manualmente desde la app (p. ej. desde una noticia).</summary>
    public bool IsUserOwned { get; set; }

    /// <summary>Enlace a la noticia u origen desde el que se generó el recordatorio.</summary>
    public string? SourceUrl { get; set; }

    public DateTime FetchedAtUtc { get; set; }

    public bool IsFavorite { get; set; }
}
