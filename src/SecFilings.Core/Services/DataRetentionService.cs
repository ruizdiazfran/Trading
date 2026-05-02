using Microsoft.EntityFrameworkCore;
using SecFilings.Core.Persistence;

namespace SecFilings.Core.Services;

/// <summary>
/// Purga física de empresas dadas de baja (borrado lógico) tras el periodo de retención.
/// </summary>
public sealed class DataRetentionService
{
    /// <summary>Empresas con <see cref="WatchlistCompany.DeletedAtUtc"/> anterior a esto se eliminan de la base (y en cascada envíos y análisis).</summary>
    public static DateTime GetSoftDeletePurgeCutoffUtc() => DateTime.UtcNow.AddMonths(-6);

    public async Task<int> PurgeSoftDeletedCompaniesAsync(
        SecFilingsDbContext db,
        CancellationToken cancellationToken = default)
    {
        var cutoff = GetSoftDeletePurgeCutoffUtc();
        var expired = await db.WatchlistCompanies
            .Where(c => c.DeletedAtUtc != null && c.DeletedAtUtc < cutoff)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (expired.Count == 0)
            return 0;

        db.WatchlistCompanies.RemoveRange(expired);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return expired.Count;
    }
}
