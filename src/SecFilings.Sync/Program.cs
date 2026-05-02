using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SecFilings.Core;
using SecFilings.Core.Configuration;
using SecFilings.Core.Persistence;
using SecFilings.Core.Services;

SecFilingsPaths.EnsureAppFolder();

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: false)
    .Build();

var options = configuration.GetSection(SecFilingsOptions.SectionName).Get<SecFilingsOptions>()
              ?? throw new InvalidOperationException("Falta la sección SecFilings en appsettings.json.");

if (string.IsNullOrWhiteSpace(options.UserAgent) ||
    options.UserAgent.Contains("tu-correo@dominio.com", StringComparison.OrdinalIgnoreCase) ||
    options.UserAgent.Contains("TuNombre", StringComparison.Ordinal))
{
    Console.Error.WriteLine(
        "Edita SecFilings:UserAgent en appsettings.json (o appsettings.local.json) con nombre y correo reales; sec.gov lo exige.");
    return 1;
}

var dbPath = SecFilingsPaths.GetDatabasePath();
await using var db = new SecFilingsDbContext(
    new DbContextOptionsBuilder<SecFilingsDbContext>()
        .UseSqlite($"Data Source={dbPath}")
        .Options);

await db.Database.MigrateAsync().ConfigureAwait(false);

var purged = await new DataRetentionService().PurgeSoftDeletedCompaniesAsync(db).ConfigureAwait(false);
if (purged > 0)
    Console.WriteLine($"Purga de empresas dadas de baja hace más de 6 meses: {purged} eliminadas.");

var bootstrap = new WatchlistBootstrap(db);
await bootstrap.EnsureDefaultCompaniesAsync().ConfigureAwait(false);

using var client = new SecFilings.Core.SecApi.SecSubmissionsClient(options.UserAgent);
var sync = new FilingSyncService(db, client);
var result = await sync.SyncAllAsync().ConfigureAwait(false);

Console.WriteLine($"Empresas procesadas: {result.CompaniesProcessed}. Nuevos envíos guardados: {result.NewFilings}.");
Console.WriteLine($"Base de datos: {dbPath}");
return 0;
