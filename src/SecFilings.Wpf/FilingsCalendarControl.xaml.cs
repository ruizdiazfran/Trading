using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Persistence;

namespace SecFilings.Wpf;

public sealed class CalendarMarkEventArgs : EventArgs
{
    public int FilingRecordId { get; init; }

    public int ImportantDateId { get; init; }

    public int CompanyNewsItemId { get; init; }
}

public sealed class CalendarDayMarkVm
{
    public int FilingRecordId { get; init; }

    public int ImportantDateId { get; init; }

    public int CompanyNewsItemId { get; init; }

    public string Abbrev { get; init; } = "";

    public string MarkToolTip { get; init; } = "";

    public Brush AbbrevForeground { get; init; } = Brushes.DodgerBlue;

    public bool IsFavorite { get; init; }
}

public sealed class CalendarDayCellVm
{
    public int DayNumber { get; init; }

    public bool IsCurrentMonth { get; init; }

    public bool IsToday { get; init; }

    public IReadOnlyList<CalendarDayMarkVm> Marks { get; init; } = Array.Empty<CalendarDayMarkVm>();

    public string? DayTooltip { get; init; }

    public Brush CellBackground { get; init; } = Brushes.White;

    public Brush DayNumberBrush { get; init; } = Brushes.Black;
}

/// <summary>Un mes completo en la franja horizontal desplazable.</summary>
public sealed class CalendarMonthVm
{
    public required DateOnly Month { get; init; }

    public required string Title { get; init; }

    public required IReadOnlyList<CalendarDayCellVm> Cells { get; init; }
}

public partial class FilingsCalendarControl : UserControl
{
    /// <summary>Cantidad de meses consecutivos en la franja (desplazamiento horizontal).</summary>
    private const int StripMonthCount = 16;

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private DateOnly _viewMonth;

    private bool _bringTodayMonthIntoView;

    public FilingsCalendarControl()
    {
        InitializeComponent();
        var t = DateOnly.FromDateTime(DateTime.Today);
        _viewMonth = new DateOnly(t.Year, t.Month, 1);
    }

    public event EventHandler<CalendarMarkEventArgs>? CalendarMarkMouseEnter;

    public event EventHandler<CalendarMarkEventArgs>? CalendarMarkClick;

    private static Brush ThemeBrush(string resourceKey, byte r, byte g, byte b)
    {
        if (Application.Current?.TryFindResource(resourceKey) is Brush br)
            return br;

        var fb = new SolidColorBrush(Color.FromRgb(r, g, b));
        fb.Freeze();
        return fb;
    }

    private async void FilingsCalendarControl_OnLoaded(object sender, RoutedEventArgs e)
    {
        _bringTodayMonthIntoView = true;
        await RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>Avanza o retrocede el primer mes visible de la franja y refresca.</summary>
    public Task NavigateMonthsAsync(int deltaMonths)
    {
        if (deltaMonths == 0)
            return Task.CompletedTask;

        _viewMonth = _viewMonth.AddMonths(deltaMonths);
        _bringTodayMonthIntoView = false;
        return RefreshAsync();
    }

    private async void PrevMonth_OnClick(object sender, RoutedEventArgs e)
    {
        await NavigateMonthsAsync(-1).ConfigureAwait(true);
    }

    private async void NextMonth_OnClick(object sender, RoutedEventArgs e)
    {
        await NavigateMonthsAsync(1).ConfigureAwait(true);
    }

    private async void Today_OnClick(object sender, RoutedEventArgs e)
    {
        var t = DateOnly.FromDateTime(DateTime.Today);
        _viewMonth = new DateOnly(t.Year, t.Month, 1);
        _bringTodayMonthIntoView = true;
        await RefreshAsync().ConfigureAwait(true);
    }

    private void MonthsScrollViewer_OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv)
            return;

