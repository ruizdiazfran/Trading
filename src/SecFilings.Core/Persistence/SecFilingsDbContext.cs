using Microsoft.EntityFrameworkCore;

namespace SecFilings.Core.Persistence;

public sealed class SecFilingsDbContext : DbContext
{
    public SecFilingsDbContext(DbContextOptions<SecFilingsDbContext> options)
        : base(options)
    {
    }

    public DbSet<WatchlistCompany> WatchlistCompanies => Set<WatchlistCompany>();

    public DbSet<FilingRecord> FilingRecords => Set<FilingRecord>();

    public DbSet<FilingAnalysis> FilingAnalyses => Set<FilingAnalysis>();

    public DbSet<FilingAnalysisChatMessage> FilingAnalysisChatMessages => Set<FilingAnalysisChatMessage>();

    public DbSet<CompanyImportantDate> CompanyImportantDates => Set<CompanyImportantDate>();

    public DbSet<CompanyNewsItem> CompanyNewsItems => Set<CompanyNewsItem>();

    public DbSet<NewsAnalysis> NewsAnalyses => Set<NewsAnalysis>();

    public DbSet<NewsAnalysisChatMessage> NewsAnalysisChatMessages => Set<NewsAnalysisChatMessage>();

    public DbSet<NewsSummaryChatMessage> NewsSummaryChatMessages => Set<NewsSummaryChatMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WatchlistCompany>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Cik).IsRequired().HasMaxLength(10);
            e.Property(x => x.DisplayName).IsRequired().HasMaxLength(256);
            e.Property(x => x.Ticker).HasMaxLength(32);
            e.Property(x => x.IsEnabled).HasDefaultValue(true);
            e.HasIndex(x => x.Cik)
                .IsUnique()
                .HasFilter("\"DeletedAtUtc\" IS NULL");
        });

        modelBuilder.Entity<FilingRecord>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.AccessionNumber).IsRequired().HasMaxLength(32);
            e.Property(x => x.Form).IsRequired().HasMaxLength(32);
            e.Property(x => x.PrimaryDocument).HasMaxLength(512);
            e.Property(x => x.PrimaryDocDescription).HasMaxLength(512);
            e.Property(x => x.ViewerUrl).IsRequired().HasMaxLength(512);
            e.Property(x => x.IsFavorite).HasDefaultValue(false);
            e.HasIndex(x => new { x.WatchlistCompanyId, x.AccessionNumber }).IsUnique();
            e.HasOne(x => x.Company)
                .WithMany(c => c.Filings)
                .HasForeignKey(x => x.WatchlistCompanyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FilingAnalysis>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ResultText).IsRequired();
            e.Property(x => x.Model).HasMaxLength(128);
            e.HasIndex(x => new { x.FilingRecordId, x.CreatedAtUtc });
            e.HasOne(x => x.Filing)
                .WithMany(f => f.Analyses)
                .HasForeignKey(x => x.FilingRecordId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FilingAnalysisChatMessage>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Content).IsRequired();
            e.Property(x => x.Model).HasMaxLength(128);
            e.HasIndex(x => new { x.FilingRecordId, x.Lens, x.CreatedAtUtc });
            e.HasOne(x => x.Filing)
                .WithMany(f => f.ChatMessages)
                .HasForeignKey(x => x.FilingRecordId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompanyImportantDate>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Category).IsRequired().HasMaxLength(64);
            e.Property(x => x.Title).IsRequired().HasMaxLength(512);
            e.Property(x => x.Notes).HasMaxLength(200_000);
            e.Property(x => x.Source).IsRequired().HasMaxLength(32);
            e.Property(x => x.SourceUrl).HasMaxLength(2048);
            e.Property(x => x.IsFavorite).HasDefaultValue(false);
            e.HasIndex(x => new { x.WatchlistCompanyId, x.EventDate, x.Category, x.Title, x.Source }).IsUnique();
            e.HasOne(x => x.Company)
                .WithMany(c => c.ImportantDates)
                .HasForeignKey(x => x.WatchlistCompanyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompanyNewsItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).IsRequired().HasMaxLength(512);
            e.Property(x => x.Summary).HasMaxLength(4096);
            e.Property(x => x.Url).IsRequired().HasMaxLength(2048);
            e.Property(x => x.ApiSource).IsRequired().HasMaxLength(32);
            e.Property(x => x.DedupKey).IsRequired().HasMaxLength(128);
            e.Property(x => x.ScrapeLastError).HasMaxLength(512);
            e.Property(x => x.IsFavorite).HasDefaultValue(false);
            e.HasIndex(x => new { x.WatchlistCompanyId, x.DedupKey }).IsUnique();
            e.HasOne(x => x.Company)
                .WithMany(c => c.NewsItems)
                .HasForeignKey(x => x.WatchlistCompanyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NewsAnalysis>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ResultText).IsRequired();
            e.Property(x => x.Model).HasMaxLength(128);
            e.HasIndex(x => new { x.CompanyNewsItemId, x.CreatedAtUtc });
            e.HasOne(x => x.NewsItem)
                .WithMany(n => n.Analyses)
                .HasForeignKey(x => x.CompanyNewsItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NewsAnalysisChatMessage>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Content).IsRequired();
            e.Property(x => x.Model).HasMaxLength(128);
            e.HasIndex(x => new { x.CompanyNewsItemId, x.Lens, x.CreatedAtUtc });
            e.HasOne(x => x.NewsItem)
                .WithMany(n => n.ChatMessages)
                .HasForeignKey(x => x.CompanyNewsItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NewsSummaryChatMessage>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Content).IsRequired();
            e.Property(x => x.Model).HasMaxLength(128);
            e.HasIndex(x => new { x.CompanyNewsItemId, x.CreatedAtUtc });
            e.HasOne(x => x.NewsItem)
                .WithMany(n => n.SummaryChatMessages)
                .HasForeignKey(x => x.CompanyNewsItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
