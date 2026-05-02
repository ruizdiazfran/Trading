using System.Net.Http;
using System.Text.Json;
using SecFilings.Core.Market;

namespace SecFilings.Core.SecApi;

/// <summary>Cotización de acciones vía Finnhub (requiere API key del mismo plan que calendario).</summary>
public sealed class FinnhubQuoteClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private bool _disposed;

    public FinnhubQuoteClient(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("API key requerida.", nameof(apiKey));

        _apiKey = apiKey.Trim();
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    /// <returns>Precio en divisa de cotización (típ. USD), % cambio del API (dp).</returns>
    public async Task<(decimal? price, decimal? changePct)> GetQuoteAsync(
        string symbol,
        CancellationToken cancellationToken = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        var url =
            $"https://finnhub.io/api/v1/quote?symbol={Uri.EscapeDataString(symbol)}&token={Uri.EscapeDataString(_apiKey)}";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("c", out var cEl) || cEl.ValueKind != JsonValueKind.Number)
            return (null, null);

        var price = cEl.GetDecimal();
        if (price <= 0)
            return (null, null);

        decimal? dp = null;
        if (root.TryGetProperty("dp", out var dpEl) && dpEl.ValueKind == JsonValueKind.Number)
            dp = (decimal)dpEl.GetDouble();

        return (price, dp);
    }

    /// <summary>
    /// Velas Finnhub (<c>t</c> = Unix s, <c>c</c> = cierre). <paramref name="resolution"/>: 1,5,15,30,60,D,W,M.
    /// </summary>
    public async Task<IReadOnlyList<PriceChartPoint>> GetStockCandlesAsync(
        string symbol,
        string resolution,
        long fromUnixInclusive,
        long toUnixInclusive,
        CancellationToken cancellationToken = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        resolution = resolution.Trim();
        var url =
            $"https://finnhub.io/api/v1/stock/candle?symbol={Uri.EscapeDataString(symbol)}" +
            $"&resolution={Uri.EscapeDataString(resolution)}" +
            $"&from={fromUnixInclusive}&to={toUnixInclusive}" +
            $"&token={Uri.EscapeDataString(_apiKey)}";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("s", out var status) || status.GetString() != "ok")
            return Array.Empty<PriceChartPoint>();

        if (!root.TryGetProperty("t", out var tArr) || tArr.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("c", out var cArr) || cArr.ValueKind != JsonValueKind.Array)
            return Array.Empty<PriceChartPoint>();

        var n = Math.Min(tArr.GetArrayLength(), cArr.GetArrayLength());
        if (n == 0)
            return Array.Empty<PriceChartPoint>();

        var list = new List<PriceChartPoint>(n);
        for (var i = 0; i < n; i++)
        {
            var te = tArr[i];
            var ce = cArr[i];
            if (te.ValueKind != JsonValueKind.Number || ce.ValueKind != JsonValueKind.Number)
                continue;

            var ts = te.GetInt64();
            var close = ce.GetDecimal();
            if (close <= 0)
                continue;

            list.Add(new PriceChartPoint(DateTimeOffset.FromUnixTimeSeconds(ts).UtcDateTime, close));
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