        // Rueda: desplazamiento horizontal (misma convención que muchas apps con Shift+rueda).
        sv.ScrollToHorizontalOffset(Math.Max(0, sv.HorizontalOffset - e.Delta / 3.0));
        e.Handled = true;
    }

    public async Task RefreshAsync()
    {
        var startMonth = new DateOnly(_viewMonth.Year, _viewMonth.Month, 1);
        var endMonth = startMonth.AddMonths(StripMonthCount - 1);
        MonthTitleText.Text =
            $"{startMonth.ToString("MMMM yyyy", Es)} — {endMonth.ToString("MMMM yyyy", Es)} · deslice horizontalmente (rueda del ratón)";

        var queryStart = FirstGridMonday(startMonth);
        var queryEnd = FirstGridMonday(endMonth).AddDays(41);
        var marksByDay = await LoadMarksInRangeAsync(queryStart, queryEnd).ConfigureAwait(true);

        var months = new ObservableCollection<CalendarMonthVm>();
        for (var i = 0; i < StripMonthCount; i++)
        {
            var m = startMonth.AddMonths(i);
            months.Add(new CalendarMonthVm
            {
                Month = m,
                Title = m.ToString("MMMM yyyy", Es),
                Cells = BuildMonthCells(m, marksByDay),
            });
        }

        MonthsItemsControl.ItemsSource = months;

        if (_bringTodayMonthIntoView)
        {
            _bringTodayMonthIntoView = false;
            var today = DateOnly.FromDateTime(DateTime.Today);
            _ = Dispatcher.BeginInvoke(
                () => ScrollMonthIntoView(today.Year, today.Month),
                DispatcherPriority.Loaded);
        }
    }

    private void ScrollMonthIntoView(int year, int month)
    {
        if (MonthsItemsControl.ItemsSource is not IEnumerable<CalendarMonthVm> list)
            return;

        var vm = list.FirstOrDefault(x => x.Month.Year == year && x.Month.Month == month);
        if (vm is null)
            return;

        MonthsItemsControl.UpdateLayout();
        if (MonthsItemsControl.ItemContainerGenerator.ContainerFromItem(vm) is not FrameworkElement fe)
            return;

        fe.BringIntoView();
    }

    private static DateOnly FirstGridMonday(DateOnly monthFirst)
    {
        var mondayOffset = ((int)monthFirst.DayOfWeek + 6) % 7;
        return monthFirst.AddDays(-mondayOffset);
    }

    private void Mark_OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is CalendarDayMarkVm vm)
        {
            CalendarMarkMouseEnter?.Invoke(this, new CalendarMarkEventArgs
            {
                FilingRecordId = vm.FilingRecordId,
                ImportantDateId = vm.ImportantDateId,
                CompanyNewsItemId = vm.CompanyNewsItemId,
            });
        }
    }

    private void Mark_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is CalendarDayMarkVm vm)
        {
            e.Handled = true;
            CalendarMarkClick?.Invoke(this, new CalendarMarkEventArgs
            {
                FilingRecordId = vm.FilingRecordId,
                ImportantDateId = vm.ImportantDateId,
                CompanyNewsItemId = vm.CompanyNewsItemId,
            });
        }
    }

    private static async Task<Dictionary<DateOnly, List<CalendarDayMarkVm>>> LoadMarksInRangeAsync(
        DateOnly rangeStart,
        DateOnly rangeEnd)
    {
        var filingMarkBrush = ThemeBrush("CalendarMarkFilingBrush", 0x15, 0x65, 0xC0);
        var eventMarkBrush = ThemeBrush("CalendarMarkEventBrush", 0xE6, 0x51, 0x00);
        var userOwnEventMarkBrush = ThemeBrush("CalendarMarkUserEventBrush", 0x00, 0x69, 0x5C);
        var newsMarkBrush = ThemeBrush("CalendarMarkNewsBrush", 0x6A, 0x1B, 0x9A);
        var favoriteMarkBrush = ThemeBrush("CalendarMarkFavoriteBrush", 0xF9, 0xA8, 0x25);

        await using var db = OpenDb();
        var filings = await db.FilingRecords
            .AsNoTracking()
            .Where(f =>
                f.FilingDate >= rangeStart &&
                f.FilingDate <= rangeEnd &&
                f.Company.IsEnabled &&
                f.Company.DeletedAtUtc == null)
            .Select(f => new FilingDayRow(
                f.Id,
                f.FilingDate,
                f.Company.Ticker,
                f.Company.DisplayName,
                f.Form,
                f.IsFavorite))
            .ToListAsync()
            .ConfigureAwait(false);

        var important = await db.CompanyImportantDates
            .AsNoTracking()
            .Where(d =>
                d.EventDate >= rangeStart &&
                d.EventDate <= rangeEnd &&
                d.Company.IsEnabled &&
                d.Company.DeletedAtUtc == null)
            .Select(d => new ImportantDayRow(
                d.Id,
                d.EventDate,
                d.Company.Ticker,
                d.Company.DisplayName,
                d.Category,
                d.Title,
                d.IsUserOwned,
                d.IsFavorite))
            .ToListAsync()
            .ConfigureAwait(false);

        var newsRows = await db.CompanyNewsItems
            .AsNoTracking()
            .Where(n =>
                n.NewsDate >= rangeStart &&
                n.NewsDate <= rangeEnd &&
                n.Company.IsEnabled &&
                n.Company.DeletedAtUtc == null)
            .Select(n => new NewsDayRow(
                n.Id,
                n.NewsDate,
                n.Company.Ticker,
                n.Company.DisplayName,
                n.Title,
                n.IsFavorite))
            .ToListAsync()
            .ConfigureAwait(false);

        var marksByDay = new Dictionary<DateOnly, List<CalendarDayMarkVm>>();

        void AddRange(DateOnly d, IEnumerable<CalendarDayMarkVm> items)
        {
            if (!marksByDay.TryGetValue(d, out var list))
            {
                list = new List<CalendarDayMarkVm>();
                marksByDay[d] = list;
            }

            list.AddRange(items);
        }

        foreach (var g in filings.GroupBy(x => x.Date))
        {
            var filingMarks = g
                .OrderBy(x => CompanyAbbrev(x.Ticker, x.DisplayName))
                .ThenBy(x => x.Form)
                .Select(x =>
                {
                    var abbr = CompanyAbbrev(x.Ticker, x.DisplayName);
                    var tip =
                        $"{abbr} · {x.Form} · {x.DisplayName} (envío SEC)" +
                        (x.IsFavorite ? " · Favorito" : "");
                    return new CalendarDayMarkVm
                    {
                        FilingRecordId = x.Id,
                        ImportantDateId = 0,
                        CompanyNewsItemId = 0,
                        Abbrev = abbr,
                        MarkToolTip = tip,
                        AbbrevForeground = x.IsFavorite ? favoriteMarkBrush : filingMarkBrush,
                        IsFavorite = x.IsFavorite,
                    };
                });
            AddRange(g.Key, filingMarks);
        }

        foreach (var g in important.GroupBy(x => x.Date))
        {
            var eventMarks = g
                .OrderBy(x => CompanyAbbrev(x.Ticker, x.DisplayName))
                .ThenBy(x => x.Category)
                .Select(x =>
                {
                    var abbr = CompanyAbbrev(x.Ticker, x.DisplayName);
                    var kind = x.IsUserOwned ? "(evento propio)" : "(evento)";
                    var tip =
                        $"{abbr} · {x.Category} · {x.Title} · {x.DisplayName} {kind}" +
                        (x.IsFavorite ? " · Favorito" : "");
                    var brush = x.IsFavorite
                        ? favoriteMarkBrush
                        : (x.IsUserOwned ? userOwnEventMarkBrush : eventMarkBrush);
                    return new CalendarDayMarkVm
                    {
                        FilingRecordId = 0,
                        ImportantDateId = x.Id,
                        CompanyNewsItemId = 0,
                        Abbrev = abbr,
                        MarkToolTip = tip,
                        AbbrevForeground = brush,
                        IsFavorite = x.IsFavorite,
                    };
                });
            AddRange(g.Key, eventMarks);
        }

        foreach (var g in newsRows.GroupBy(x => x.Date))
        {
            var newsMarks = g
                .OrderBy(x => CompanyAbbrev(x.Ticker, x.DisplayName))
                .Select(x =>
                {
                    var abbr = CompanyAbbrev(x.Ticker, x.DisplayName);
                    var tip =
                        $"{abbr} · {x.Title} · {x.DisplayName} (noticia)" +
                        (x.IsFavorite ? " · Favorito" : "");
                    return new CalendarDayMarkVm
                    {
                        FilingRecordId = 0,
                        ImportantDateId = 0,
                        CompanyNewsItemId = x.Id,
                        Abbrev = abbr,
                        MarkToolTip = tip,
                        AbbrevForeground = x.IsFavorite ? favoriteMarkBrush : newsMarkBrush,
                        IsFavorite = x.IsFavorite,
                    };
                });
            AddRange(g.Key, newsMarks);
        }

        foreach (var list in marksByDay.Values)
            list.Sort(CompareCalendarMarks);

        return marksByDay;
    }

    private static IReadOnlyList<CalendarDayCellVm> BuildMonthCells(
        DateOnly month,
        IReadOnlyDictionary<DateOnly, List<CalendarDayMarkVm>> marksByDay)
    {
        var dayInMonthBg = ThemeBrush("CalendarDayInMonthBackgroundBrush", 0xFF, 0xFF, 0xFF);
        var dayOtherMonthBg = ThemeBrush("CalendarDayOtherMonthBackgroundBrush", 0xF5, 0xF5, 0xF5);
        var dayTodayBg = ThemeBrush("CalendarDayTodayBackgroundBrush", 0xFF, 0xF8, 0xE1);
        var dayNumInMonth = ThemeBrush("CalendarDayNumberInMonthForegroundBrush", 0x00, 0x00, 0x00);
        var dayNumOtherMonth = ThemeBrush("CalendarDayNumberOtherMonthForegroundBrush", 0x9E, 0x9E, 0x9E);
        var dayNumToday = ThemeBrush("CalendarDayNumberTodayForegroundBrush", 0xC6, 0x28, 0x28);

        var firstOfMonth = new DateOnly(month.Year, month.Month, 1);
        var gridStart = FirstGridMonday(firstOfMonth);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var listCells = new List<CalendarDayCellVm>(42);
        for (var i = 0; i < 42; i++)
        {
            var d = gridStart.AddDays(i);
            var inMonth = d.Month == month.Month;
            IReadOnlyList<CalendarDayMarkVm> marks;
            string? tip;
            if (marksByDay.TryGetValue(d, out var dayMarks) && dayMarks.Count > 0)
            {
                marks = dayMarks;
                tip = string.Join("\n", dayMarks.Select(m => m.MarkToolTip));
            }
            else
            {
                marks = Array.Empty<CalendarDayMarkVm>();
                tip = null;
            }

            Brush dayBrush = inMonth ? dayNumInMonth : dayNumOtherMonth;
            if (d == today)
                dayBrush = dayNumToday;

            Brush bg = inMonth
                ? (d == today ? dayTodayBg : dayInMonthBg)
                : dayOtherMonthBg;

            listCells.Add(new CalendarDayCellVm
            {
                DayNumber = d.Day,
                IsCurrentMonth = inMonth,
                IsToday = d == today,
                Marks = marks,
                DayTooltip = tip,
                CellBackground = bg,
                DayNumberBrush = dayBrush,
            });
        }

        return listCells;
    }

    private static int CompareCalendarMarks(CalendarDayMarkVm a, CalendarDayMarkVm b)
    {
        if (a.IsFavorite != b.IsFavorite)
            return a.IsFavorite ? -1 : 1;

        return string.Compare(a.Abbrev, b.Abbrev, StringComparison.OrdinalIgnoreCase);
    }

    private static string CompanyAbbrev(string? ticker, string displayName)
    {
        if (!string.IsNullOrWhiteSpace(ticker))
            return ticker.Trim().ToUpperInvariant();

        var chars = displayName.Where(char.IsLetterOrDigit).Take(5).ToArray();
        var s = new string(chars);
        return string.IsNullOrEmpty(s) ? "?" : s.ToUpperInvariant();
    }

    private static SecFilingsDbContext OpenDb()
    {
        SecFilingsPaths.EnsureAppFolder();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={SecFilingsPaths.GetDatabasePath()}")
            .Options;
        return new SecFilingsDbContext(options);
    }

    private readonly record struct FilingDayRow(
        int Id,
        DateOnly Date,
        string? Ticker,
        string DisplayName,
        string Form,
        bool IsFavorite);

    private readonly record struct ImportantDayRow(
        int Id,
        DateOnly Date,
        string? Ticker,
        string DisplayName,
        string Category,
        string Title,
        bool IsUserOwned,
        bool IsFavorite);

    private readonly record struct NewsDayRow(
        int Id,
        DateOnly Date,
        string? Ticker,
        string DisplayName,
        string Title,
        bool IsFavorite);

}
