using Microsoft.EntityFrameworkCore;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;

namespace SecFilings.Core.Services;

public sealed class FilingSyncService
{
    private readonly SecFilingsDbContext _db;
    private readonly SecSubmissionsClient _client;

    public FilingSyncService(SecFilingsDbContext db, SecSubmissionsClient client)
    {
        _db = db;
        _client = client;
    }

    public async Task<SyncResult> SyncAllAsync(CancellationToken cancellationToken = default)
    {
        var companies = await _db.WatchlistCompanies
            .AsNoTracking()
            .Where(c => c.IsEnabled && c.DeletedAtUtc == null)
            .OrderBy(c => c.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var newTotal = 0;
        var now = DateTime.UtcNow;

        for (var i = 0; i < companies.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var company = companies[i];

            var parsed = await _client.GetSubmissionsAsync(company.Cik, cancellationToken).ConfigureAwait(false);

            var tracked = await _db.WatchlistCompanies
                .FirstAsync(c => c.Id == company.Id, cancellationToken)
                .ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(parsed.EntityName) &&
                !string.Equals(tracked.DisplayName, parsed.EntityName, StringComparison.Ordinal))
            {
                tracked.DisplayName = parsed.EntityName;
            }

            var existingList = await _db.FilingRecords
                .Where(f => f.WatchlistCompanyId == company.Id)
                .Select(f => f.AccessionNumber)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var existing = existingList.ToHashSet(StringComparer.Ordinal);

            foreach (var row in parsed.Recent)
            {
                if (existing.Contains(row.AccessionNumber))
                    continue;

                _db.FilingRecords.Add(new FilingRecord
                {
                    WatchlistCompanyId = company.Id,
                    AccessionNumber = row.AccessionNumber,
                    FilingDate = row.FilingDate,
                    ReportDate = row.ReportDate,
                    AcceptedAtUtc = row.AcceptedAtUtc,
                    Form = row.Form,
                    PrimaryDocument = row.PrimaryDocument,
                    PrimaryDocDescription = row.PrimaryDocDescription,
                    ViewerUrl = CikFormat.BuildViewerUrl(company.Cik, row.AccessionNumber),
                    SyncedAtUtc = now,
                });
                newTotal++;
            }

            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (i < companies.Count - 1)
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }

        return new SyncResult(newTotal, companies.Count);
    }
}

public readonly record struct SyncResult(int NewFilings, int CompaniesProcessed);
