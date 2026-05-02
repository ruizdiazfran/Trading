using Microsoft.EntityFrameworkCore;
using SecFilings.Core.Persistence;

namespace SecFilings.Core.Services;

public sealed class WatchlistBootstrap
{
    private readonly SecFilingsDbContext _db;

    public WatchlistBootstrap(SecFilingsDbContext db)
    {
        _db = db;
    }

    public async Task EnsureDefaultCompaniesAsync(CancellationToken cancellationToken = default)
    {
        if (await _db.WatchlistCompanies.AnyAsync(c => c.DeletedAtUtc == null, cancellationToken).ConfigureAwait(false))
            return;

        _db.WatchlistCompanies.Add(new WatchlistCompany
        {
            Cik = "0001557860",
            DisplayName = "Globant S.A.",
            Ticker = "GLOB",
            IsEnabled = true,
            DeletedAtUtc = null,
        });

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
