using System.Globalization;
using BudgetFoyer.Core;
using BudgetFoyer.Web.Charts;

namespace BudgetFoyer.Tests;

public class ChartTests
{
    private static List<Category> Cats(int n) =>
        Enumerable.Range(1, n).Select(i => new Category { Id = i, Name = "C" + i }).ToList();

    [Fact]
    public void Palette_CategoryColourStableAcrossMonths()
    {
        var cats = Cats(8);
        Assert.Equal("#2F5BEA", ChartPalette.ForCategory(cats, 1));
        Assert.Equal("#2F5BEA", ChartPalette.ForCategory(cats, 8));
        Assert.Equal("#E8873A", ChartPalette.ForCategory(cats, 3));
        Assert.Equal("#E8873A", ChartPalette.ForAccount(Account.A));
        Assert.Equal("#14A39A", ChartPalette.ForAccount(Account.B));
        Assert.Equal("#2F5BEA", ChartPalette.ForAccount(Account.Common));
    }

    [Fact]
    public void Donut_SlicesPercentAndOffsets()
    {
        var parts = new[] { 950m, 600m, 450m, 150m, 90m, 60m }
            .Select((a, i) => new DonutPart("P" + i, a, "#000")).ToList();
        var m = DonutChart.Build(parts);
        Assert.Equal(2300m, m.Total);
        Assert.Equal(new[] { 41, 26, 20, 7, 4, 3 }, m.Slices.Select(s => s.Percent).ToArray());
        Assert.Equal(0, m.Slices[0].Offset);
        double cum = 0;
        foreach (var s in m.Slices) { Assert.Equal(-cum, s.Offset, 6); cum += s.Dash; }
        Assert.Equal(m.Circumference, m.Slices.Sum(s => s.Dash), 6);
        Assert.False(m.IsEmpty);
    }

    [Fact]
    public void Donut_EmptyOrNegative()
    {
        Assert.True(DonutChart.Build([]).IsEmpty);
        var m = DonutChart.Build([new("A", 100m, "#1"), new("B", -20m, "#2"), new("C", 0m, "#3")]);
        Assert.Single(m.Slices);
        Assert.Equal(100, m.Slices[0].Percent);
        Assert.Single(m.Negatives);
        Assert.Equal("B", m.Negatives[0].Label);
        Assert.Equal(100m, m.Total);
    }

    [Fact]
    public void Line_ScalesAndSkipsNulls()
    {
        var m = LineChart.Build(["a", "b", "c"], [new("S", "#000", new decimal?[] { null, 100m, 200m })]);
        var pts = m.Series[0].Points;
        Assert.Equal(2, pts.Count);
        Assert.True(pts[1].Y < pts[0].Y);
        Assert.Contains("S", pts[0].Label);
        Assert.Contains("b", pts[0].Label);
    }

    [Fact]
    public void Line_FlatSeries()
    {
        var m = LineChart.Build(["a", "b", "c"], [new("S", "#000", new decimal?[] { 500m, 500m, 500m })]);
        var pts = m.Series[0].Points;
        Assert.Equal(3, pts.Count);
        Assert.All(pts, p => Assert.Equal(pts[0].Y, p.Y));
        Assert.True(pts[0].Y > 0 && pts[0].Y < m.Height);
        Assert.True(m.YTicks.Count is >= 4 and <= 6);
        Assert.NotEqual(m.YTicks[0].Y, m.YTicks[^1].Y);
        Assert.Equal(m.YTicks.Count, m.YTicks.Select(t => t.Label).Distinct().Count());
    }

    [Fact]
    public void Line_SinglePoint()
    {
        var m = LineChart.Build(["a", "b"], [new("S", "#000", new decimal?[] { null, 42m })]);
        Assert.Single(m.Series[0].Points);
    }

    [Fact]
    public void Line_NegativeIncludesZero()
    {
        var m = LineChart.Build(["a", "b"], [new("S", "#000", new decimal?[] { -200m, 300m })]);
        var pts = m.Series[0].Points;
        Assert.NotNull(m.ZeroY);
        Assert.InRange(m.ZeroY!.Value, pts[1].Y, pts[0].Y);
        var positive = LineChart.Build(["a", "b"], [new("S", "#000", new decimal?[] { 10m, 300m })]);
        Assert.Null(positive.ZeroY);
    }

    [Fact]
    public void Line_PolylineUsesInvariantCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var m = LineChart.Build(["a", "b", "c"], [new("S", "#000", new decimal?[] { 100m, 233m, 171m })]);
            var poly = m.Series[0].Polyline;
            Assert.Contains(".", poly);
            Assert.All(poly.Split(' '), pair => Assert.Equal(2, pair.Split(',').Length));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }
}
