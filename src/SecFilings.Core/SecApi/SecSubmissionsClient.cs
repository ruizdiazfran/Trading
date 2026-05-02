namespace SecFilings.Core.SecApi;

public sealed class SecSubmissionsClient : IDisposable
{
    private readonly HttpClient _http;

    public SecSubmissionsClient(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            throw new ArgumentException("User-Agent requerido (política SEC).", nameof(userAgent));

        _http = new HttpClient
        {
            BaseAddress = new Uri("https://data.sec.gov/"),
            Timeout = TimeSpan.FromMinutes(2),
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    }

    public async Task<ParsedSubmissions> GetSubmissionsAsync(string cik10, CancellationToken cancellationToken)
    {
        var normalized = CikFormat.NormalizeTo10Digits(cik10);
        var path = $"submissions/CIK{normalized}.json";

        using var response = await _http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return SubmissionJsonParser.Parse(stream);
    }

    public void Dispose() => _http.Dispose();
}
