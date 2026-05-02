namespace SecFilings.Core.Market;

public sealed class QuoteChartLoadResult
{
    public IReadOnlyList<PriceChartPoint> Points { get; init; } = Array.Empty<PriceChartPoint>();

    /// <summary>Si hay velas OHLC (p. ej. acciones Stooq), el gráfico las pinta en lugar de la línea.</summary>
    public IReadOnlyList<OhlcCandle> Candles { get; init; } = Array.Empty<OhlcCandle>();

    /// <summary>Mensaje de error o aviso (p. ej. cuota, sin API key).</summary>
    public string? Error { get; init; }

    /// <summary>Descripción de la fuente de datos (para pie de gráfico).</summary>
    public string? SourceHint { get; init; }
}
