using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SecFilings.Core.Market;
using SecFilings.Core.Services;

namespace SecFilings.Wpf;

public partial class QuoteChartWindow : Window
{
    private static readonly Brush BullBrush = new SolidColorBrush(Color.FromRgb(0x26, 0xA6, 0x9A));
    private static readonly Brush BearBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x53, 0x50));

    private readonly QuoteInstrumentKind _kind;
    private readonly string? _equitySymbol;
    private QuoteChartTimeRange _range = QuoteChartTimeRange.OneDay;
    private IReadOnlyList<PriceChartPoint> _lastPoints = Array.Empty<PriceChartPoint>();
    private IReadOnlyList<OhlcCandle> _lastCandles = Array.Empty<OhlcCandle>();
    private bool _rangeHandlersAttached;

    static QuoteChartWindow()
    {
        BullBrush.Freeze();
        BearBrush.Freeze();
    }

    public QuoteChartWindow(QuoteInstrumentKind kind, string? equitySymbol)
    {
        InitializeComponent();
        _kind = kind;
        _equitySymbol = equitySymbol;

        TitleText.Text = kind switch
        {
            QuoteInstrumentKind.EurUsd => "EUR / USD",
            QuoteInstrumentKind.Bitcoin => "Bitcoin (BTC / USD)",
            QuoteInstrumentKind.Equity => $"{equitySymbol?.Trim().ToUpperInvariant()} (USD)",
            _ => "Cotización",
        };
        Title = TitleText.Text + " — histórico";
    }

    private async void Window_OnLoaded(object sender, RoutedEventArgs e)
    {
        await LoadChartAsync().ConfigureAwait(true);
        if (_rangeHandlersAttached)
            return;

        foreach (var rb in RangePanel.Children.OfType<RadioButton>())
            rb.Checked += RangeRadio_OnChecked;

        _rangeHandlersAttached = true;
    }

    private async void RangeRadio_OnChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag })
            return;

        if (!Enum.TryParse<QuoteChartTimeRange>(tag, ignoreCase: false, out var r))
            return;

        _range = r;
        await LoadChartAsync().ConfigureAwait(true);
    }

    private void ChartCanvas_OnSizeChanged(object sender, SizeChangedEventArgs e) =>
        RedrawChart();

    private async Task LoadChartAsync()
    {
        StatusText.Text = "Cargando…";
        MinMaxText.Text = "";
        ChartCanvas.Children.Clear();
        _lastCandles = Array.Empty<OhlcCandle>();

        var svc = new QuoteChartDataService();
        var result = await svc.LoadAsync(_kind, _equitySymbol, _range).ConfigureAwait(true);

        if (!string.IsNullOrEmpty(result.Error))
        {
            StatusText.Text = result.Error;
            _lastPoints = Array.Empty<PriceChartPoint>();
            return;
        }

        StatusText.Text = result.SourceHint ?? "";
        _lastPoints = result.Points;

        if (result.Candles.Count > 0)
        {
            _lastCandles = result.Candles;
            var minL = result.Candles.Min(c => c.Low);
            var maxH = result.Candles.Max(c => c.High);
            MinMaxText.Text =
                $"Mín. {FormatValue(minL)} · Máx. {FormatValue(maxH)} · {result.Candles.Count} velas";
        }
        else if (result.Points.Count > 0)
        {
            var min = result.Points.Min(p => p.Value);
            var max = result.Points.Max(p => p.Value);
            MinMaxText.Text =
                $"Mín. {FormatValue(min)} · Máx. {FormatValue(max)} · {result.Points.Count} punto(s)";
        }
        else
        {
            MinMaxText.Text = "Sin datos para este periodo.";
        }

        RedrawChart();
    }

    private string FormatValue(decimal v) =>
        _kind switch
        {
            QuoteInstrumentKind.EurUsd => v.ToString("N4", CultureInfo.GetCultureInfo("es-ES")),
            QuoteInstrumentKind.Bitcoin => v.ToString("N0", CultureInfo.GetCultureInfo("es-ES")),
            QuoteInstrumentKind.Equity => v.ToString("N2", CultureInfo.GetCultureInfo("es-ES")),
            _ => v.ToString(CultureInfo.GetCultureInfo("es-ES")),
        };

    private void RedrawChart()
    {
        ChartCanvas.Children.Clear();

        var w = ChartCanvas.ActualWidth;
        var h = ChartCanvas.ActualHeight;
        if (w <= 10 || h <= 10)
            return;

        if (_lastCandles.Count > 0)
        {
            DrawCandles(w, h);
            return;
        }

        var points = _lastPoints;
        if (points.Count == 0)
            return;

        DrawLineChart(points, w, h);
    }

    private void DrawCandles(double w, double h)
    {
        var candles = _lastCandles;
        if (candles.Count == 0)
            return;

        const double padL = 52;
        const double padR = 16;
        const double padT = 12;
        const double padB = 24;
        var cw = Math.Max(1, w - padL - padR);
        var ch = Math.Max(1, h - padT - padB);

        var minV = candles.Min(c => c.Low);
        var maxV = candles.Max(c => c.High);
        var vSpan = maxV - minV;
        if (vSpan <= 0)
            vSpan = Math.Max(Math.Abs(minV) * 0.0001m, 0.01m);

        double Y(decimal price) =>
            padT + ch - (double)((price - minV) / vSpan) * ch;

        var n = candles.Count;
        var slotW = cw / n;
        var bodyW = Math.Max(3, Math.Min(14, slotW * 0.55));

        for (var i = 0; i < n; i++)
        {
            var c = candles[i];
            var xCenter = padL + slotW * i + slotW / 2;

            var yHi = Y(c.High);
            var yLo = Y(c.Low);
            var yO = Y(c.Open);
            var yC = Y(c.Close);

            var bull = c.Close >= c.Open;
            var color = bull ? BullBrush : BearBrush;

            var wick = new Line
            {
                X1 = xCenter,
                X2 = xCenter,
                Y1 = yHi,
                Y2 = yLo,
                Stroke = color,
                StrokeThickness = 1,
                StrokeStartLineCap = PenLineCap.Flat,
                StrokeEndLineCap = PenLineCap.Flat,
                SnapsToDevicePixels = true,
            };
            ChartCanvas.Children.Add(wick);

            var top = Math.Min(yO, yC);
            var bottom = Math.Max(yO, yC);
            var bodyH = Math.Max(1, bottom - top);
            var rect = new Rectangle
            {
                Width = bodyW,
                Height = bodyH,
                Fill = bull ? color : color,
                Stroke = color,
                StrokeThickness = 1,
                SnapsToDevicePixels = true,
            };
            Canvas.SetLeft(rect, xCenter - bodyW / 2);
            Canvas.SetTop(rect, top);
            ChartCanvas.Children.Add(rect);
        }

        var span = candles[^1].UtcDateTime - candles[0].UtcDateTime;
        var dateFmt = span.TotalDays <= 2.5 ? "dd MMM HH:mm" : "dd MMM yyyy";
        AddAxisLabels(w, h, padL, padR, padT, padB, candles[0].UtcDateTime, candles[^1].UtcDateTime, maxV, minV,
            dateFormat: dateFmt);
    }

    private void DrawLineChart(IReadOnlyList<PriceChartPoint> points, double w, double h)
    {
        const double padL = 52;
        const double padR = 16;
        const double padT = 12;
        const double padB = 24;
        var cw = Math.Max(1, w - padL - padR);
        var ch = Math.Max(1, h - padT - padB);

        if (points.Count == 1)
        {
            var y = padT + ch / 2;
            var x = padL + cw / 2;
            var dot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)),
                Stroke = Brushes.White,
                StrokeThickness = 1,
            };
            Canvas.SetLeft(dot, x - 5);
            Canvas.SetTop(dot, y - 5);
            ChartCanvas.Children.Add(dot);
            return;
        }

        var t0 = points[0].UtcDateTime.Ticks;
        var t1 = points[^1].UtcDateTime.Ticks;
        var span = Math.Max(1, t1 - t0);

        var minV = points.Min(p => p.Value);
        var maxV = points.Max(p => p.Value);
        var vSpan = maxV - minV;
        if (vSpan <= 0)
            vSpan = Math.Max(Math.Abs(minV) * 0.0001m, 0.01m);

        var pc = new PointCollection();
        foreach (var p in points)
        {
            var tx = (p.UtcDateTime.Ticks - t0) / (double)span;
            var vx = (double)((p.Value - minV) / vSpan);
            var x = padL + tx * cw;
            var y = padT + ch - vx * ch;
            pc.Add(new System.Windows.Point(x, y));
        }

        var line = new Polyline
        {
            Points = pc,
            Stroke = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)),
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = true,
        };
        ChartCanvas.Children.Add(line);

        AddAxisLabels(w, h, padL, padR, padT, padB, points[0].UtcDateTime, points[^1].UtcDateTime, maxV, minV,
            dateFormat: "dd MMM HH:mm");
    }

    private void AddAxisLabels(
        double w,
        double h,
        double padL,
        double padR,
        double padT,
        double padB,
        DateTime startUtc,
        DateTime endUtc,
        decimal maxV,
        decimal minV,
        string dateFormat)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var tStart = new TextBlock
        {
            Text = startUtc.ToString(dateFormat, es),
            FontSize = 10,
            Foreground = Brushes.Gray,
        };
        Canvas.SetLeft(tStart, padL);
        Canvas.SetTop(tStart, h - padB + 4);
        ChartCanvas.Children.Add(tStart);

        var tEnd = new TextBlock
        {
            Text = endUtc.ToString(dateFormat, es),
            FontSize = 10,
            Foreground = Brushes.Gray,
        };
        Canvas.SetLeft(tEnd, Math.Max(padL, w - padR - 96));
        Canvas.SetTop(tEnd, h - padB + 4);
        ChartCanvas.Children.Add(tEnd);

        var yMax = new TextBlock
        {
            Text = FormatValue(maxV),
            FontSize = 10,
            Foreground = Brushes.Gray,
        };
        Canvas.SetLeft(yMax, 4);
        Canvas.SetTop(yMax, padT - 4);
        ChartCanvas.Children.Add(yMax);

        var yMin = new TextBlock
        {
            Text = FormatValue(minV),
            FontSize = 10,
            Foreground = Brushes.Gray,
        };
        var ch = Math.Max(1, h - padT - padB);
        Canvas.SetLeft(yMin, 4);
        Canvas.SetTop(yMin, padT + ch - 8);
        ChartCanvas.Children.Add(yMin);
    }
}
