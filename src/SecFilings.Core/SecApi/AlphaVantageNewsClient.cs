using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SecFilings.Core.Persistence;

namespace SecFilings.Core.SecApi;

/// <summary>Noticias vía Alpha Vantage <c>NEWS_SENTIMENT</c> (cuota diaria limitada en plan gratuito).</summary>
public sealed class AlphaVantageNewsClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private bool _disposed;

    public AlphaVantageNewsClient(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("API key requerida.", nameof(apiKey));

        _apiKey = apiKey.Trim();
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    public async Task<IReadOnlyList<CompanyNewsItem>> FetchNewsForTickerAsync(
        int watchlistCompanyId,
        string ticker,
        DateOnly minDate,
        CancellationToken cancellationToken = default)
    {
        ticker = ticker.Trim().ToUpperInvariant();
        var url =
            "https://www.alphavantage.co/query?function=NEWS_SENTIMENT" +
            $"&tickers={Uri.EscapeDataString(ticker)}" +
            $"&apikey={Uri.EscapeDataString(_apiKey)}" +
            "&limit=50";

        using var resp = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("Note", out var note) && note.ValueKind == JsonValueKind.String)
            return Array.Empty<CompanyNewsItem>();

        if (root.TryGetProperty("Information", out var info) && info.ValueKind == JsonValueKind.String)
            return Array.Empty<CompanyNewsItem>();

        if (!root.TryGetProperty("feed", out var feed) || feed.ValueKind != JsonValueKind.Array)
            return Array.Empty<CompanyNewsItem>();

        var now = DateTime.UtcNow;
        var list = new List<CompanyNewsItem>();
        foreach (var item in feed.EnumerateArray())
        {
            if (!item.TryGetProperty("title", out var tEl) || tEl.ValueKind != JsonValueKind.String)
                continue;

            var title = tEl.GetString() ?? "";
            if (title.Length == 0)
                continue;

            if (title.Length > 512)
                title = title[..512];

            if (!item.TryGetProperty("url", out var uEl) || uEl.ValueKind != JsonValueKind.String)
                continue;

            var link = uEl.GetString() ?? "";
            if (link.Length == 0 || link.Length > 2048)
                continue;

            DateTime publishedUtc = now;
            if (item.TryGetProperty("time_published", out var tpEl) &&
                tpEl.ValueKind == JsonValueKind.String &&
                TryParseAlphaTime(tpEl.GetString(), out var parsed))
                publishedUtc = parsed;

            var newsDate = DateOnly.FromDateTime(publishedUtc);
            if (newsDate < minDate)
                continue;

            string? summary = null;
            if (item.TryGetProperty("summary", out var sEl) && sEl.ValueKind == JsonValueKind.String)
            {
                summary = sEl.GetString();
                if (summary != null && summary.Length > 4096)
                    summary = summary[..4096];
            }

            var dedup = "av:" + UrlDedupHash(link);
            list.Add(new CompanyNewsItem
            {
                WatchlistCompanyId = watchlistCompanyId,
                NewsDate = newsDate,
                PublishedAtUtc = publishedUtc,
                Title = title,
                Summary = summary,
                Url = link,
                ApiSource = "AlphaVantage",
                DedupKey = dedup.Length > 128 ? dedup[..128] : dedup,
                FetchedAtUtc = now,
            });
        }

        return list;
    }

    private static bool TryParseAlphaTime(string? s, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrEmpty(s) || s.Length < 15)
            return false;

        // YYYYMMDDTHHmmss
        if (!int.TryParse(s.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) ||
            !int.TryParse(s.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mo) ||
            !int.TryParse(s.AsSpan(6, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var d) ||
            !int.TryParse(s.AsSpan(9, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var h) ||
            !int.TryParse(s.AsSpan(11, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mi) ||
            !int.TryParse(s.AsSpan(13, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var sec))
            return false;

        try
        {
            utc = new DateTime(y, mo, d, h, mi, sec, DateTimeKind.Utc);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string UrlDedupHash(string url)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..32];
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
    }
}
