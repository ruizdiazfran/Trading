using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;
using SecFilings.Core.Services;

namespace SecFilings.Wpf;

public partial class WatchlistWindow : Window
{
    private readonly string _userAgent;
    private readonly ObservableCollection<WatchlistEditVm> _rows = new();

    public WatchlistWindow(string userAgent)
    {
        InitializeComponent();
        _userAgent = userAgent;
        CompaniesGrid.ItemsSource = _rows;
        Loaded += (_, _) => _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = OpenDb();
        await db.Database.MigrateAsync().ConfigureAwait(true);
        await new DataRetentionService().PurgeSoftDeletedCompaniesAsync(db).ConfigureAwait(true);
        var list = await db.WatchlistCompanies
            .AsNoTracking()
            .Where(c => c.DeletedAtUtc == null)
            .OrderBy(c => c.DisplayName)
            .Select(c => new WatchlistEditVm
            {
                Id = c.Id,
                Cik = c.Cik,
                DisplayName = c.DisplayName,
                Ticker = c.Ticker,
                IsEnabled = c.IsEnabled,
            })
            .ToListAsync()
            .ConfigureAwait(true);

        _rows.Clear();
        foreach (var x in list)
            _rows.Add(x);
    }

    private async void Save_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await using var db = OpenDb();
            foreach (var vm in _rows)
            {
                var entity = await db.WatchlistCompanies.FirstAsync(c => c.Id == vm.Id).ConfigureAwait(true);
                entity.IsEnabled = vm.IsEnabled;
                entity.DisplayName = vm.DisplayName.Trim();
                entity.Ticker = string.IsNullOrWhiteSpace(vm.Ticker) ? null : vm.Ticker.Trim();
            }

            await db.SaveChangesAsync().ConfigureAwait(true);
            MessageBox.Show(this, "Cambios guardados.", "Empresas", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Guardar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void AddCompany_OnClick(object sender, RoutedEventArgs e)
    {
        var dlg = new AddCompanyDialog(_userAgent) { Owner = this };
        if (dlg.ShowDialog() != true)
            return;

        try
        {
            var cik10 = CikFormat.NormalizeTo10Digits(dlg.ResultCik10!);
            await using var db = OpenDb();
            var existing = await db.WatchlistCompanies.FirstOrDefaultAsync(c => c.Cik == cik10).ConfigureAwait(true);
            if (existing is { DeletedAtUtc: null })
            {
                MessageBox.Show(this, "Ese CIK ya está en la lista.", "Añadir", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (existing is not null)
            {
                existing.DeletedAtUtc = null;
                existing.DisplayName = dlg.ResultDisplayName!.Trim();
                existing.Ticker = string.IsNullOrWhiteSpace(dlg.ResultTicker) ? null : dlg.ResultTicker.Trim();
                existing.IsEnabled = true;
            }
            else
            {
                db.WatchlistCompanies.Add(new WatchlistCompany
                {
                    Cik = cik10,
                    DisplayName = dlg.ResultDisplayName!.Trim(),
                    Ticker = string.IsNullOrWhiteSpace(dlg.ResultTicker) ? null : dlg.ResultTicker.Trim(),
                    IsEnabled = true,
                    DeletedAtUtc = null,
                });
            }

            await db.SaveChangesAsync().ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Añadir", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void RemoveRow_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not WatchlistEditVm vm)
            return;

        if (MessageBox.Show(this,
                $"¿Dar de baja «{vm.DisplayName}» (CIK {vm.Cik})? Dejará de sincronizarse. Los datos se conservan; pasados 6 meses se borrarán de forma permanente de este equipo.",
                "Confirmar",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            await using var db = OpenDb();
            var entity = await db.WatchlistCompanies.FirstAsync(c => c.Id == vm.Id).ConfigureAwait(true);
            entity.DeletedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync().ConfigureAwait(true);
            _rows.Remove(vm);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Quitar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Close_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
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
