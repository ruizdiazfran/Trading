using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SecFilings.Core;
using SecFilings.Core.Configuration;
using SecFilings.Core.Persistence;
using SecFilings.Core.Logging;
using SecFilings.Core.Analysis;
using SecFilings.Core.Market;
using SecFilings.Core.Services;

namespace SecFilings.Wpf;

public partial class MainWindow : Window
{
    private IConfiguration _configuration;

    private readonly List<FilingRowView> _filingsGridAllRows = new();

    private readonly HashSet<int> _batchSelectedFilingIds = new();

    private bool _suppressGridFiltersChanged;

    private MarketOverviewSnapshot? _lastMarketOverview;

    /// <summary>Configuración efectiva (tras guardar en Configuración se actualiza con <see cref="ReloadConfiguration"/>).</summary>
    internal IConfiguration Configuration => _configuration;

    public MainWindow()
    {
        InitializeComponent();
        try
        {
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/SecFilings.ico", UriKind.Absolute));
        }
        catch
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "SecFilings.ico");
            if (File.Exists(path))
            {
                Icon = BitmapFrame.Create(new Uri(path, UriKind.Absolute));
            }
        }

        _configuration = BuildConfiguration();
        if (FavoriteFilterCombo.Items.Count == 0)
        {
            _suppressGridFiltersChanged = true;
            try
            {
                FavoriteFilterCombo.Items.Add("Todos");
                FavoriteFilterCombo.Items.Add("Solo favoritos");
                FavoriteFilterCombo.Items.Add("No favoritos");
                FavoriteFilterCombo.SelectedIndex = 0;
            }
            finally
            {
                _suppressGridFiltersChanged = false;
            }
        }

        AppTheme.ThemeChanged += OnAppThemeChanged;
        Closed += (_, _) => AppTheme.ThemeChanged -= OnAppThemeChanged;
        Loaded += async (_, _) =>
        {
            SyncThemeMenuChecks();
            await LoadGridAsync().ConfigureAwait(true);
        };
        UpdateSyncAndFinnhubLine(null);
        UpdateMultiAnalysisButtonEnabled();
    }

    private void OnAppThemeChanged(object? sender, EventArgs e)
    {
        SyncThemeMenuChecks();
        FilingsGrid.Items.Refresh();
        _ = FilingsCalendar.RefreshAsync();
        if (_lastMarketOverview is { } s)
            ApplyMarketOverview(s);
    }

    private void SyncThemeMenuChecks()
    {
        ThemeLightMenuItem.IsChecked = !AppTheme.IsDark;
        ThemeDarkMenuItem.IsChecked = AppTheme.IsDark;
    }

    private void ThemeLight_OnClick(object sender, RoutedEventArgs e) => AppTheme.SetDark(false);

    private void ThemeDark_OnClick(object sender, RoutedEventArgs e) => AppTheme.SetDark(true);

    private static Brush ThemeResourceBrush(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) is Brush br ? br : fallback;

    private static IConfiguration BuildConfiguration() =>
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true)
            .AddEnvironmentVariables()
            .AddUserSecrets<App>()
            .Build();

    internal void ReloadConfiguration() => _configuration = BuildConfiguration();

    private void ViewLog_OnClick(object sender, RoutedEventArgs e)
    {
        var w = new LogViewerWindow { Owner = this };
        w.Show();
    }

    private void OpenLogsFolder_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = SecFilingsLog.GetLogsDirectory();
            Process.Start(new ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("MainWindow.OpenLogsFolder", ex);
            MessageBox.Show(this, ex.Message, "Registros", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ManageWatchlist_OnClick(object sender, RoutedEventArgs e)
    {
        var ua = ReadUserAgentOrNull();
        if (ua is null)
            return;

        var dlg = new WatchlistWindow(ua) { Owner = this };
        dlg.ShowDialog();
        _ = LoadGridAsync();
    }

    private void CompanyEvents_OnClick(object sender, RoutedEventArgs e)
    {
        var w = new CompanyEventsWindow(this) { Owner = this };
        w.Show();
    }

    private void Settings_OnClick(object sender, RoutedEventArgs e)
    {
        var w = new SettingsWindow(this) { Owner = this };
        w.ShowDialog();
    }

    private async void RefreshButton_OnClick(object sender, RoutedEventArgs e)
    {
        await LoadGridAsync();
    }

    private async void SyncButton_OnClick(object sender, RoutedEventArgs e)
    {
        var ua = ReadUserAgentOrNull();
        if (ua is null)
            return;

        SyncButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        StatusText.Text = "Sincronizando con sec.gov…";

        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);
            await new DataRetentionService().PurgeSoftDeletedCompaniesAsync(db).ConfigureAwait(true);
            await new WatchlistBootstrap(db).EnsureDefaultCompaniesAsync().ConfigureAwait(true);

            using var client = new SecFilings.Core.SecApi.SecSubmissionsClient(ua);
            var sync = new FilingSyncService(db, client);
            var result = await sync.SyncAllAsync().ConfigureAwait(true);
            SecSyncStatePersistence.SaveLastSyncUtc(DateTime.UtcNow);
            StatusText.Text = $"Sincronizado: {result.NewFilings} nuevos envíos ({result.CompaniesProcessed} empresas).";
            UpdateSyncAndFinnhubLine(null);
            await LoadGridAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Error en la sincronización.";
            MessageBox.Show(this, ex.Message, "Sincronización", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SyncButton.IsEnabled = true;
            RefreshButton.IsEnabled = true;
        }
    }

    private void BatchAnalysisCheck_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.DataContext is not FilingRowView row || row.Id <= 0 || row.IsNewsRow ||
            row.IsImportantDate)
            return;

        var on = _batchSelectedFilingIds.Contains(row.Id);
        if (cb.IsChecked != on)
            cb.IsChecked = on;
    }

    private void BatchAnalysisCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.DataContext is not FilingRowView row || row.Id <= 0 || row.IsNewsRow ||
            row.IsImportantDate)
            return;

        if (cb.IsChecked == true)
            _batchSelectedFilingIds.Add(row.Id);
        else
            _batchSelectedFilingIds.Remove(row.Id);

        UpdateMultiAnalysisButtonEnabled();
    }

    private void UpdateMultiAnalysisButtonEnabled()
    {
        if (MultiAnalysisButton is null)
            return;

        MultiAnalysisButton.IsEnabled = _batchSelectedFilingIds.Count >= 2;
    }

    private void MultiAnalysisButton_OnClick(object sender, RoutedEventArgs e)
    {
        var ua = ReadUserAgentOrNull();
        if (ua is null)
            return;

        var anthropic = _configuration.GetSection(AnthropicOptions.SectionName).Get<AnthropicOptions>()
                        ?? new AnthropicOptions();
        if (string.IsNullOrWhiteSpace(anthropic.ApiKey))
        {
            MessageBox.Show(this,
                "Configura Anthropic:ApiKey para el análisis con Claude.",
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var list = _filingsGridAllRows
            .Where(r => r.Id > 0 && !r.IsNewsRow && !r.IsImportantDate && _batchSelectedFilingIds.Contains(r.Id))
            .OrderByDescending(r => r.FilingDate)
            .ThenByDescending(r => r.AccessionNumber)
            .ToList();

        if (list.Count < 2)
        {
            MessageBox.Show(this,
                "Marca al menos dos envíos SEC en la primera columna (casillas). Las noticias y eventos no se pueden incluir.",
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dlg = new MultiFilingAnalysisWindow(list, ua, anthropic) { Owner = this };
        dlg.ShowDialog();
    }

    private void AnalyzeButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not FilingRowView row ||
            row.IsImportantDate || row.IsNewsRow)
            return;

        OpenAnalysisForRow(row, null);
    }

    private void NewsSummarize_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not FilingRowView row || !row.IsNewsRow)
            return;

        OpenNewsSummaryForRow(row);
    }

    internal void RefreshFilingsGridAsync() => _ = LoadGridAsync();

    private void AddUserOwnEvent_OnClick(object sender, RoutedEventArgs e)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var dlg = new UserOwnEventDialog(null, null, today, "", null, null) { Owner = this };
        if (dlg.ShowDialog() == true)
            _ = LoadGridAsync();
    }

    private void AnalysisIconA_OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FilingRowView row || row.IsImportantDate ||
            row.IsNewsRow ||
            !row.HasAnalysisA)
            return;

        e.Handled = true;
        OpenAnalysisForRow(row, AnalysisLens.Investor);
    }

    private void AnalysisIconB_OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FilingRowView row || row.IsImportantDate ||
            row.IsNewsRow ||
            !row.HasAnalysisB)
            return;

        e.Handled = true;
        OpenAnalysisForRow(row, AnalysisLens.Risk);
    }

    private void AbColumnPlaceholder_OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FilingRowView row || !row.IsNewsRow ||
            (!row.HasNewsSummary && !row.IsNewsLeida))
            return;

        e.Handled = true;
        OpenNewsSummaryForRow(row);
    }

    private async void FavoriteStar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.DataContext is not FilingRowView row)
            return;

        try
        {
            await using var db = OpenDb();
            if (row.IsNewsRow && row.CompanyNewsItemId > 0)
            {
                var n = await db.CompanyNewsItems.FindAsync(row.CompanyNewsItemId).ConfigureAwait(true);
                if (n != null)
                {
                    n.IsFavorite = !n.IsFavorite;
                    await db.SaveChangesAsync().ConfigureAwait(true);
                }
            }
            else if (row.IsImportantDate && row.ImportantDateId > 0)
            {
                var d = await db.CompanyImportantDates.FindAsync(row.ImportantDateId).ConfigureAwait(true);
                if (d != null)
                {
                    d.IsFavorite = !d.IsFavorite;
                    await db.SaveChangesAsync().ConfigureAwait(true);
                }
            }
            else if (!row.IsNewsRow && !row.IsImportantDate && row.Id > 0)
            {
                var f = await db.FilingRecords.FindAsync(row.Id).ConfigureAwait(true);
                if (f != null)
                {
                    f.IsFavorite = !f.IsFavorite;
                    await db.SaveChangesAsync().ConfigureAwait(true);
                }
            }
            else
                return;

            await LoadGridAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("MainWindow.FavoriteStar_OnMouseLeftButtonDown", ex);
            MessageBox.Show(this, ex.Message, "Favorito", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void FilingsCalendar_OnCalendarMarkMouseEnter(object sender, CalendarMarkEventArgs e)
    {
        var row = FindRowForCalendarMark(e);
        if (row is null)
            return;

        EnsureRowVisibleInFilteredGrid(row);
        FilingsGrid.SelectedItem = row;
        FilingsGrid.ScrollIntoView(row);
    }

    private async void FilingsCalendar_OnCalendarMarkClick(object sender, CalendarMarkEventArgs e)
    {
        if (e.CompanyNewsItemId > 0)
        {
            var nRow = FindNewsRowInGrid(e.CompanyNewsItemId);
            if (nRow is not null)
            {
                EnsureRowVisibleInFilteredGrid(nRow);
                FilingsGrid.SelectedItem = nRow;
                FilingsGrid.ScrollIntoView(nRow);
            }

            return;
        }

        if (e.ImportantDateId > 0)
        {
            var evRow = FindImportantDateInGrid(e.ImportantDateId);
            if (evRow is not null)
            {
                EnsureRowVisibleInFilteredGrid(evRow);
                FilingsGrid.SelectedItem = evRow;
                FilingsGrid.ScrollIntoView(evRow);
            }

            return;
        }

        if (e.FilingRecordId <= 0)
            return;

        var row = FindFilingRowInGrid(e.FilingRecordId);
        if (row is null)
            row = await LoadFilingRowViewByIdAsync(e.FilingRecordId).ConfigureAwait(true);

        if (row is null)
        {
            MessageBox.Show(this,
                "No se encontró el envío o la empresa está desactivada.",
                "Calendario",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenAnalysisForRow(row, null);
    }

    private void OpenNewsSummaryForRow(FilingRowView row)
    {
        if (!row.IsNewsRow || row.CompanyNewsItemId <= 0)
            return;

        var anthropic = _configuration.GetSection(AnthropicOptions.SectionName).Get<AnthropicOptions>()
                        ?? new AnthropicOptions();

        var httpUa = ReadHttpUserAgentForArticleFetch();
        var dlg = new NewsSummaryWindow(row, anthropic, httpUa) { Owner = this };
        dlg.ShowDialog();
        _ = LoadGridAsync();
    }

    private void OpenAnalysisForRow(FilingRowView row, AnalysisLens? initialLens)
    {
        if (row.IsImportantDate || row.IsNewsRow)
            return;

        var ua = ReadUserAgentOrNull();
        if (ua is null)
            return;

        var anthropic = _configuration.GetSection(AnthropicOptions.SectionName).Get<AnthropicOptions>()
                        ?? new AnthropicOptions();

        if (string.IsNullOrWhiteSpace(anthropic.ApiKey))
        {
            MessageBox.Show(this,
                "Falta Anthropic:ApiKey.\n\n" +
                "Opciones seguras (no subir a GitHub):\n" +
                "• User Secrets (desde la carpeta del proyecto WPF):\n" +
                "  dotnet user-secrets set \"Anthropic:ApiKey\" \"sk-ant-api03-...\"\n" +
                "• Variable de entorno de usuario: ANTHROPIC__ApiKey\n" +
                "• Archivo appsettings.local.json junto al .exe (ya está en .gitignore)\n\n" +
                "En appsettings.json del repo deja ApiKey vacío.",
                "Claude / Anthropic",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(row.PrimaryDocument))
        {
            MessageBox.Show(this,
                "Este envío no tiene documento principal en la base de datos. Pulsa «Sincronizar ahora» o abre el enlace en sec.gov.",
                "Análisis",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dlg = new AnalysisWindow(row, ua, anthropic, initialLens) { Owner = this };
        dlg.ShowDialog();
        _ = LoadGridAsync();
    }

    private static bool GridRowSameIdentity(FilingRowView? a, FilingRowView? b)
    {
        if (a is null || b is null)
            return false;
        if (a.IsNewsRow && b.IsNewsRow)
            return a.CompanyNewsItemId == b.CompanyNewsItemId;
        if (a.IsImportantDate && b.IsImportantDate)
            return a.ImportantDateId == b.ImportantDateId;
        if (!a.IsNewsRow && !a.IsImportantDate && !b.IsNewsRow && !b.IsImportantDate)
            return a.Id == b.Id && a.Id > 0;
        return false;
    }

    private bool RowIsInCurrentGridItems(FilingRowView row)
    {
        if (FilingsGrid.ItemsSource is not IEnumerable<FilingRowView> visible)
            return false;

        return visible.Any(v => GridRowSameIdentity(v, row));
    }

    private void EnsureRowVisibleInFilteredGrid(FilingRowView row)
    {
        if (RowIsInCurrentGridItems(row))
            return;

        _suppressGridFiltersChanged = true;
        try
        {
            FormFilterCombo.SelectedIndex = 0;
            FavoriteFilterCombo.SelectedIndex = 0;
        }
        finally
        {
            _suppressGridFiltersChanged = false;
        }

        ApplyGridFiltersToGrid();
    }

    private IEnumerable<FilingRowView> EnumerateGridRowsForLookup()
    {
        if (_filingsGridAllRows.Count > 0)
            return _filingsGridAllRows;

        return FilingsGrid.ItemsSource as IEnumerable<FilingRowView> ?? Enumerable.Empty<FilingRowView>();
    }

    private FilingRowView? FindFilingRowInGrid(int filingId)
    {
        return EnumerateGridRowsForLookup().FirstOrDefault(r => !r.IsImportantDate && r.Id == filingId);
    }

    private FilingRowView? FindImportantDateInGrid(int importantDateId)
    {
        return EnumerateGridRowsForLookup()
            .FirstOrDefault(r => r.IsImportantDate && r.ImportantDateId == importantDateId);
    }

    private FilingRowView? FindNewsRowInGrid(int companyNewsItemId)
    {
        return EnumerateGridRowsForLookup()
            .FirstOrDefault(r => r.IsNewsRow && r.CompanyNewsItemId == companyNewsItemId);
    }

    private FilingRowView? FindRowForCalendarMark(CalendarMarkEventArgs e)
    {
        if (e.CompanyNewsItemId > 0)
            return FindNewsRowInGrid(e.CompanyNewsItemId);

        if (e.FilingRecordId > 0)
            return FindFilingRowInGrid(e.FilingRecordId);

        if (e.ImportantDateId > 0)
            return FindImportantDateInGrid(e.ImportantDateId);

        return null;
    }

    private void RebuildFormFilterComboAndApplyRows()
    {
        _suppressGridFiltersChanged = true;
        try
        {
            var prev = FormFilterCombo.SelectedItem as string;
            FormFilterCombo.Items.Clear();
            FormFilterCombo.Items.Add("Todos");
            foreach (var f in _filingsGridAllRows.Select(r => r.Form).Distinct()
                         .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                FormFilterCombo.Items.Add(f);

            if (!string.IsNullOrEmpty(prev))
            {
                foreach (var o in FormFilterCombo.Items)
                {
                    if (o is string s && s == prev)
                    {
                        FormFilterCombo.SelectedItem = o;
                        break;
                    }
                }
            }

            if (FormFilterCombo.SelectedIndex < 0)
                FormFilterCombo.SelectedIndex = 0;
        }
        finally
        {
            _suppressGridFiltersChanged = false;
        }

        ApplyGridFiltersToGrid();
    }

    private void ApplyGridFiltersToGrid()
    {
        if (_filingsGridAllRows.Count == 0)
        {
            FilingsGrid.ItemsSource = null;
            return;
        }

        IEnumerable<FilingRowView> q = _filingsGridAllRows;

        if (FormFilterCombo.SelectedItem is string formSel && formSel != "Todos")
            q = q.Where(r => string.Equals(r.Form, formSel, StringComparison.Ordinal));

        if (FavoriteFilterCombo.SelectedItem is string favSel)
        {
            if (favSel == "Solo favoritos")
                q = q.Where(r => r.IsFavorite);
            else if (favSel == "No favoritos")
                q = q.Where(r => !r.IsFavorite);
        }

        FilingsGrid.ItemsSource = q.ToList();
    }

    private void FormFilterCombo_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressGridFiltersChanged)
            return;

        ApplyGridFiltersToGrid();
    }

    private void FavoriteFilterCombo_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressGridFiltersChanged)
            return;

        ApplyGridFiltersToGrid();
    }

    private void UpdateSyncAndFinnhubLine(FinnhubDailyUsageStore? fhUsage)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var secUtc = SecSyncStatePersistence.TryGetLastSyncUtc();
        var secPart = secUtc is { } u
            ? $"Últ. sync SEC: {TimeZoneInfo.ConvertTimeFromUtc(u, TimeZoneInfo.Local):yyyy-MM-dd HH:mm} (local)"
            : "Últ. sync SEC: —";

        var fh = fhUsage ?? FinnhubDailyUsageStore.LoadOrCreate();
        fh.RollIfNewLocalDay();
        var quotaPart = $"Finnhub hoy: {fh.CountToday.ToString("N0", es)} / {fh.DailyLimit.ToString("N0", es)}";

        SyncAndQuotaLineText.Text = $"{secPart} · {quotaPart}";
    }

    private async Task<FilingRowView?> LoadFilingRowViewByIdAsync(int id)
    {
        await using var db = OpenDb();
        return await db.FilingRecords
            .AsNoTracking()
            .Where(f =>
                f.Id == id &&
                f.Company.IsEnabled &&
                f.Company.DeletedAtUtc == null)
            .Select(f => new FilingRowView
            {
                Id = f.Id,
                IsImportantDate = false,
                ImportantDateId = 0,
                IsNewsRow = false,
                CompanyNewsItemId = 0,
                RowKindSort = 0,
                Cik10 = f.Company.Cik,
                FilingDate = f.FilingDate,
                Form = f.Form,
                CompanyName = f.Company.DisplayName,
                PrimaryDocDescription = f.PrimaryDocDescription ?? "",
                AccessionNumber = f.AccessionNumber,
                PrimaryDocument = f.PrimaryDocument,
                ViewerUrl = f.ViewerUrl,
                NewsHeadline = "",
                NewsSummaryRaw = "",
                HasAnalysisA = f.Analyses.Any(a => a.Lens == (int)AnalysisLens.Investor),
                HasAnalysisB = f.Analyses.Any(a => a.Lens == (int)AnalysisLens.Risk),
                IsUserOwnedEvent = false,
                IsFavorite = f.IsFavorite,
                WatchlistCompanyId = f.WatchlistCompanyId,
            })
            .FirstOrDefaultAsync()
            .ConfigureAwait(true);
    }

    private async Task LoadGridAsync()
    {
        StatusText.Text = "Cargando…";
        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);
            await new DataRetentionService().PurgeSoftDeletedCompaniesAsync(db).ConfigureAwait(true);
            await new WatchlistBootstrap(db).EnsureDefaultCompaniesAsync().ConfigureAwait(true);

            var filingFrom = DateOnly.FromDateTime(DateTime.Today.AddDays(-30));
            var eventFrom = filingFrom;
            var eventTo = DateOnly.FromDateTime(DateTime.Today.AddDays(365));
            var newsTo = DateOnly.FromDateTime(DateTime.UtcNow.Date);

            var fhKeyNews = _configuration["Finnhub:ApiKey"];
            var avKeyNews = _configuration["AlphaVantage:ApiKey"];
            var maxNewsCompanies = _configuration.GetValue("MarketQuotes:MaxEquitySymbols", 20);
            var fhUsageNews = FinnhubDailyUsageStore.LoadOrCreate();
            fhUsageNews.RollIfNewLocalDay();
            await new CompanyNewsSyncService()
                .SyncForWatchlistAsync(db, filingFrom, newsTo, maxNewsCompanies, fhKeyNews, avKeyNews, fhUsageNews)
                .ConfigureAwait(true);

            var filingRows = await db.FilingRecords
                .AsNoTracking()
                .Where(f =>
                    f.FilingDate >= filingFrom &&
                    f.Company.IsEnabled &&
                    f.Company.DeletedAtUtc == null)
                .OrderByDescending(f => f.FilingDate)
                .ThenByDescending(f => f.AccessionNumber)
                .Select(f => new FilingRowView
                {
                    Id = f.Id,
                    IsImportantDate = false,
                    ImportantDateId = 0,
                    IsNewsRow = false,
                    CompanyNewsItemId = 0,
                    RowKindSort = 0,
                    Cik10 = f.Company.Cik,
                    FilingDate = f.FilingDate,
                    Form = f.Form,
                    CompanyName = f.Company.DisplayName,
                    PrimaryDocDescription = f.PrimaryDocDescription ?? "",
                    AccessionNumber = f.AccessionNumber,
                    PrimaryDocument = f.PrimaryDocument,
                    ViewerUrl = f.ViewerUrl,
                    NewsHeadline = "",
                    NewsSummaryRaw = "",
                    HasAnalysisA = f.Analyses.Any(a => a.Lens == (int)AnalysisLens.Investor),
                    HasAnalysisB = f.Analyses.Any(a => a.Lens == (int)AnalysisLens.Risk),
                    IsUserOwnedEvent = false,
                    IsFavorite = f.IsFavorite,
                    WatchlistCompanyId = f.WatchlistCompanyId,
                })
                .ToListAsync()
                .ConfigureAwait(true);

            var currentSecFilingIds = new HashSet<int>(filingRows.Select(r => r.Id));
            _batchSelectedFilingIds.RemoveWhere(id => !currentSecFilingIds.Contains(id));

            var newsRowsRaw = await db.CompanyNewsItems
                .AsNoTracking()
                .Where(n =>
                    n.NewsDate >= filingFrom &&
                    n.Company.IsEnabled &&
                    n.Company.DeletedAtUtc == null)
                .OrderByDescending(n => n.PublishedAtUtc)
                .Select(n => new
                {
                    n.Id,
                    n.NewsDate,
                    n.Title,
                    n.Summary,
                    n.Url,
                    n.ApiSource,
                    n.IsFavorite,
                    HasNewsSummary = n.SummaryChatMessages.Any(m => !m.IsUser),
                    IsNewsLeida = n.SummaryViewedAtUtc != null &&
                                  n.GeneratedSummarySpanish != null &&
                                  n.GeneratedSummarySpanish != "",
                    CompanyName = n.Company.DisplayName,
                })
                .ToListAsync()
                .ConfigureAwait(true);

            var eventRowsRaw = await db.CompanyImportantDates
                .AsNoTracking()
                .Where(d =>
                    d.EventDate >= eventFrom &&
                    d.EventDate <= eventTo &&
                    d.Company.IsEnabled &&
                    d.Company.DeletedAtUtc == null)
                .Select(d => new
                {
                    d.Id,
                    d.EventDate,
                    d.Category,
                    d.Title,
                    d.Notes,
                    d.SourceUrl,
                    d.IsUserOwned,
                    d.IsFavorite,
                    d.WatchlistCompanyId,
                    CompanyName = d.Company.DisplayName,
                })
                .ToListAsync()
                .ConfigureAwait(true);

            var eventRows = eventRowsRaw
                .Select(d =>
                {
                    var desc = string.IsNullOrWhiteSpace(d.Notes)
                        ? d.Title
                        : $"{d.Title} · {d.Notes}";
                    if (desc.Length > 500)
                        desc = desc[..497] + "…";

                    return new FilingRowView
                    {
                        Id = 0,
                        IsImportantDate = true,
                        ImportantDateId = d.Id,
                        IsNewsRow = false,
                        CompanyNewsItemId = 0,
                        RowKindSort = 2,
                        Cik10 = "",
                        FilingDate = d.EventDate,
                        Form = d.Category,
                        CompanyName = d.CompanyName,
                        PrimaryDocDescription = desc,
                        AccessionNumber = "",
                        PrimaryDocument = null,
                        ViewerUrl = d.SourceUrl ?? "",
                        NewsHeadline = "",
                        NewsSummaryRaw = "",
                        HasAnalysisA = false,
                        HasAnalysisB = false,
                        IsUserOwnedEvent = d.IsUserOwned,
                        IsFavorite = d.IsFavorite,
                        WatchlistCompanyId = d.WatchlistCompanyId,
                    };
                })
                .ToList();

            var newsRows = newsRowsRaw
                .Select(n =>
                {
                    var desc = n.Title;
                    if (!string.IsNullOrWhiteSpace(n.Summary))
                    {
                        var sum = n.Summary.Trim();
                        if (sum.Length > 220)
                            sum = sum[..220] + "…";
                        desc = $"{n.Title} · {sum}";
                    }

                    if (desc.Length > 500)
                        desc = desc[..500] + "…";

                    return new FilingRowView
                    {
                        Id = 0,
                        IsImportantDate = false,
                        ImportantDateId = 0,
                        IsNewsRow = true,
                        CompanyNewsItemId = n.Id,
                        RowKindSort = 1,
                        Cik10 = "",
                        FilingDate = n.NewsDate,
                        Form = "Noticia",
                        CompanyName = n.CompanyName,
                        PrimaryDocDescription = desc,
                        AccessionNumber = n.ApiSource,
                        PrimaryDocument = null,
                        ViewerUrl = n.Url,
                        NewsHeadline = n.Title,
                        NewsSummaryRaw = n.Summary ?? "",
                        HasAnalysisA = false,
                        HasAnalysisB = false,
                        IsUserOwnedEvent = false,
                        IsFavorite = n.IsFavorite,
                        HasNewsSummary = n.HasNewsSummary,
                        IsNewsLeida = n.IsNewsLeida,
                        WatchlistCompanyId = 0,
                    };
                })
                .ToList();

            var rows = filingRows
                .Concat(newsRows)
                .Concat(eventRows)
                .OrderByDescending(r => r.FilingDate)
                .ThenBy(r => r.RowKindSort)
                .ThenBy(r => r.AccessionNumber)
                .ToList();

            _filingsGridAllRows.Clear();
            _filingsGridAllRows.AddRange(rows);
            RebuildFormFilterComboAndApplyRows();
            UpdateMultiAnalysisButtonEnabled();

            StatusText.Text =
                $"{filingRows.Count} envíos (30 días) + {newsRows.Count} noticias + {eventRows.Count} eventos (hasta +1 año).";
            await FilingsCalendar.RefreshAsync().ConfigureAwait(true);

            var fhOpts = _configuration.GetSection(FinnhubOptions.SectionName).Get<FinnhubOptions>();
            var maxEq = _configuration.GetValue("MarketQuotes:MaxEquitySymbols", 20);
            var fhUsage = FinnhubDailyUsageStore.LoadOrCreate();
            fhUsage.RollIfNewLocalDay();
            var marketSnap = await new MarketOverviewService { MaxEquityQuotesPerRefresh = maxEq }
                .BuildAsync(db, fhOpts?.ApiKey, fhUsage)
                .ConfigureAwait(true);
            ApplyMarketOverview(marketSnap);
            UpdateSyncAndFinnhubLine(fhUsage);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Error al cargar datos.";
            MessageBox.Show(this, ex.Message, "Lista", MessageBoxButton.OK, MessageBoxImage.Error);
            UpdateSyncAndFinnhubLine(null);
            UpdateMultiAnalysisButtonEnabled();
        }
    }

    private void ApplyMarketOverview(MarketOverviewSnapshot snap)
    {
        _lastMarketOverview = snap;
        QuotesPanel.Children.Clear();
        var es = CultureInfo.GetCultureInfo("es-ES");

        if (snap.EurPerUsd is decimal eurUsd and > 0m)
        {
            var usdInEur = 1m / eurUsd;
            QuotesPanel.Children.Add(CreateQuoteChip(
                "EUR / USD",
                $"1 € = {eurUsd.ToString("N4", es)} $   ·   1 $ = {usdInEur.ToString("N4", es)} €",
                "Tipo de cambio oficial vía Frankfurter (datos del BCE). Sin API key. Clic para gráfico.",
                new SolidColorBrush(Color.FromRgb(0x37, 0x47, 0x4F)),
                QuoteInstrumentKind.EurUsd));
        }

        if (snap.Bitcoin is { } btc)
        {
            var us = btc.Usd?.ToString("N0", es) ?? "—";
            var eu = btc.Eur?.ToString("N0", es) ?? "—";
            var ch = btc.ChangePct24h.HasValue
                ? $"   ({btc.ChangePct24h.Value.ToString("N2", es)} % 24 h)"
                : "";
            QuotesPanel.Children.Add(CreateQuoteChip(
                "BTC",
                $"{us} $   /   {eu} €{ch}",
                "Bitcoin vía CoinGecko (gratis, límite de uso razonable). Sin API key. Clic para gráfico.",
                new SolidColorBrush(Color.FromRgb(0xE6, 0x51, 0x00)),
                QuoteInstrumentKind.Bitcoin));
        }

        foreach (var eq in snap.Equities)
        {
            if (!string.IsNullOrEmpty(eq.ErrorHint))
            {
                QuotesPanel.Children.Add(CreateQuoteChip(
                    eq.Symbol,
                    eq.ErrorHint,
                    eq.CompanyLabel,
                    new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)),
                    chartInstrument: null));
                continue;
            }

            var us = eq.PriceUsd?.ToString("N2", es) ?? "—";
            var eu = eq.PriceEur?.ToString("N2", es) ?? "—";
            var ch = eq.ChangePct.HasValue
                ? $"   ({eq.ChangePct.Value.ToString("N2", es)} %)"
                : "";
            QuotesPanel.Children.Add(CreateQuoteChip(
                eq.Symbol,
                $"{us} $   /   {eu} €{ch}",
                $"{eq.CompanyLabel} · Clic para gráfico (OHLC vía Yahoo Finance).",
                new SolidColorBrush(Color.FromRgb(0x1B, 0x5E, 0x20)),
                QuoteInstrumentKind.Equity,
                eq.Symbol));
        }

        if (QuotesPanel.Children.Count == 0)
        {
            QuotesPanel.Children.Add(new TextBlock
            {
                Text = "No hay cotizaciones para mostrar (comprueba la conexión).",
                Foreground = ThemeResourceBrush("StatusMutedForegroundBrush", Brushes.Gray),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        var foot = new List<string>
        {
            "Frankfurter (EUR/USD) · CoinGecko (BTC) · Finnhub (cotización actual de acciones) · Yahoo Finance (gráfico OHLC de acciones). Clic en un chip abre el histórico.",
        };
        foot.AddRange(snap.Warnings);
        foot.Add("Cuotas y claves: menú Configuración.");
        QuotesFooterText.Text = string.Join(" ", foot);
    }

    private Border CreateQuoteChip(
        string title,
        string detail,
        string tooltip,
        Brush titleBrush,
        QuoteInstrumentKind? chartInstrument = null,
        string? equityTicker = null)
    {
        var border = new Border
        {
            Background = ThemeResourceBrush("QuoteChipBackgroundBrush", Brushes.White),
            BorderBrush = ThemeResourceBrush(
                "QuoteChipBorderBrush",
                new SolidColorBrush(Color.FromRgb(0xCF, 0xD8, 0xDC))),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 10, 0),
            ToolTip = tooltip,
        };

        if (chartInstrument is { } ins)
        {
            border.Cursor = Cursors.Hand;
            border.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenQuoteChart(ins, equityTicker);
            };
        }

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
            Foreground = titleBrush,
            FontSize = 13,
        });
        stack.Children.Add(new TextBlock
        {
            Text = detail,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 280,
            Foreground = ThemeResourceBrush(
                "QuoteChipDetailForegroundBrush",
                new SolidColorBrush(Color.FromRgb(0x37, 0x47, 0x4F))),
        });
        border.Child = stack;
        return border;
    }

    private void OpenQuoteChart(QuoteInstrumentKind kind, string? equityTicker)
    {
        if (kind == QuoteInstrumentKind.Equity && string.IsNullOrWhiteSpace(equityTicker))
            return;

        var w = new QuoteChartWindow(kind, equityTicker) { Owner = this };
        w.Show();
    }

    private void FilingsGrid_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FilingsGrid.SelectedItem is not FilingRowView row)
            return;

        if (row.IsNewsRow && row.CompanyNewsItemId > 0)
        {
            OpenNewsSummaryForRow(row);
            return;
        }

        if (row.IsImportantDate && row.IsUserOwnedEvent && row.ImportantDateId > 0)
        {
            _ = OpenEditUserOwnEventAsync(row);
            return;
        }

        if (string.IsNullOrWhiteSpace(row.ViewerUrl))
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = row.ViewerUrl,
            UseShellExecute = true,
        });
    }

    private async Task OpenEditUserOwnEventAsync(FilingRowView gridRow)
    {
        try
        {
            await using var db = OpenDb();
            var e = await db.CompanyImportantDates
                .AsNoTracking()
                .Include(x => x.Company)
                .FirstOrDefaultAsync(x => x.Id == gridRow.ImportantDateId)
                .ConfigureAwait(true);

            if (e is null || !e.IsUserOwned)
            {
                MessageBox.Show(this,
                    "Solo se pueden editar eventos marcados como propios.",
                    "Calendario",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var dlg = new UserOwnEventDialog(
                e.WatchlistCompanyId,
                e.Company.DisplayName,
                e.EventDate,
                e.Title,
                e.Notes ?? "",
                e.SourceUrl ?? "",
                editingExistingId: e.Id)
            {
                Owner = this,
            };

            if (dlg.ShowDialog() == true)
                RefreshFilingsGridAsync();
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("MainWindow.OpenEditUserOwnEventAsync", ex);
            MessageBox.Show(this, ex.Message, "Calendario", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static SecFilingsDbContext OpenDb()
    {
        SecFilingsPaths.EnsureAppFolder();
        var path = SecFilingsPaths.GetDatabasePath();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={path}")
            .Options;
        return new SecFilingsDbContext(options);
    }

    /// <summary>User-Agent para descargar HTML de noticias (si el de SEC no está configurado, se usa uno genérico de navegador).</summary>
    private string ReadHttpUserAgentForArticleFetch()
    {
        try
        {
            var ua = _configuration["SecFilings:UserAgent"]?.Trim();
            if (!string.IsNullOrEmpty(ua) &&
                !ua.Contains("tu-correo@dominio.com", StringComparison.OrdinalIgnoreCase) &&
                !ua.Contains("TuNombre", StringComparison.Ordinal))
            {
                return ua;
            }
        }
        catch
        {
            // ignore
        }

        return "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    }

    private string? ReadUserAgentOrNull()
    {
        try
        {
            var ua = _configuration["SecFilings:UserAgent"];
            if (string.IsNullOrWhiteSpace(ua))
            {
                MessageBox.Show(this,
                    "Configura SecFilings:UserAgent en appsettings.json (requisito de sec.gov).",
                    "Configuración",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return null;
            }

            if (ua.Contains("tu-correo@dominio.com", StringComparison.OrdinalIgnoreCase) ||
                ua.Contains("TuNombre", StringComparison.Ordinal))
            {
                MessageBox.Show(this,
                    "Configura SecFilings:UserAgent con tu nombre y correo (requisito de sec.gov).",
                    "Configuración", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            return ua;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Configuración", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

}

public sealed class FilingRowView
{
    public int Id { get; init; }

    /// <summary>Fila de evento corporativo persistido (Finnhub u otro), no un envío SEC.</summary>
    public bool IsImportantDate { get; init; }

    public int ImportantDateId { get; init; }

    /// <summary>Noticia de mercado (Finnhub / Alpha Vantage).</summary>
    public bool IsNewsRow { get; init; }

    public int CompanyNewsItemId { get; init; }

    /// <summary>Orden en el mismo día: 0 envío SEC, 1 noticia, 2 evento.</summary>
    public int RowKindSort { get; init; }

    /// <summary>Titular original de la noticia (solo filas de noticia).</summary>
    public string NewsHeadline { get; init; } = "";

    /// <summary>Resumen o cuerpo corto de la API (solo noticias).</summary>
    public string NewsSummaryRaw { get; init; } = "";

    public string Cik10 { get; init; } = "";

    public DateOnly FilingDate { get; init; }

    public string Form { get; init; } = "";

    public string CompanyName { get; init; } = "";

    public string PrimaryDocDescription { get; init; } = "";

    public string AccessionNumber { get; init; } = "";

    public string? PrimaryDocument { get; init; }

    public string ViewerUrl { get; init; } = "";

    public bool HasAnalysisA { get; init; }

    public bool HasAnalysisB { get; init; }

    /// <summary>Hay al menos una respuesta del asistente en el chat de resumen (solo noticias).</summary>
    public bool HasNewsSummary { get; init; }

    /// <summary>Resumen Claude persistido y ventana de resumen abierta al menos una vez (solo noticias).</summary>
    public bool IsNewsLeida { get; init; }

    /// <summary>Evento de calendario creado por el usuario (editable).</summary>
    public bool IsUserOwnedEvent { get; init; }

    public bool IsFavorite { get; init; }

    /// <summary>Empresa de la lista (solo envíos SEC con Id &gt; 0; 0 en noticias).</summary>
    public int WatchlistCompanyId { get; init; }
}
