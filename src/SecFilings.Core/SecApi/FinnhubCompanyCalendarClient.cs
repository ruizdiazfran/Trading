using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using SecFilings.Core.Calendar;

namespace SecFilings.Core.SecApi;

/// <summary>
/// Calendario de resultados, dividendos y splits vía Finnhub (requiere API key gratuita).
/// </summary>
public sealed class FinnhubCompanyCalendarClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private bool _disposed;

    public FinnhubCompanyCalendarClient(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("Finnhub API key requerida.", nameof(apiKey));

        _apiKey = apiKey.Trim();
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(1) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    public async Task<(IReadOnlyList<CompanyCalendarEvent> Events, string? Warning, int HttpRequestsMade)> GetEventsAsync(
        string symbol,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(symbol))
            throw new ArgumentException("Ticker vacío.", nameof(symbol));

        if (to < from)
            (from, to) = (to, from);

        symbol = symbol.Trim().ToUpperInvariant();
        var fromS = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toS = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var key = Uri.EscapeDataString(_apiKey);

        var list = new List<CompanyCalendarEvent>();
        var warnings = new List<string>();
        var httpCalls = 0;
        Action tick = () => httpCalls++;

        try
        {
            list.AddRange(await ParseEarningsAsync(symbol, fromS, toS, key, tick, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            warnings.Add($"Resultados: {ex.Message}");
        }

        try
        {
            list.AddRange(await ParseDividendsAsync(symbol, fromS, toS, key, tick, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            warnings.Add($"Dividendos: {ex.Message}");
        }

        try
        {
            list.AddRange(await ParseSplitsAsync(symbol, fromS, toS, key, tick, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            warnings.Add($"Splits: {ex.Message}");
        }

        list.Sort(static (a, b) =>
        {
            var c = a.EventDate.CompareTo(b.EventDate);
            if (c != 0)
                return c;

            c = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
            if (c != 0)
                return c;

            return string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });

        var warn = warnings.Count > 0 ? string.Join(" · ", warnings) : null;
        return (list, warn, httpCalls);
    }

    private async Task<List<CompanyCalendarEvent>> ParseEarningsAsync(
        string symbol,
        string fromS,
        string toS,
        string keyEscaped,
        Action? countHttp,
        CancellationToken ct)
    {
        var url =
            $"https://finnhub.io/api/v1/calendar/earnings?from={fromS}&to={toS}&symbol={Uri.EscapeDataString(symbol)}&token={keyEscaped}";
        using var doc = await GetJsonDocumentAsync(url, ct, countHttp).ConfigureAwait(false);
        var list = new List<CompanyCalendarEvent>();
        if (!doc.RootElement.TryGetProperty("earningsCalendar", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in arr.EnumerateArray())
        {
            if (!el.TryGetProperty("date", out var dateEl))
                continue;

            if (!DateOnly.TryParse(dateEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                continue;

            var q = el.TryGetProperty("quarter", out var qEl) && qEl.ValueKind == JsonValueKind.Number
                ? qEl.GetInt32().ToString(CultureInfo.InvariantCulture)
                : "?";
            var y = el.TryGetProperty("year", out var yEl) && yEl.ValueKind == JsonValueKind.Number
                ? yEl.GetInt32().ToString(CultureInfo.InvariantCulture)
                : "?";
            var hour = el.TryGetProperty("hour", out var hEl) ? hEl.GetString()?.Trim() : null;
            var hourNote = hour switch
            {
                "bmo" => "Antes de la apertura",
                "amc" => "Tras el cierre",
                _ => hour,
            };

            var epsEst = FormatMaybeNumber(el, "epsEstimate");
            var revEst = FormatMaybeNumber(el, "revenueEstimate");

            var notesParts = new List<string>();
            if (!string.IsNullOrEmpty(hourNote))
                notesParts.Add(hourNote!);
            if (epsEst is not null)
                notesParts.Add($"EPS est. {epsEst}");
            if (revEst is not null)
                notesParts.Add($"Ingresos est. {revEst}");

            list.Add(new CompanyCalendarEvent
            {
                EventDate = d,
                Category = "Resultados",
                Title = $"Trimestre {q} {y}",
                Notes = notesParts.Count > 0 ? string.Join(" · ", notesParts) : null,
            });
        }

        return list;
    }

    private async Task<List<CompanyCalendarEvent>> ParseDividendsAsync(
        string symbol,
        string fromS,
        string toS,
        string keyEscaped,
        Action? countHttp,
        CancellationToken ct)
    {
        var url =
            $"https://finnhub.io/api/v1/stock/dividend2?symbol={Uri.EscapeDataString(symbol)}&from={fromS}&to={toS}&token={keyEscaped}";
        using var doc = await GetJsonDocumentAsync(url, ct, countHttp).ConfigureAwait(false);
        var list = new List<CompanyCalendarEvent>();
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in root.EnumerateArray())
        {
            if (!el.TryGetProperty("date", out var dateEl))
                continue;

            if (!DateOnly.TryParse(dateEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                continue;

            var amount = el.TryGetProperty("amount", out var aEl) && aEl.ValueKind == JsonValueKind.Number
                ? aEl.GetDecimal().ToString("0.####", CultureInfo.InvariantCulture)
                : "?";
            var pay = el.TryGetProperty("payDate", out var pEl) ? pEl.GetString() : null;
            var currency = el.TryGetProperty("currency", out var cEl) ? cEl.GetString() : null;

            var notes = new List<string> { $"{amount} {currency ?? "USD"}" };
            if (!string.IsNullOrWhiteSpace(pay))
                notes.Add($"Pago {pay}");

            list.Add(new CompanyCalendarEvent
            {
                EventDate = d,
                Category = "Dividendo",
                Title = $"Dividendo {amount} {currency ?? "USD"}",
                Notes = string.Join(" · ", notes),
            });
        }

        return list;
    }

    private async Task<List<CompanyCalendarEvent>> ParseSplitsAsync(
        string symbol,
        string fromS,
        string toS,
        string keyEscaped,
        Action? countHttp,
        CancellationToken ct)
    {
        var url =
            $"https://finnhub.io/api/v1/stock/split?symbol={Uri.EscapeDataString(symbol)}&from={fromS}&to={toS}&token={keyEscaped}";
        using var doc = await GetJsonDocumentAsync(url, ct, countHttp).ConfigureAwait(false);
        var list = new List<CompanyCalendarEvent>();
        if (!doc.RootElement.TryGetProperty("data", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in arr.EnumerateArray())
        {
            if (!el.TryGetProperty("date", out var dateEl))
                continue;

            if (!DateOnly.TryParse(dateEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                continue;

            var fromF = el.TryGetProperty("fromFactor", out var ff) && ff.ValueKind == JsonValueKind.Number
                ? ff.GetDecimal()
                : 1;
            var toF = el.TryGetProperty("toFactor", out var tf) && tf.ValueKind == JsonValueKind.Number
                ? tf.GetDecimal()
                : 1;

            list.Add(new CompanyCalendarEvent
            {
                EventDate = d,
                Category = "Split",
                Title = $"Split {fromF}:{toF}",
                Notes = null,
            });
        }

        return list;
    }

    private async Task<JsonDocument> GetJsonDocumentAsync(string url, CancellationToken ct, Action? onHttpRequestCompleted = null)
    {
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        onHttpRequestCompleted?.Invoke();
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"{(int)resp.StatusCode}: {body.Trim()}");

        return JsonDocument.Parse(body);
    }

    private static string? FormatMaybeNumber(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var p) || p.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;

        return p.ValueKind switch
        {
            JsonValueKind.Number => p.GetDecimal().ToString("0.##", CultureInfo.InvariantCulture),
            JsonValueKind.String => string.IsNullOrWhiteSpace(p.GetString()) ? null : p.GetString(),
            _ => null,
        };
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
    }
}
