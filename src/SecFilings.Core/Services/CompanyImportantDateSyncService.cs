using Microsoft.EntityFrameworkCore;
using SecFilings.Core.Calendar;
using SecFilings.Core.Persistence;

namespace SecFilings.Core.Services;

public sealed class CompanyImportantDateSyncService
{
    public const string SourceFinnhub = "Finnhub";

    /// <summary>
    /// Sustituye en el rango las fechas Finnhub de la empresa por las descargadas (una pasada de sincronización).
    /// </summary>
    public async Task ReplaceFinnhubRangeAsync(
        SecFilingsDbContext db,
        int watchlistCompanyId,
        DateOnly fromInclusive,
        DateOnly toInclusive,
        IReadOnlyList<CompanyCalendarEvent> events,
        CancellationToken cancellationToken = default)
    {
        var from = fromInclusive;
        var to = toInclusive;

        var old = await db.CompanyImportantDates
            .Where(x =>
                x.WatchlistCompanyId == watchlistCompanyId &&
                x.Source == SourceFinnhub &&
                x.EventDate >= from &&
                x.EventDate <= to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (old.Count > 0)
            db.CompanyImportantDates.RemoveRange(old);

        var now = DateTime.UtcNow;
        foreach (var e in events)
        {
            db.CompanyImportantDates.Add(new CompanyImportantDate
            {
                WatchlistCompanyId = watchlistCompanyId,
                EventDate = e.EventDate,
                Category = e.Category,
                Title = e.Title,
                Notes = e.Notes,
                Source = SourceFinnhub,
                FetchedAtUtc = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<List<CompanyCalendarEvent>> LoadFromDatabaseAsync(
        SecFilingsDbContext db,
        int watchlistCompanyId,
        DateOnly fromInclusive,
        DateOnly toInclusive,
        CancellationToken cancellationToken = default)
    {
        var from = fromInclusive;
        var to = toInclusive;

        var rows = await db.CompanyImportantDates
            .AsNoTracking()
            .Where(x =>
                x.WatchlistCompanyId == watchlistCompanyId &&
                x.EventDate >= from &&
                x.EventDate <= to)
            .OrderBy(x => x.EventDate)
            .ThenBy(x => x.Category)
            .ThenBy(x => x.Title)
            .Select(x => new { x.EventDate, x.Category, x.Title, x.Notes })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ConvertAll(x => new CompanyCalendarEvent
        {
            EventDate = x.EventDate,
            Category = x.Category,
            Title = x.Title,
            Notes = x.Notes,
        });
    }
}
