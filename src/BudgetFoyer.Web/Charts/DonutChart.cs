namespace BudgetFoyer.Web.Charts;

public record DonutPart(string Label, decimal Amount, string Color);

public record DonutSlice(string Label, decimal Amount, string Color, int Percent, double Dash, double Offset);

public record DonutModel(IReadOnlyList<DonutSlice> Slices, IReadOnlyList<DonutPart> Negatives, decimal Total, double Circumference)
{
    public bool IsEmpty => Slices.Count == 0;
}

public static class DonutChart
{
    public static DonutModel Build(IReadOnlyList<DonutPart> parts, double radius = 70)
    {
        var circumference = 2 * Math.PI * radius;
        var positives = parts.Where(p => p.Amount > 0).ToList();
        var negatives = parts.Where(p => p.Amount < 0).ToList();
        var total = positives.Sum(p => p.Amount);
        var slices = new List<DonutSlice>();
        double cumulative = 0;
        foreach (var p in positives)
        {
            var share = (double)(p.Amount / total);
            var dash = share * circumference;
            slices.Add(new DonutSlice(p.Label, p.Amount, p.Color,
                (int)Math.Round(share * 100, MidpointRounding.AwayFromZero), dash, -cumulative));
            cumulative += dash;
        }
        return new DonutModel(slices, negatives, total, circumference);
    }
}
