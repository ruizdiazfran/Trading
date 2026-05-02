namespace SecFilings.Core.SecApi;

public sealed class ParsedSubmissions
{
    public ParsedSubmissions(string cik10, string entityName, IReadOnlyList<RecentSubmissionRow> recent)
    {
        Cik10 = cik10;
        EntityName = entityName;
        Recent = recent;
    }

    public string Cik10 { get; }

    public string EntityName { get; }

    public IReadOnlyList<RecentSubmissionRow> Recent { get; }
}

public sealed class RecentSubmissionRow
{
    public required string AccessionNumber { get; init; }

    public required DateOnly FilingDate { get; init; }

    public DateOnly? ReportDate { get; init; }

    public DateTime? AcceptedAtUtc { get; init; }

    public required string Form { get; init; }

    public string? PrimaryDocument { get; init; }

    public string? PrimaryDocDescription { get; init; }
}
