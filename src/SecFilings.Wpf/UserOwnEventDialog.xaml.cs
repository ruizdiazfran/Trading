using System.Windows;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Logging;
using SecFilings.Core.Persistence;

namespace SecFilings.Wpf;

public partial class UserOwnEventDialog : Window
{
    private sealed record CompanyPick(int Id, string DisplayName);

    private readonly int? _presetWatchlistCompanyId;
    private readonly int? _editingExistingId;

    public UserOwnEventDialog(
        int? presetWatchlistCompanyId,
        string? presetCompanyDisplayName,
        DateOnly defaultDate,
        string? defaultTitle,
        string? defaultNotes,
        string? sourceUrl,
        int? editingExistingId = null)
    {
        _presetWatchlistCompanyId = presetWatchlistCompanyId;
        _editingExistingId = editingExistingId;
        InitializeComponent();

        if (editingExistingId is > 0)
            Title = "Editar evento propio";

        EventDatePicker.SelectedDate = defaultDate.ToDateTime(TimeOnly.MinValue);
        TitleText.Text = defaultTitle ?? "";
        NotesText.Text = defaultNotes ?? "";
        SourceUrlText.Text = sourceUrl ?? "";

        if (presetWatchlistCompanyId is > 0 && !string.IsNullOrWhiteSpace(presetCompanyDisplayName))
        {
            CompanyCombo.Visibility = Visibility.Collapsed;
            CompanyReadonlyText.Visibility = Visibility.Visible;
            CompanyReadonlyText.Text = presetCompanyDisplayName;
        }
        else
        {
            CompanyReadonlyText.Visibility = Visibility.Collapsed;
            Loaded += UserOwnEventDialog_OnLoaded;
        }
    }

    private async void UserOwnEventDialog_OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= UserOwnEventDialog_OnLoaded;
        try
        {
            await using var db = OpenDb();
            var list = await db.WatchlistCompanies
                .AsNoTracking()
                .Where(c => c.IsEnabled && c.DeletedAtUtc == null)
                .OrderBy(c => c.DisplayName)
                .Select(c => new CompanyPick(c.Id, c.DisplayName))
                .ToListAsync()
                .ConfigureAwait(true);

            CompanyCombo.ItemsSource = list;
            if (list.Count > 0)
                CompanyCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("UserOwnEventDialog.OnLoaded", ex);
            MessageBox.Show(this, ex.Message, "Empresas", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void Save_OnClick(object sender, RoutedEventArgs e)
    {
        var title = TitleText.Text.Trim();
        if (string.IsNullOrEmpty(title))
        {
            MessageBox.Show(this, "Indica un título.", "Validación", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (EventDatePicker.SelectedDate is null)
        {
            MessageBox.Show(this, "Indica una fecha.", "Validación", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var eventDate = DateOnly.FromDateTime(EventDatePicker.SelectedDate.Value);

        int companyId;
        if (_presetWatchlistCompanyId is > 0)
        {
            companyId = _presetWatchlistCompanyId.Value;
        }
        else
        {
            if (CompanyCombo.SelectedItem is not CompanyPick pick)
            {
                MessageBox.Show(this, "Selecciona una empresa.", "Validación", MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            companyId = pick.Id;
        }

        var notes = NotesText.Text.Trim();
        var url = SourceUrlText.Text.Trim();

        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);

            if (_editingExistingId is int editId)
            {
                var entity = await db.CompanyImportantDates
                    .FirstOrDefaultAsync(x => x.Id == editId)
                    .ConfigureAwait(true);
                if (entity is null)
                {
                    MessageBox.Show(this, "El evento ya no existe.", "Calendario", MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                if (!entity.IsUserOwned || entity.Source != "Propio")
                {
                    MessageBox.Show(this, "Este evento no se puede editar aquí.", "Calendario", MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                entity.EventDate = eventDate;
                entity.Title = title;
                entity.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes;
                entity.SourceUrl = string.IsNullOrWhiteSpace(url) ? null : url;
                entity.FetchedAtUtc = DateTime.UtcNow;
            }
            else
            {
                db.CompanyImportantDates.Add(new CompanyImportantDate
                {
                    WatchlistCompanyId = companyId,
                    EventDate = eventDate,
                    Category = "Propio",
                    Title = title,
                    Notes = string.IsNullOrWhiteSpace(notes) ? null : notes,
                    Source = "Propio",
                    IsUserOwned = true,
                    SourceUrl = string.IsNullOrWhiteSpace(url) ? null : url,
                    FetchedAtUtc = DateTime.UtcNow,
                });
            }

            await db.SaveChangesAsync().ConfigureAwait(true);
            DialogResult = true;
            Close();
        }
        catch (DbUpdateException ex)
        {
            SecFilingsLog.Error("UserOwnEventDialog.Save (duplicado o FK)", ex);
            MessageBox.Show(this,
                "No se pudo guardar (¿ya existe un evento idéntico mismo día, título y origen «Propio»?).\n\n" + ex.Message,
                "Calendario",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("UserOwnEventDialog.Save", ex);
            MessageBox.Show(this, ex.Message, "Calendario", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static SecFilingsDbContext OpenDb()
    {
        SecFilingsPaths.EnsureAppFolder();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={SecFilingsPaths.GetDatabasePath()}")
            .Options;
        return new SecFilingsDbContext(options);
    }
}
