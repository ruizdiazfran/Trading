using System.Globalization;
using System.Text.Json;

namespace SecFilings.Core.SecApi;

/// <summary>
/// Descarga y busca en el listado público de la SEC (company_tickers.json).
/// Fuente: https://www.sec.gov/files/company_tickers.json
/// </summary>
public sealed class SecCompanyTickerDirectory : IDisposable
{
    public const string TickerJsonUrl = "https://www.sec.gov/files/company_tickers.json";

    private readonly HttpClient _http;
    private IReadOnlyList<TickerEntry>? _entries;

    public SecCompanyTickerDirectory(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            throw new ArgumentException("User-Agent requerido (política SEC).", nameof(userAgent));

        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_entries is not null)
            return;

        using var response = await _http.GetAsync(TickerJsonUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

        var list = new List<TickerEntry>(capacity: 16_000);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object)
                continue;

            var o = prop.Value;
            if (!o.TryGetProperty("cik_str", out var cikEl))
                continue;

            long cikNum = cikEl.ValueKind switch
            {
                JsonValueKind.Number => cikEl.GetInt64(),
                JsonValueKind.String => long.TryParse(cikEl.GetString(), out var n) ? n : 0,
                _ => 0,
            };

            if (cikNum <= 0)
                continue;

            var ticker = o.TryGetProperty("ticker", out var t) && t.ValueKind == JsonValueKind.String
                ? t.GetString() ?? ""
                : "";
            var title = o.TryGetProperty("title", out var ti) && ti.ValueKind == JsonValueKind.String
                ? ti.GetString() ?? ""
                : "";

            list.Add(new TickerEntry(CikFormat.NormalizeTo10Digits(cikNum.ToString(CultureInfo.InvariantCulture)), ticker.Trim(), title.Trim()));
        }

        _entries = list;
    }

    /// <summary>Búsqueda por ticker exacto o por texto contenido en el nombre (insensible a mayúsculas).</summary>
    public IReadOnlyList<TickerEntry> Search(string query, int maxResults = 40)
    {
        if (_entries is null)
            throw new InvalidOperationException("Llama primero a EnsureLoadedAsync.");

        if (string.IsNullOrWhiteSpace(query))
            return Array.Empty<TickerEntry>();

        var q = query.Trim();
        var qLower = q.ToLowerInvariant();

        var exactTicker = _entries
            .Where(e => string.Equals(e.Ticker, q, StringComparison.OrdinalIgnoreCase))
            .Take(maxResults)
            .ToList();

        if (exactTicker.Count > 0)
            return exactTicker;

        return _entries
            .Where(e =>
                e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(e.Ticker) && e.Ticker.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .Take(maxResults)
            .ToList();
    }

    public void Dispose() => _http.Dispose();
}

public readonly record struct TickerEntry(string Cik10, string Ticker, string Title);
