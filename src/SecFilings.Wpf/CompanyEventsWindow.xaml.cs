using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SecFilings.Core;
using SecFilings.Core.Calendar;
using SecFilings.Core.Configuration;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;
using SecFilings.Core.Services;

namespace SecFilings.Wpf;

public partial class CompanyEventsWindow : Window
{
    private const int MaxFinnhubHttpCallsPerLoad = 3;

    private readonly MainWindow _mainWindow;
    private readonly IConfiguration _configuration;
    private readonly ObservableCollection<CompanyCalendarEvent> _events = new();
    private readonly ICollectionView _view;

    public CompanyEventsWindow(MainWindow mainWindow)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        _configuration = mainWindow.Configuration;
        _view = CollectionViewSource.GetDefaultView(_events);
        _view.Filter = EventsFilter;
        EventsGrid.ItemsSource = _view;
        Loaded += CompanyEventsWindow_OnLoaded;
        Closed += (_, _) => FinnhubDailyUsageStore.PersistedUsageChanged -= OnFinnhubUsageChanged;
    }

    private void CompanyEventsWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        FinnhubDailyUsageStore.PersistedUsageChanged += OnFinnhubUsageChanged;
        FromDatePicker.SelectedDate = DateTime.Today;
        ToDatePicker.SelectedDate = DateTime.Today.AddDays(120);
        RefreshFinnhubQuotaDisplay();
        _ = LoadCompaniesAsync();
    }

    private void OnFinnhubUsageChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(RefreshFinnhubQuotaDisplay);
    }

    private void FinnhubQuotaSettings_OnClick(object sender, RoutedEventArgs e)
    {
        var w = new SettingsWindow(_mainWindow, initialTabIndex: 2) { Owner = this };
        w.ShowDialog();
        RefreshFinnhubQuotaDisplay();
    }

    private void RefreshFinnhubQuotaDisplay()
    {
        var store = FinnhubDailyUsageStore.LoadOrCreate();
        store.RollIfNewLocalDay();
        FinnhubQuotaText.Text =
            $"{store.CountToday} / {store.DailyLimit} peticiones · restantes {store.RemainingToday} (día local {store.LastLocalDate})";
    }

    private async Task LoadCompaniesAsync()
    {
        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);
            await new DataRetentionService().PurgeSoftDeletedCompaniesAsync(db).ConfigureAwait(true);

            var list = await db.WatchlistCompanies
                .AsNoTracking()
                .Where(c => c.IsEnabled && c.DeletedAtUtc == null)
                .OrderBy(c => c.DisplayName)
                .Select(c => new CompanyPickVm
                {
                    Id = c.Id,
                    DisplayName = c.DisplayName,
                    Ticker = c.Ticker,
                })
                .ToListAsync()
                .ConfigureAwait(true);

            CompanyCombo.ItemsSource = list;
            if (list.Count > 0)
                CompanyCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Empresas", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool EventsFilter(object obj)
    {
        if (obj is not CompanyCalendarEvent ev)
            return false;

        var q = FilterTextBox.Text.Trim();
        if (string.IsNullOrEmpty(q))
            return true;

        var inv = CultureInfo.InvariantCulture;
        var dateStr = ev.EventDate.ToString("yyyy-MM-dd", inv);
        return ev.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
               || ev.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
               || (ev.Notes?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
               || dateStr.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void FilterTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _view.Refresh();
    }

    private async void CompanyCombo_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await RefreshEventsFromDatabaseAsync().ConfigureAwait(true);
    }

    private async void DateRange_OnSelectedDateChanged(object sender, SelectionChangedEventArgs e)
    {
        await RefreshEventsFromDatabaseAsync().ConfigureAwait(true);
    }

    private async Task RefreshEventsFromDatabaseAsync()
    {
        if (CompanyCombo.SelectedItem is not CompanyPickVm pick)
        {
            _events.Clear();
            StatusText.Text = "";
            return;
        }

        var fromDt = FromDatePicker.SelectedDate ?? DateTime.Today;
        var toDt = ToDatePicker.SelectedDate ?? DateTime.Today.AddDays(120);
        var from = DateOnly.FromDateTime(fromDt);
        var to = DateOnly.FromDateTime(toDt);
        if (to < from)
            (from, to) = (to, from);

        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);
            var sync = new CompanyImportantDateSyncService();
            var rows = await sync.LoadFromDatabaseAsync(db, pick.Id, from, to).ConfigureAwait(true);

            _events.Clear();
            foreach (var x in rows)
                _events.Add(x);

            StatusText.Text =
                $"{rows.Count} evento(s) guardados en base de datos ({from:yyyy-MM-dd} … {to:yyyy-MM-dd}).";
        }
        catch (Exception ex)
        {
            _events.Clear();
            StatusText.Text = "Error al leer fechas guardadas.";
            MessageBox.Show(this, ex.Message, "Base de datos", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void LoadEvents_OnClick(object sender, RoutedEventArgs e)
    {
        if (CompanyCombo.SelectedItem is not CompanyPickVm pick)
        {
            MessageBox.Show(this, "Selecciona una empresa.", "Eventos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(pick.Ticker))
        {
            MessageBox.Show(this,
                "Esta empresa no tiene ticker. Ábrelo desde «Gestionar lista de empresas» y guarda un símbolo (p. ej. AAPL) para consultar Finnhub.",
                "Eventos",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var finnhub = _configuration.GetSection(FinnhubOptions.SectionName).Get<FinnhubOptions>()
                      ?? new FinnhubOptions();

        if (string.IsNullOrWhiteSpace(finnhub.ApiKey))
        {
            MessageBox.Show(this,
                "Falta Finnhub:ApiKey.\n\n" +
                "1) Crea una cuenta gratuita en https://finnhub.io/register\n" +
                "2) Copia el token y configúralo:\n" +
                "   dotnet user-secrets set \"Finnhub:ApiKey\" \"tu_token\"\n" +
                "   o en appsettings.local.json: \"Finnhub\": { \"ApiKey\": \"...\" }",
                "Finnhub",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var fromDt = FromDatePicker.SelectedDate ?? DateTime.Today;
        var toDt = ToDatePicker.SelectedDate ?? DateTime.Today.AddDays(120);
        var from = DateOnly.FromDateTime(fromDt);
        var to = DateOnly.FromDateTime(toDt);
        if (to < from)
            (from, to) = (to, from);

        var usage = FinnhubDailyUsageStore.LoadOrCreate();
        usage.RollIfNewLocalDay();
        if (!usage.CanConsume(MaxFinnhubHttpCallsPerLoad, out var quotaMsg))
        {
            MessageBox.Show(this, quotaMsg, "Cuota Finnhub", MessageBoxButton.OK, MessageBoxImage.Information);
            RefreshFinnhubQuotaDisplay();
            return;
        }

        LoadButton.IsEnabled = false;
        StatusText.Text = "Descargando…";

        try
        {
            using var client = new FinnhubCompanyCalendarClient(finnhub.ApiKey);
            var (items, warning, httpMade) = await client
                .GetEventsAsync(pick.Ticker!, from, to)
                .ConfigureAwait(true);

            usage.Consume(httpMade);
            RefreshFinnhubQuotaDisplay();

            await using (var db = OpenDb())
            {
                await db.Database.MigrateAsync().ConfigureAwait(true);
                var sync = new CompanyImportantDateSyncService();
                await sync.ReplaceFinnhubRangeAsync(db, pick.Id, from, to, items).ConfigureAwait(true);
            }

            _events.Clear();
            foreach (var x in items)
                _events.Add(x);

            var msg = $"{items.Count} evento(s). Guardado en base de datos.";
            if (httpMade > 0)
                msg += $" · {httpMade} petición(es) API.";
            if (!string.IsNullOrWhiteSpace(warning))
                msg += " Aviso: " + warning;

            StatusText.Text = msg;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Error.";
            MessageBox.Show(this, ex.Message, "Finnhub", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            LoadButton.IsEnabled = true;
        }
    }

    private void SearchSelected_OnClick(object sender, RoutedEventArgs e)
    {
        if (CompanyCombo.SelectedItem is not CompanyPickVm pick)
        {
            MessageBox.Show(this, "Selecciona una empresa.", "Buscar", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var selected = EventsGrid.SelectedItems.Cast<CompanyCalendarEvent>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this,
                "Selecciona una o más filas en la tabla (Ctrl+clic para varias).",
                "Buscar",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        const int maxTabs = 5;
        var toOpen = selected.Take(maxTabs).ToList();
        if (selected.Count > maxTabs)
        {
            MessageBox.Show(this,
                $"Hay {selected.Count} filas seleccionadas; se abrirán solo las primeras {maxTabs} pestañas.",
                "Buscar",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        foreach (var ev in toOpen)
        {
            var q = $"{pick.DisplayName} {ev.EventDate:yyyy-MM-dd} {ev.Category} {ev.Title} SEC EDGAR filing";
            var url = "https://www.google.com/search?q=" + Uri.EscapeDataString(q);
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
    }

    private sealed class CompanyPickVm
    {
        public int Id { get; init; }

        public string DisplayName { get; init; } = "";

        public string? Ticker { get; init; }

        public string Caption =>
            string.IsNullOrWhiteSpace(Ticker) ? DisplayName : $"{DisplayName} ({Ticker})";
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
