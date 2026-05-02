using System.IO;
using System.Text.Json;
using SecFilings.Core;

namespace SecFilings.Wpf;

/// <summary>Guarda en disco la última vez que se ejecutó «Sincronizar ahora» contra sec.gov (éxito).</summary>
internal static class SecSyncStatePersistence
{
    private sealed class Dto
    {
        public DateTime? LastSyncUtc { get; set; }
    }

    private static string FilePath => Path.Combine(SecFilingsPaths.EnsureAppFolder(), "sec_filing_sync_state.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static DateTime? TryGetLastSyncUtc()
    {
        try
        {
            if (!File.Exists(FilePath))
                return null;

            var json = File.ReadAllText(FilePath);
            var dto = JsonSerializer.Deserialize<Dto>(json, JsonOpts);
            return dto?.LastSyncUtc;
        }
        catch
        {
            return null;
        }
    }

    public static void SaveLastSyncUtc(DateTime utcNow)
    {
        var dto = new Dto { LastSyncUtc = utcNow };
        File.WriteAllText(FilePath, JsonSerializer.Serialize(dto, JsonOpts));
    }
}
