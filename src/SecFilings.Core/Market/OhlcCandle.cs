namespace SecFilings.Core.Market;

/// <summary>Vela diaria (u otro periodo) para gráfico de cotizaciones.</summary>
public readonly record struct OhlcCandle(
    DateTime UtcDateTime,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close);
