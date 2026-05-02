namespace SecFilings.Core.Calendar;

/// <summary>Evento corporativo agregado (p. ej. resultados, dividendo, split).</summary>
public sealed class CompanyCalendarEvent
{
    public DateOnly EventDate { get; init; }

    public string Category { get; init; } = "";

    public string Title { get; init; } = "";

    public string? Notes { get; init; }
}
