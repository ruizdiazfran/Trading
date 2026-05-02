using Microsoft.EntityFrameworkCore;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;

namespace SecFilings.Core.Services;

/// <summary>Sincroniza noticias para empresas con ticker (Finnhub primero; Alpha Vantage si no hay noticias nuevas).</summary>
public sealed class CompanyNewsSyncService
{
    /// <returns>Número de filas nuevas insertadas (total).</returns>
    public async Task<int> SyncForWatchlistAsync(
        SecFilingsDbContext db,
        DateOnly from,
        DateOnly to,
        int maxCompanies,
        string? finnhubApiKey,
        string? alphaVantageApiKey,
        FinnhubDailyUsageStore? finnhubUsage,
        CancellationToken cancellationToken = default)
    {
        if (maxCompanies < 1)
            maxCompanies = 20;

        var companies = await db.WatchlistCompanies
            .AsNoTracking()
            .Where(c =>
                c.IsEnabled &&
                c.DeletedAtUtc == null &&
                c.Ticker != null &&
                c.Ticker != "")
            .OrderBy(c => c.DisplayName)
            .Select(c => new { c.Id, Ticker = c.Ticker!.Trim() })
            .Take(maxCompanies)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (companies.Count == 0)
            return 0;

        var inserted = 0;
        foreach (var c in companies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sym = c.Ticker.ToUpperInvariant();
            var gotNews = false;

            if (!string.IsNullOrWhiteSpace(finnhubApiKey))
            {
                var canCallFinnhub = true;
                if (finnhubUsage != null)
                {
                    finnhubUsage.RollIfNewLocalDay();
                    if (!finnhubUsage.CanConsume(1, out _))
                        canCallFinnhub = false;
                }

                if (canCallFinnhub)
                {
                    try
                    {
                        using var fh = new FinnhubCompanyNewsClient(finnhubApiKey);
                        var items = await fh
                            .FetchNewsAsync(c.Id, sym, from, to, cancellationToken)
                            .ConfigureAwait(false);

                        finnhubUsage?.Consume(1);
                        if (items.Count > 0)
                        {
                            inserted += await UpsertNewsAsync(db, items, cancellationToken).ConfigureAwait(false);
                            gotNews = true;
                        }
                    }
                    catch
                    {
                        // Probar Alpha Vantage
                    }
                }
            }

            if (gotNews || string.IsNullOrWhiteSpace(alphaVantageApiKey))
                continue;

            try
            {
                using var av = new AlphaVantageNewsClient(alphaVantageApiKey);
                var items = await av
                    .FetchNewsForTickerAsync(c.Id, sym, from, cancellationToken)
                    .ConfigureAwait(false);

                if (items.Count > 0)
                    inserted += await UpsertNewsAsync(db, items, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // ignorar por empresa
            }
        }

        return inserted;
    }

    private static async Task<int> UpsertNewsAsync(
        SecFilingsDbContext db,
        IReadOnlyList<CompanyNewsItem> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return 0;

        var keys = items.Select(i => i.DedupKey).Distinct().ToList();
        var companyId = items[0].WatchlistCompanyId;
        var existing = await db.CompanyNewsItems
            .Where(n => n.WatchlistCompanyId == companyId && keys.Contains(n.DedupKey))
            .Select(n => n.DedupKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var have = new HashSet<string>(existing, StringComparer.Ordinal);
        var added = 0;
        foreach (var item in items)
        {
            if (have.Contains(item.DedupKey))
                continue;

            db.CompanyNewsItems.Add(item);
            have.Add(item.DedupKey);
            added++;
        }

        if (added > 0)
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return added;
    }
}
