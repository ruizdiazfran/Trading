using SecFilings.Core.Market;
using SecFilings.Core.SecApi;

namespace SecFilings.Core.Services;

/// <summary>Carga puntos para el gráfico (Frankfurter, CoinGecko, Yahoo Finance para acciones; Finnhub /quote en la franja).</summary>
public sealed class QuoteChartDataService
{
    public async Task<QuoteChartLoadResult> LoadAsync(
        QuoteInstrumentKind kind,
        string? equitySymbol,
        QuoteChartTimeRange range,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        switch (kind)
        {
            case QuoteInstrumentKind.EurUsd:
                return await LoadEurUsdAsync(range, today, cancellationToken).ConfigureAwait(false);

            case QuoteInstrumentKind.Bitcoin:
                return await LoadBitcoinAsync(range, cancellationToken).ConfigureAwait(false);

            case QuoteInstrumentKind.Equity:
                return await LoadEquityAsync(equitySymbol, range, cancellationToken).ConfigureAwait(false);

            default:
                return new QuoteChartLoadResult { Error = "Instrumento no soportado." };
        }
    }

    private static async Task<QuoteChartLoadResult> LoadEurUsdAsync(
        QuoteChartTimeRange range,
        DateOnly todayUtc,
        CancellationToken cancellationToken)
    {
        var start = range switch
        {
            QuoteChartTimeRange.OneDay => todayUtc.AddDays(-2),
            QuoteChartTimeRange.OneWeek => todayUtc.AddDays(-7),
            QuoteChartTimeRange.OneMonth => todayUtc.AddDays(-31),
            QuoteChartTimeRange.ThreeMonths => todayUtc.AddDays(-93),
            _ => todayUtc.AddDays(-31),
        };

        using var fx = new FrankfurterFxClient();
        IReadOnlyList<PriceChartPoint> points;
        try
        {
            points = await fx.GetEurUsdSeriesAsync(start, todayUtc, cancellationToken).ConfigureAwait(false);
            if (points.Count > 0)
                MarketQuotesSessionCounters.RecordFrankfurterSuccess();
        }
        catch (Exception ex)
        {
            return new QuoteChartLoadResult
            {
                Error = ex.Message,
                SourceHint = "Frankfurter (BCE)",
            };
        }

        points = TrimToRange(points, range);
        return new QuoteChartLoadResult
        {
            Points = points,
            SourceHint = "Frankfurter · 1 EUR en USD (cierre diario)",
        };
    }

    private static async Task<QuoteChartLoadResult> LoadBitcoinAsync(
        QuoteChartTimeRange range,
        CancellationToken cancellationToken)
    {
        var daysParam = range switch
        {
            QuoteChartTimeRange.OneDay => "1",
            QuoteChartTimeRange.OneWeek => "7",
            QuoteChartTimeRange.OneMonth => "30",
            QuoteChartTimeRange.ThreeMonths => "90",
            _ => "30",
        };

        using var cg = new CoinGeckoSimpleClient();
        try
        {
            var candles = await cg.GetBitcoinUsdOhlcAsync(daysParam, cancellationToken).ConfigureAwait(false);
            if (candles.Count > 0)
            {
                MarketQuotesSessionCounters.RecordCoinGeckoSuccess();
                candles = TrimCandlesToRange(candles, range);
                var points = candles.Select(c => new PriceChartPoint(c.UtcDateTime, c.Close)).ToList();
                return new QuoteChartLoadResult
                {
                    Points = points,
                    Candles = candles,
                    SourceHint =
                        "CoinGecko · BTC/USD (velas OHLC; la granularidad la fija el API según el rango de días).",
                };
            }

            var daysInt = int.TryParse(daysParam, out var d) ? d : 30;
            var linePoints = await cg.GetBitcoinUsdChartAsync(daysInt, cancellationToken).ConfigureAwait(false);
            if (linePoints.Count > 0)
                MarketQuotesSessionCounters.RecordCoinGeckoSuccess();

            return new QuoteChartLoadResult
            {
                Points = linePoints,
                SourceHint = $"CoinGecko · BTC/USD (línea; sin OHLC) · ~{daysInt} días",
            };
        }
        catch (Exception ex)
        {
            return new QuoteChartLoadResult
            {
                Error = ex.Message,
                SourceHint = "CoinGecko",
            };
        }
    }

