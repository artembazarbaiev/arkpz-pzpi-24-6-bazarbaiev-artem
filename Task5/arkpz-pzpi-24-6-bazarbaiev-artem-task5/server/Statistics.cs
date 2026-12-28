public record DayPoint(DateOnly Date, double Mass);
public record Summary(string Unit, DayPoint[] Days, double? Mean, double? Bmi,
    double? ChangePerDay, DateOnly? Forecast, string Message);

public static class Statistics
{
    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        int n = sorted.Length;
        return (sorted[(n - 1) / 2] + sorted[n / 2]) / 2;
    }

    public static Summary Build(IEnumerable<Reading> rows, DateTime now, TimeZoneInfo zone,
        double? height, double? target, string unit, string lang, Policy policy)
    {
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
        var today = Local(now);
        var days = rows.GroupBy(r => Local(r.TakenUtc))
            .Where(g => g.Key >= today.AddDays(-27) && g.Key <= today)
            .OrderBy(g => g.Key)
            .Select(g => new DayPoint(g.Key, Median(g.Select(r => (double)r.Kg))))
            .ToArray();

        double? mean = null, bmi = null, slope = null;
        double Display(double kg) => Math.Round(kg * (unit == "kg" ? 1 : 2.20462262185), 5);
        Summary Result(string uk, string en, DateOnly? date = null) =>
            new(unit, days.Select(p => new DayPoint(p.Date, Display(p.Mass))).ToArray(),
                mean, bmi, slope, date, lang == "uk" ? uk : en);

        if (days.Length == 0) return Result("Немає даних", "No data");
        double yMean = days.Average(p => p.Mass);
        mean = Display(yMean);
        if (height is double h) bmi = Math.Round(days[^1].Mass / (h * h), 2);

        // Calendar distances preserve gaps between measurements.
        int[] x = days.Select(p => p.Date.DayNumber - days[0].Date.DayNumber).ToArray();
        if (days.Length < policy.MinDays || x[^1] < 14)
            return Result("Недостатньо днів для прогнозу", "Insufficient history");
        double xMean = x.Average();
        double numerator = 0, denominator = 0;
        for (int i = 0; i < days.Length; i++)
        {
            double dx = x[i] - xMean;
            numerator += dx * (days[i].Mass - yMean);
            denominator += dx * dx;
        }
        double b = numerator / denominator;
        slope = Display(b);
        if (target is not double goal) return Result("Ціль не задано", "No target");
        if (Math.Abs(goal - days[^1].Mass) < 1e-8) return Result("Ціль досягнуто", "Target reached");
        if (Math.Abs(b) < 1e-9 || (goal - days[^1].Mass) * b <= 0)
            return Result("Тенденція не веде до цілі", "No trend toward target");

        double crossing = xMean + (goal - yMean) / b;
        double ahead = crossing - (today.DayNumber - days[0].Date.DayNumber);
        if (ahead <= 0 || ahead > policy.Horizon + 1e-8)
            return Result("Поза межами прогнозу", "Outside forecast range");
        int offset = Math.Max(1, (int)Math.Ceiling(ahead - 1e-8));
        return Result("Оцінка за сталої тенденції", "Assuming a steady trend", today.AddDays(offset));
    }
}
