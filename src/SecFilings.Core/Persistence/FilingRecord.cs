namespace SecFilings.Core.Persistence;

public sealed class FilingRecord
{
    public int Id { get; set; }

    public int WatchlistCompanyId { get; set; }

    public WatchlistCompany Company { get; set; } = null!;

    public string AccessionNumber { get; set; } = "";

    public DateOnly FilingDate { get; set; }

    public DateOnly? ReportDate { get; set; }

    public DateTime? AcceptedAtUtc { get; set; }

    public string Form { get; set; } = "";

    public string? PrimaryDocument { get; set; }

    public string? PrimaryDocDescription { get; set; }

    /// <summary>Enlace al visor de documentos en sec.gov.</summary>
    public string ViewerUrl { get; set; } = "";

    public DateTime SyncedAtUtc { get; set; }

    public bool IsFavorite { get; set; }

    public ICollection<FilingAnalysis> Analyses { get; set; } = new List<FilingAnalysis>();

    public ICollection<FilingAnalysisChatMessage> ChatMessages { get; set; } = new List<FilingAnalysisChatMessage>();
}
