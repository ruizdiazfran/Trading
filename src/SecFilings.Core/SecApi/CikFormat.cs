using System.Globalization;

namespace SecFilings.Core.SecApi;

public static class CikFormat
{
    public static string NormalizeTo10Digits(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("CIK vacío.", nameof(raw));

        var s = raw.Trim();
        if (!long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var num) || num <= 0)
            throw new FormatException($"CIK inválido: {raw}");

        return num.ToString("D10", CultureInfo.InvariantCulture);
    }

    public static string ToNumericString(string cik10)
    {
        var n = NormalizeTo10Digits(cik10);
        return long.Parse(n, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    }

    public static string BuildViewerUrl(string cik10, string accessionNumber)
    {
        var cikNum = ToNumericString(cik10);
        return
            $"https://www.sec.gov/cgi-bin/viewer?action=view&cik={cikNum}&accession_number={Uri.EscapeDataString(accessionNumber)}&xbrl_type=v";
    }
}
