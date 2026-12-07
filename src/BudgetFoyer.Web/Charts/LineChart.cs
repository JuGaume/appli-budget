using System.Globalization;

namespace BudgetFoyer.Web.Charts;

public record LineSeries(string Name, string Color, IReadOnlyList<decimal?> Values);

public record LinePoint(double X, double Y, decimal Value, string Label);

public record LineSeriesModel(string Name, string Color, IReadOnlyList<LinePoint> Points)
{
    public string Polyline => string.Join(" ", Points.Select(p =>
        string.Create(CultureInfo.InvariantCulture, $"{p.X:0.##},{p.Y:0.##}")));
}

public record LineTick(double Y, string Label);

public record LineChartModel(
    IReadOnlyList<LineSeriesModel> Series,
    IReadOnlyList<(double X, string Label)> XLabels,
    IReadOnlyList<LineTick> YTicks,
    double? ZeroY,
    double Width,
    double Height);

public static class LineChart
{
    private const double Left = 56, Right = 12, Top = 12, Bottom = 28;
    private const int TickCount = 5;

    public static LineChartModel Build(IReadOnlyList<string> xLabels, IReadOnlyList<LineSeries> series,
        double width = 600, double height = 240)
    {
        var values = series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v!.Value).ToList();
        var minValue = values.Count == 0 ? 0m : values.Min();
        var lo = Math.Min(0m, minValue);
        var hi = Math.Max(0m, values.Count == 0 ? 0m : values.Max());
        if (hi == lo) { lo -= 100m; hi += 100m; }
        var margin = (hi - lo) * 0.10m;
        lo -= margin;
        hi += margin;

        var plotW = width - Left - Right;
        var plotH = height - Top - Bottom;
        double X(int i) => xLabels.Count <= 1 ? Left + plotW / 2 : Left + plotW * i / (xLabels.Count - 1);
        double Y(decimal v) => Top + plotH * (double)((hi - v) / (hi - lo));

        var models = series.Select(s =>
        {
            var points = new List<LinePoint>();
            for (var i = 0; i < s.Values.Count && i < xLabels.Count; i++)
            {
                if (s.Values[i] is not { } v) continue;
                points.Add(new LinePoint(X(i), Y(v), v, $"{s.Name} — {xLabels[i]} : {Fr.Money(v)}"));
            }
            return new LineSeriesModel(s.Name, s.Color, points);
        }).ToList();

        var ticks = Enumerable.Range(0, TickCount).Select(i =>
        {
            var v = lo + (hi - lo) * i / (TickCount - 1);
            return new LineTick(Y(v), Math.Round(v).ToString("C0", Fr.Culture));
        }).ToList();

        var labels = xLabels.Select((l, i) => (X(i), l)).ToList();
        double? zeroY = minValue < 0 ? Y(0m) : null;
        return new LineChartModel(models, labels, ticks, zeroY, width, height);
    }
}
