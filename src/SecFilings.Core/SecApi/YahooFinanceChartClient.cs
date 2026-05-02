using System.Net.Http;
using System.Text.Json;
using SecFilings.Core.Market;

namespace SecFilings.Core.SecApi;

/// <summary>
/// OHLC vía el endpoint público de gráficos de Yahoo Finance (sin clave; puede cambiar o limitar por IP).
/// </summary>
public sealed class YahooFinanceChartClient : IDisposable
{
    private readonly HttpClient _http;
    private bool _disposed;

    public YahooFinanceChartClient()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(35) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
        _http.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
    }

    /// <summary>
    /// Símbolo como en Yahoo (p. ej. GLOB, AAPL, SAN.MC). Se escapa en la URL.
    /// </summary>
    public async Task<IReadOnlyList<OhlcCandle>> GetOhlcAsync(
        string yahooSymbol,
        QuoteChartTimeRange range,
        CancellationToken cancellationToken = default)
    {
        yahooSymbol = yahooSymbol.Trim();
        if (yahooSymbol.Length == 0)
            return Array.Empty<OhlcCandle>();

        var (rangeParam, intervalParam) = range switch
        {
            QuoteChartTimeRange.OneDay => ("5d", "15m"),
            QuoteChartTimeRange.OneWeek => ("1mo", "1d"),
            QuoteChartTimeRange.OneMonth => ("1mo", "1d"),
            QuoteChartTimeRange.ThreeMonths => ("3mo", "1d"),
            _ => ("1mo", "1d"),
        };

        var path = Uri.EscapeDataString(yahooSymbol);
        var url =
            $"https://query1.finance.yahoo.com/v8/finance/chart/{path}" +
            $"?range={rangeParam}&interval={intervalParam}";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ParseChartJson(json);
    }

    private static IReadOnlyList<OhlcCandle> ParseChartJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("chart", out var chart))
            return Array.Empty<OhlcCandle>();

        if (chart.TryGetProperty("error", out var errNode) &&
            errNode.ValueKind is JsonValueKind.Object or JsonValueKind.String)
            return Array.Empty<OhlcCandle>();

        if (!chart.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array ||
            results.GetArrayLength() == 0)
            return Array.Empty<OhlcCandle>();

        var block = results[0];
        if (!block.TryGetProperty("timestamp", out var tsArr) || tsArr.ValueKind != JsonValueKind.Array)
            return Array.Empty<OhlcCandle>();

        if (!block.TryGetProperty("indicators", out var ind) ||
            !ind.TryGetProperty("quote", out var quotes) ||
            quotes.ValueKind != JsonValueKind.Array ||
            quotes.GetArrayLength() == 0)
            return Array.Empty<OhlcCandle>();

        var q0 = quotes[0];
        if (!q0.TryGetProperty("open", out var openArr) ||
            !q0.TryGetProperty("high", out var highArr) ||
            !q0.TryGetProperty("low", out var lowArr) ||
            !q0.TryGetProperty("close", out var closeArr))
            return Array.Empty<OhlcCandle>();

        var n = tsArr.GetArrayLength();
        var list = new List<OhlcCandle>(n);
        for (var i = 0; i < n; i++)
        {
            if (tsArr[i].ValueKind != JsonValueKind.Number)
                continue;

            var unix = tsArr[i].GetInt64();
            if (!TryDecimalAt(closeArr, i, out var close) || close <= 0)
                continue;

            if (!TryDecimalAt(openArr, i, out var open) || open <= 0)
                open = close;
            if (!TryDecimalAt(highArr, i, out var high) || high <= 0)
                high = Math.Max(open, close);
            if (!TryDecimalAt(lowArr, i, out var low) || low <= 0)
                low = Math.Min(open, close);

            if (high < low)
                (high, low) = (low, high);

            var utc = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
            list.Add(new OhlcCandle(utc, open, high, low, close));
        }

        list.Sort((a, b) => a.UtcDateTime.CompareTo(b.UtcDateTime));
        return list;
    }

    private static bool TryDecimalAt(JsonElement array, int index, out decimal d)
    {
        d = 0;
        if (array.ValueKind != JsonValueKind.Array || index >= array.GetArrayLength())
            return false;

        var el = array[index];
        if (el.ValueKind == JsonValueKind.Null)
            return false;

        if (el.ValueKind != JsonValueKind.Number)
            return false;

        d = el.GetDecimal();
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
    }
}