    /// <remarks>
    /// Finnhub <c>/stock/candle</c> es de pago; Stooq CSV suele exigir <c>apikey</c>. El gráfico usa Yahoo Finance (público).
    /// </remarks>
    private static async Task<QuoteChartLoadResult> LoadEquityAsync(
        string? equitySymbol,
        QuoteChartTimeRange range,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(equitySymbol))
            return new QuoteChartLoadResult { Error = "Sin símbolo." };

        var sym = equitySymbol.Trim().ToUpperInvariant();
        using var yf = new YahooFinanceChartClient();
        try
        {
            var candles = await yf.GetOhlcAsync(sym, range, cancellationToken).ConfigureAwait(false);

            if (candles.Count == 0)
            {
                return new QuoteChartLoadResult
                {
                    Error =
                        $"Yahoo Finance no devolvió datos para «{sym}». " +
                        "Comprueba el ticker (EE. UU. p. ej. GLOB; Europa p. ej. SAN.MC). " +
                        "Algunas clases B usan guion en Yahoo (p. ej. BRK-B).",
                    SourceHint = "Yahoo Finance",
                };
            }

            candles = TrimCandlesToRange(candles, range);
            var points = candles.Select(c => new PriceChartPoint(c.UtcDateTime, c.Close)).ToList();
            return new QuoteChartLoadResult
            {
                Points = points,
                Candles = candles,
                SourceHint =
                    range == QuoteChartTimeRange.OneDay
                        ? $"Yahoo Finance · {sym} (OHLC, velas ~15 min · últimos días de sesión)"
                        : $"Yahoo Finance · {sym} (OHLC, cierre diario)",
            };
        }
        catch (Exception ex)
        {
            return new QuoteChartLoadResult
            {
                Error = ex.Message,
                SourceHint = "Yahoo Finance",
            };
        }
    }

    /// <summary>Acota la serie al intervalo solicitado (Finnhub puede devolver más días).</summary>
    private static IReadOnlyList<PriceChartPoint> TrimToRange(
        IReadOnlyList<PriceChartPoint> points,
        QuoteChartTimeRange range)
    {
        if (points.Count == 0)
            return points;

        var cutoff = range switch
        {
            QuoteChartTimeRange.OneDay => DateTime.UtcNow.AddHours(-26),
            QuoteChartTimeRange.OneWeek => DateTime.UtcNow.AddDays(-7),
            QuoteChartTimeRange.OneMonth => DateTime.UtcNow.AddDays(-31),
            QuoteChartTimeRange.ThreeMonths => DateTime.UtcNow.AddDays(-93),
            _ => DateTime.UtcNow.AddDays(-31),
        };

        var filtered = points.Where(p => p.UtcDateTime >= cutoff).ToList();
        if (filtered.Count > 0)
            return filtered;

        // Con cierres diarios y fines de semana el corte horario puede dejar la lista vacía.
        var n = range switch
        {
            QuoteChartTimeRange.OneDay => 5,
            QuoteChartTimeRange.OneWeek => 7,
            QuoteChartTimeRange.OneMonth => 31,
            QuoteChartTimeRange.ThreeMonths => 93,
            _ => 31,
        };

        return points.TakeLast(Math.Min(n, points.Count)).ToList();
    }

    private static IReadOnlyList<OhlcCandle> TrimCandlesToRange(
        IReadOnlyList<OhlcCandle> candles,
        QuoteChartTimeRange range)
    {
        if (candles.Count == 0)
            return candles;

        var cutoff = range switch
        {
            QuoteChartTimeRange.OneDay => DateTime.UtcNow.AddHours(-26),
            QuoteChartTimeRange.OneWeek => DateTime.UtcNow.AddDays(-7),
            QuoteChartTimeRange.OneMonth => DateTime.UtcNow.AddDays(-31),
            QuoteChartTimeRange.ThreeMonths => DateTime.UtcNow.AddDays(-93),
            _ => DateTime.UtcNow.AddDays(-31),
        };

        var filtered = candles.Where(c => c.UtcDateTime >= cutoff).ToList();
        if (filtered.Count > 0)
            return filtered;

        var n = range switch
        {
            QuoteChartTimeRange.OneDay => 5,
            QuoteChartTimeRange.OneWeek => 7,
            QuoteChartTimeRange.OneMonth => 31,
            QuoteChartTimeRange.ThreeMonths => 93,
            _ => 31,
        };

        return candles.TakeLast(Math.Min(n, candles.Count)).ToList();
    }
}
