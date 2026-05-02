using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using SecFilings.Core.Market;

namespace SecFilings.Core.SecApi;

/// <summary>Precios de cripto vía CoinGecko (gratis, sin clave para uso modesto).</summary>
public sealed class CoinGeckoSimpleClient : IDisposable
{
    private const string BtcUrl =
        "https://api.coingecko.com/api/v3/simple/price?ids=bitcoin&vs_currencies=usd,eur&include_24hr_change=true";

    private readonly HttpClient _http;
    private bool _disposed;

    public CoinGeckoSimpleClient()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "SecFilings/1.0 (market quotes)");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    public async Task<(decimal? usd, decimal? eur, decimal? changePct24h)> GetBitcoinUsdEurAsync(
        CancellationToken cancellationToken = default)
    {
        using var resp = await _http.GetAsync(BtcUrl, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("bitcoin", out var btc))
            return (null, null, null);

        decimal? usd = btc.TryGetProperty("usd", out var u) && u.ValueKind == JsonValueKind.Number
            ? u.GetDecimal()
            : null;
        decimal? eur = btc.TryGetProperty("eur", out var e) && e.ValueKind == JsonValueKind.Number
            ? e.GetDecimal()
            : null;
        decimal? ch = btc.TryGetProperty("usd_24h_change", out var c) && c.ValueKind == JsonValueKind.Number
            ? (decimal)c.GetDouble()
            : null;

        return (usd, eur, ch);
    }

    /// <param name="days">1, 7, 30, 90, etc. (CoinGecko <c>days</c>).</param>
    public async Task<IReadOnlyList<PriceChartPoint>> GetBitcoinUsdChartAsync(
        int days,
        CancellationToken cancellationToken = default)
    {
        if (days < 1)
            days = 1;

        var url =
            $"https://api.coingecko.com/api/v3/coins/bitcoin/market_chart?vs_currency=usd&days={days.ToString(CultureInfo.InvariantCulture)}";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("prices", out var prices) ||
            prices.ValueKind != JsonValueKind.Array)
            return Array.Empty<PriceChartPoint>();

        var list = new List<PriceChartPoint>(prices.GetArrayLength());
        foreach (var row in prices.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 2)
                continue;

            var tMs = row[0];
            var p = row[1];
            if (tMs.ValueKind != JsonValueKind.Number || p.ValueKind != JsonValueKind.Number)
                continue;

            var utc = DateTimeOffset.FromUnixTimeMilliseconds((long)tMs.GetDouble()).UtcDateTime;
            var price = p.GetDecimal();
            if (price <= 0)
                continue;

            list.Add(new PriceChartPoint(utc, price));
        }

        return list;
    }

    /// <summary>
    /// OHLC vía <c>/coins/bitcoin/ohlc</c>. Días admitidos: 1, 7, 14, 30, 90, 180, 365, max (granularidad automática).
    /// </summary>
    public async Task<IReadOnlyList<OhlcCandle>> GetBitcoinUsdOhlcAsync(
        string daysParameter,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(daysParameter))
            daysParameter = "1";

        var url =
            "https://api.coingecko.com/api/v3/coins/bitcoin/ohlc" +
            $"?vs_currency=usd&days={Uri.EscapeDataString(daysParameter.Trim())}";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array)
            return Array.Empty<OhlcCandle>();

        var list = new List<OhlcCandle>(root.GetArrayLength());
        foreach (var row in root.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 5)
                continue;

            var tMs = row[0];
            if (tMs.ValueKind != JsonValueKind.Number)
                continue;

            var utc = DateTimeOffset.FromUnixTimeMilliseconds((long)tMs.GetDouble()).UtcDateTime;

            if (!TryOhlcDecimal(row[1], out var open) ||
                !TryOhlcDecimal(row[2], out var high) ||
                !TryOhlcDecimal(row[3], out var low) ||
                !TryOhlcDecimal(row[4], out var close))
                continue;

            if (close <= 0 || high <= 0 || low <= 0)
                continue;

            if (high < low)
                (high, low) = (low, high);

            list.Add(new OhlcCandle(utc, open, high, low, close));
        }

        list.Sort((a, b) => a.UtcDateTime.CompareTo(b.UtcDateTime));
        return list;
    }

    private static bool TryOhlcDecimal(JsonElement el, out decimal d)
    {
        if (el.ValueKind == JsonValueKind.Number)
        {
            d = el.GetDecimal();
            return true;
        }

        d = 0;
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
    }
}
