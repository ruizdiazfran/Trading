using System.Globalization;
using System.Text.Json;

namespace SecFilings.Core.SecApi;

internal static class SubmissionJsonParser
{
    public static ParsedSubmissions Parse(Stream utf8Json)
    {
        using var doc = JsonDocument.Parse(utf8Json);
        var root = doc.RootElement;

        var rawCik = ReadCikRaw(root);
        var cik10 = CikFormat.NormalizeTo10Digits(rawCik);

        var entityName = root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
            ? nameEl.GetString() ?? ""
            : "";

        if (!root.TryGetProperty("filings", out var filings) ||
            filings.ValueKind != JsonValueKind.Object ||
            !filings.TryGetProperty("recent", out var recent) ||
            recent.ValueKind != JsonValueKind.Object)
        {
            return new ParsedSubmissions(cik10, entityName, Array.Empty<RecentSubmissionRow>());
        }

        var accession = ReadStringList(recent, "accessionNumber");
        var filingDates = ReadStringList(recent, "filingDate");
        var reportDates = ReadStringList(recent, "reportDate");
        var accepted = ReadStringList(recent, "acceptanceDateTime");
        var forms = ReadStringList(recent, "form");
        var primaryDocs = ReadStringList(recent, "primaryDocument");
        var primaryDesc = ReadStringList(recent, "primaryDocDescription");

        var count = new[]
        {
            accession.Count,
            filingDates.Count,
            forms.Count,
        }.Min();

        var rows = new List<RecentSubmissionRow>(count);
        for (var i = 0; i < count; i++)
        {
            var acc = accession[i];
            var fd = filingDates[i];
            if (string.IsNullOrWhiteSpace(acc) || string.IsNullOrWhiteSpace(fd))
                continue;

            var form = i < forms.Count ? forms[i] ?? "" : "";
            if (string.IsNullOrWhiteSpace(form))
                continue;

            DateOnly? reportDate = null;
            if (i < reportDates.Count && DateOnly.TryParse(reportDates[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var rd))
                reportDate = rd;

            DateTime? acceptedUtc = null;
            if (i < accepted.Count &&
                DateTimeOffset.TryParse(
                    accepted[i],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var dto))
            {
                acceptedUtc = dto.UtcDateTime;
            }

            rows.Add(new RecentSubmissionRow
            {
                AccessionNumber = acc.Trim(),
                FilingDate = DateOnly.Parse(fd, CultureInfo.InvariantCulture),
                ReportDate = reportDate,
                AcceptedAtUtc = acceptedUtc,
                Form = form.Trim(),
                PrimaryDocument = i < primaryDocs.Count ? NullIfEmpty(primaryDocs[i]) : null,
                PrimaryDocDescription = i < primaryDesc.Count ? NullIfEmpty(primaryDesc[i]) : null,
            });
        }

        return new ParsedSubmissions(cik10, entityName, rows);
    }

    private static string ReadCikRaw(JsonElement root)
    {
        if (!root.TryGetProperty("cik", out var cikEl))
            return "";

        return cikEl.ValueKind switch
        {
            JsonValueKind.String => cikEl.GetString() ?? "",
            JsonValueKind.Number => cikEl.GetInt64().ToString(CultureInfo.InvariantCulture),
            _ => cikEl.ToString(),
        };
    }

    private static List<string?> ReadStringList(JsonElement recent, string name)
    {
        if (!recent.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return new List<string?>();

        var list = new List<string?>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                list.Add(item.GetString());
            else if (item.ValueKind == JsonValueKind.Null)
                list.Add(null);
            else
                list.Add(item.ToString());
        }

        return list;
    }

    private static string? NullIfEmpty(string? s)
    {
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}
