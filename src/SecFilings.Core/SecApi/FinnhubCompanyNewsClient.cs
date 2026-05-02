using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using SecFilings.Core.Persistence;

namespace SecFilings.Core.SecApi;

public sealed class FinnhubCompanyNewsClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private bool _disposed;

    public FinnhubCompanyNewsClient(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("API key requerida.", nameof(apiKey));

        _apiKey = apiKey.Trim();
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    public async Task<IReadOnlyList<CompanyNewsItem>> FetchNewsAsync(
        int watchlistCompanyId,
        string symbol,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        if (to < from)
            (from, to) = (to, from);

        symbol = symbol.Trim().ToUpperInvariant();
        var fromS = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toS = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var url =
            $"https://finnhub.io/api/v1/company-news?symbol={Uri.EscapeDataString(symbol)}" +
            $"&from={Uri.EscapeDataString(fromS)}&to={Uri.EscapeDataString(toS)}" +
            $"&token={Uri.EscapeDataString(_apiKey)}";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return Array.Empty<CompanyNewsItem>();

        var now = DateTime.UtcNow;
        var list = new List<CompanyNewsItem>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (!el.TryGetProperty("id", out var idEl))
                continue;

            var idKey = idEl.ValueKind switch
            {
                JsonValueKind.Number => idEl.GetRawText(),
                JsonValueKind.String => idEl.GetString() ?? "",
                _ => "",
            };

            if (idKey.Length == 0)
                continue;
            if (!el.TryGetProperty("headline", out var headEl) || headEl.ValueKind != JsonValueKind.String)
                continue;

            var title = headEl.GetString() ?? "";
            if (title.Length == 0)
                continue;

            if (title.Length > 512)
                title = title[..512];

            if (!el.TryGetProperty("url", out var urlEl) || urlEl.ValueKind != JsonValueKind.String)
                continue;

            var link = urlEl.GetString() ?? "";
            if (link.Length == 0 || link.Length > 2048)
                continue;

            DateTime publishedUtc;
            if (el.TryGetProperty("datetime", out var dtEl) && dtEl.ValueKind == JsonValueKind.Number)
                publishedUtc = DateTimeOffset.FromUnixTimeSeconds(dtEl.GetInt64()).UtcDateTime;
            else
                publishedUtc = now;

            var newsDate = DateOnly.FromDateTime(publishedUtc);

            string? summary = null;
            if (el.TryGetProperty("summary", out var sumEl) && sumEl.ValueKind == JsonValueKind.String)
            {
                summary = sumEl.GetString();
                if (summary != null && summary.Length > 4096)
                    summary = summary[..4096];
            }

            list.Add(new CompanyNewsItem
            {
                WatchlistCompanyId = watchlistCompanyId,
                NewsDate = newsDate,
                PublishedAtUtc = publishedUtc,
                Title = title,
                Summary = summary,
                Url = link,
                ApiSource = "Finnhub",
                DedupKey = DedupTruncate($"fh:{idKey}", 128),
                FetchedAtUtc = now,
            });
        }

        return list;
    }

    private static string DedupTruncate(string s, int max)
    {
        if (s.Length <= max)
            return s;

        return s[..max];
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
    }
}
