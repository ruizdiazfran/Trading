namespace SecFilings.Core.Persistence;

/// <summary>Análisis generado (p. ej. Claude) asociado a un envío concreto.</summary>
public sealed class FilingAnalysis
{
    public int Id { get; set; }

    public int FilingRecordId { get; set; }

    public FilingRecord Filing { get; set; } = null!;

    /// <summary>Valor numérico del enum de enfoque (A inversor / B riesgos).</summary>
    public int Lens { get; set; }

    public string ResultText { get; set; } = "";

    public string? Model { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
