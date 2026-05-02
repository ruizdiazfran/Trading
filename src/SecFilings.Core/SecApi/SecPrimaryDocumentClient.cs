namespace SecFilings.Core.SecApi;

/// <summary>Descarga el documento principal desde sec.gov (requiere User-Agent identificable).</summary>
public sealed class SecPrimaryDocumentClient : IDisposable
{
    private readonly HttpClient _http;

    public SecPrimaryDocumentClient(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            throw new ArgumentException("User-Agent requerido.", nameof(userAgent));

        _http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(3),
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
    }

    public async Task<(byte[] Content, string? ContentType)> DownloadAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await _http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var ct = response.Content.Headers.ContentType?.MediaType;
        return (bytes, ct);
    }

    public void Dispose() => _http.Dispose();
}
