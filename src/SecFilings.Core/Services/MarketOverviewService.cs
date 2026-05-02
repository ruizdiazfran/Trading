using Microsoft.EntityFrameworkCore;
using SecFilings.Core.Market;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;

namespace SecFilings.Core.Services;

public sealed class MarketOverviewService
{
    /// <summary>Máximo de tickers de lista a cotizar por actualización (cada uno = 1 llamada Finnhub).</summary>
    public int MaxEquityQuotesPerRefresh { get; init; } = 20;

    public async Task<MarketOverviewSnapshot> BuildAsync(
        SecFilingsDbContext db,
        string? finnhubApiKey,
        FinnhubDailyUsageStore? finnhubDailyUsage = null,
        CancellationToken cancellationToken = default)
    {
        var warnings = new List<string>();
        decimal? eurPerUsd = null;

        using (var fx = new FrankfurterFxClient())
        {
            try
            {
                eurPerUsd = await fx.GetEurPerUsdAsync(cancellationToken).ConfigureAwait(false);
                if (eurPerUsd.HasValue)
                    MarketQuotesSessionCounters.RecordFrankfurterSuccess();
            }
            catch (Exception ex)
            {
                warnings.Add($"Tipo de cambio: {ex.Message}");
            }
        }

        BitcoinQuote? btc = null;
        using (var cg = new CoinGeckoSimpleClient())
        {
            try
            {
                var (usd, eur, ch) = await cg.GetBitcoinUsdEurAsync(cancellationToken).ConfigureAwait(false);
                if (usd.HasValue || eur.HasValue)
                {
                    btc = new BitcoinQuote
                    {
                        Usd = usd,
                        Eur = eur,
                        ChangePct24h = ch,
                    };
                    MarketQuotesSessionCounters.RecordCoinGeckoSuccess();
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"Bitcoin (CoinGecko): {ex.Message}");
            }
        }

        var equities = new List<EquityQuoteChip>();
        if (!string.IsNullOrWhiteSpace(finnhubApiKey))
        {
            var tickers = await db.WatchlistCompanies
                .AsNoTracking()
                .Where(c =>
                    c.IsEnabled &&
                    c.DeletedAtUtc == null &&
                    c.Ticker != null &&
                    c.Ticker != "")
                .OrderBy(c => c.DisplayName)
                .Select(c => new { c.Ticker, c.DisplayName })
                .Take(MaxEquityQuotesPerRefresh)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            using var fh = new FinnhubQuoteClient(finnhubApiKey);
            foreach (var t in tickers)
            {
                if (finnhubDailyUsage != null && !finnhubDailyUsage.CanConsume(1, out var quotaMsg))
                {
                    warnings.Add($"Cuota Finnhub al cotizar acciones: {quotaMsg}");
                    break;
                }

                var sym = t.Ticker!.Trim().ToUpperInvariant();
                try
                {
                    var (priceUsd, chg) = await fh.GetQuoteAsync(sym, cancellationToken).ConfigureAwait(false);
                    if (!priceUsd.HasValue)
                    {
                        equities.Add(new EquityQuoteChip
                        {
                            Symbol = sym,
                            CompanyLabel = t.DisplayName,
                            ErrorHint = "Sin precio (símbolo o mercado no disponible en Finnhub).",
                        });
                        continue;
                    }

                    finnhubDailyUsage?.Consume(1);
                    MarketQuotesSessionCounters.RecordFinnhubEquitySuccess();

                    decimal? priceEur = null;
                    if (eurPerUsd is > 0)
                        priceEur = priceUsd.Value / eurPerUsd.Value;

                    equities.Add(new EquityQuoteChip
                    {
                        Symbol = sym,
                        CompanyLabel = t.DisplayName,
                        PriceUsd = priceUsd,
                        PriceEur = priceEur,
                        ChangePct = chg,
                    });
                }
                catch (Exception ex)
                {
                    equities.Add(new EquityQuoteChip
                    {
                        Symbol = sym,
                        CompanyLabel = t.DisplayName,
                        ErrorHint = ex.Message,
                    });
                }
            }
        }
        else
        {
            warnings.Add(
                "Cotizaciones de acciones: configure Finnhub:ApiKey para ver los tickers de la lista (cada símbolo usa 1 petición).");
        }

        return new MarketOverviewSnapshot
        {
            EurPerUsd = eurPerUsd,
            Bitcoin = btc,
            Equities = equities,
            Warnings = warnings,
        };
    }
}
