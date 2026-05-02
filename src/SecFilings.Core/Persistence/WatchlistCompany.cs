namespace SecFilings.Core.Persistence;

public sealed class WatchlistCompany
{
    public int Id { get; set; }

    /// <summary>CIK en 10 dígitos (p. ej. 0001557860).</summary>
    public string Cik { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string? Ticker { get; set; }

    /// <summary>Si es false, no se sincroniza ni se muestra en el listado principal (los datos antiguos se conservan).</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Baja lógica (Quitar). Los envíos y análisis siguen en BD hasta la purga a los 6 meses.</summary>
    public DateTime? DeletedAtUtc { get; set; }

    public ICollection<FilingRecord> Filings { get; set; } = new List<FilingRecord>();

    public ICollection<CompanyImportantDate> ImportantDates { get; set; } = new List<CompanyImportantDate>();

    public ICollection<CompanyNewsItem> NewsItems { get; set; } = new List<CompanyNewsItem>();
}
