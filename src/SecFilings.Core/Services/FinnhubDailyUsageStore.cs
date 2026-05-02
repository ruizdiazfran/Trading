using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace SecFilings.Core.Services;

/// <summary>
/// Límite diario configurable y contador de peticiones HTTP a Finnhub (persistido en disco).
/// El día es según la hora local; a medianoche el contador se reinicia al cargar.
/// </summary>
public sealed class FinnhubDailyUsageStore
{
    /// <summary>Se dispara tras guardar el contador o el límite en disco (calendario, cotizaciones, etc.).</summary>
    public static event EventHandler? PersistedUsageChanged;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public int DailyLimit { get; set; } = 500;

    /// <summary>Fecha local (yyyy-MM-dd) a la que corresponde <see cref="CountToday"/>.</summary>
    public string LastLocalDate { get; set; } = "";

    public int CountToday { get; set; }

    public static string GetFilePath() => Path.Combine(SecFilingsPaths.EnsureAppFolder(), "finnhub_daily_usage.json");

    public static FinnhubDailyUsageStore LoadOrCreate()
    {
        var path = GetFilePath();
        if (!File.Exists(path))
        {
            var fresh = new FinnhubDailyUsageStore { LastLocalDate = TodayLocalString() };
            fresh.Save();
            return fresh;
        }

        try
        {
            var json = File.ReadAllText(path);
            var o = JsonSerializer.Deserialize<FinnhubDailyUsageStore>(json, JsonOpts);
            if (o is null)
                return NewFresh();

            if (o.DailyLimit < 1)
                o.DailyLimit = 500;

            if (string.IsNullOrWhiteSpace(o.LastLocalDate))
                o.LastLocalDate = TodayLocalString();

            o.RollIfNewLocalDay();
            return o;
        }
        catch
        {
            return NewFresh();
        }
    }

    private static FinnhubDailyUsageStore NewFresh()
    {
        var o = new FinnhubDailyUsageStore { LastLocalDate = TodayLocalString() };
        o.Save();
        return o;
    }

    public void Save()
    {
        var path = GetFilePath();
        SecFilingsPaths.EnsureAppFolder();
        var json = JsonSerializer.Serialize(this, JsonOpts);
        File.WriteAllText(path, json);
        PersistedUsageChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Si cambió el día local, pone el contador a cero y guarda.</summary>
    public void RollIfNewLocalDay()
    {
        var t = TodayLocalString();
        if (LastLocalDate == t)
            return;

        LastLocalDate = t;
        CountToday = 0;
        Save();
    }

    public int RemainingToday => Math.Max(0, DailyLimit - CountToday);

    public bool CanConsume(int calls, [NotNullWhen(false)] out string? message)
    {
        RollIfNewLocalDay();
        if (calls <= 0)
        {
            message = null;
            return true;
        }

        if (CountToday + calls > DailyLimit)
        {
            message =
                $"Has alcanzado el límite diario ({DailyLimit} peticiones). Hoy llevas {CountToday}. " +
                $"Esta operación necesita hasta {calls} petición(es). Ajusta el límite en Configuración → Cuotas o espera a mañana.";
            return false;
        }

        message = null;
        return true;
    }

    public void Consume(int calls)
    {
        RollIfNewLocalDay();
        if (calls <= 0)
            return;

        CountToday += calls;
        Save();
    }

    public void ResetTodayCounter()
    {
        RollIfNewLocalDay();
        CountToday = 0;
        Save();
    }

    private static string TodayLocalString() =>
        DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
