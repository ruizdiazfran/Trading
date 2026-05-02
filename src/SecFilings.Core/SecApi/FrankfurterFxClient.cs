using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using SecFilings.Core.Market;

namespace SecFilings.Core.SecApi;

/// <summary>Tipo de cambio oficial vía Frankfurter (datos del BCE, sin API key).</summary>
public sealed class FrankfurterFxClient : IDisposable
{
    private const string LatestEurUsd = "https://api.frankfurter.app/latest?from=EUR&to=USD";

    private readonly HttpClient _http;
    private bool _disposed;

    public FrankfurterFxClient()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "SecFilings/1.0 (market quotes)");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    /// <summary>1 EUR = N USD.</summary>
    public async Task<decimal?> GetEurPerUsdAsync(CancellationToken cancellationToken = default)
    {
        using var resp = await _http.GetAsync(LatestEurUsd, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("rates", out var rates) ||
            !rates.TryGetProperty("USD", out var usdEl))
            return null;

        return usdEl.GetDecimal();
    }

    /// <summary>Serie diaria EUR→USD (1 EUR = N USD) vía API v1 por rango de fechas.</summary>
    public async Task<IReadOnlyList<PriceChartPoint>> GetEurUsdSeriesAsync(
        DateOnly start,
        DateOnly end,
        CancellationToken cancellationToken = default)
    {
        if (end < start)
            (start, end) = (end, start);

        var url =
            $"https://api.frankfurter.app/{start:yyyy-MM-dd}..{end:yyyy-MM-dd}?from=EUR&to=USD";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (!doc.RootElement.TryGetProperty("rates", out var rates) ||
            rates.ValueKind != JsonValueKind.Object)
            return Array.Empty<PriceChartPoint>();

        var list = new List<PriceChartPoint>();
        foreach (var prop in rates.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (!DateOnly.TryParse(prop.Name, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                continue;

            if (prop.Value.ValueKind != JsonValueKind.Object ||
                !prop.Value.TryGetProperty("USD", out var usdEl) ||
                usdEl.ValueKind != JsonValueKind.Number)
                continue;

            var v = usdEl.GetDecimal();
            if (v <= 0)
                continue;

            var utc = DateTime.SpecifyKind(d.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            list.Add(new PriceChartPoint(utc, v));
        }

        return list;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
    }
}
