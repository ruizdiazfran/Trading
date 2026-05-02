namespace SecFilings.Core.Market;

public sealed class MarketOverviewSnapshot
{
    /// <summary>1 EUR = N USD (Frankfurter / BCE).</summary>
    public decimal? EurPerUsd { get; init; }

    public BitcoinQuote? Bitcoin { get; init; }

    public List<EquityQuoteChip> Equities { get; init; } = new();

    public List<string> Warnings { get; init; } = new();
}

public sealed class BitcoinQuote
{
    public decimal? Usd { get; init; }

    public decimal? Eur { get; init; }

    /// <summary>Cambio 24 h en % si la API lo devuelve.</summary>
    public decimal? ChangePct24h { get; init; }
}

public sealed class EquityQuoteChip
{
    public string Symbol { get; init; } = "";

    public string CompanyLabel { get; init; } = "";

    public decimal? PriceUsd { get; init; }

    public decimal? PriceEur { get; init; }

    public decimal? ChangePct { get; init; }

    public string? ErrorHint { get; init; }
}
