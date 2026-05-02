namespace SecFilings.Core.Persistence;

/// <summary>Pregunta (usuario) o respuesta (asistente) asociada a un envío y enfoque A/B.</summary>
public sealed class FilingAnalysisChatMessage
{
    public int Id { get; set; }

    public int FilingRecordId { get; set; }

    public FilingRecord Filing { get; set; } = null!;

    public int Lens { get; set; }

    public bool IsUser { get; set; }

    public string Content { get; set; } = "";

    public string? Model { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
