namespace SecFilings.Core.Market;

/// <summary>Punto (tiempo UTC, valor) para dibujar una serie.</summary>
public readonly record struct PriceChartPoint(DateTime UtcDateTime, decimal Value);
