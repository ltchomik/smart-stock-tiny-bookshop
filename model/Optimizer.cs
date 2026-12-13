#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartStock;

/// All arrays follow the game's genre order: Crime, Drama, Fact, Fantasy, Classic, Kids, Travel.
public sealed class StockFrame
{
    public string Location { get; set; } = "";
    public int Capacity { get; set; }
    public int[] Current { get; set; } = new int[7];
    public int[] Available { get; set; } = new int[7]; // Counts on shelves plus storage.
    public double[][] Chance { get; set; } = Array.Empty<double[]>(); // [genre][remaining count], 0 to 1.
    public double[] Price { get; set; } = Enumerable.Repeat(3d, 7).ToArray();
    public double Traffic { get; set; } = 1;
    public double[] Preference { get; set; } // Relative weights, if available.
    public double ReferenceChance { get; set; } = .60;
    public int? Weather { get; set; }
    public string Effects { get; set; } = "";

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Location) || Capacity < 0 || Capacity > 1024 ||
            Current?.Length != 7 || Available?.Length != 7 || Price?.Length != 7 ||
            Chance?.Length != 7 || !(Traffic >= 0 && Traffic <= 100) ||
            !(ReferenceChance > 0 && ReferenceChance <= 1) ||
            (Preference != null && (Preference.Length != 7 || Preference.Any(p => !double.IsFinite(p) || p < 0))))
            throw new ArgumentException("Invalid shop data.");
        for (int g = 0; g < 7; g++)
        {
            var limit = Math.Min(Available[g], Capacity);
            if (Current[g] < 0 || Current[g] > limit || !double.IsFinite(Price[g]) || Price[g] < 0 ||
                Chance[g] == null || Chance[g].Length <= limit ||
                Chance[g].Take(limit + 1).Any(p => !(p >= 0 && p <= 1)))
                throw new ArgumentException($"Invalid inventory, chance or price in genre {g}.");
        }
        if (Current.Sum() > Capacity) throw new ArgumentException("Shelf count exceeds capacity.");
    }
}

public sealed class Advice
{
    public int[] Target { get; internal set; } = new int[7];
    public double CurrentRevenue { get; internal set; }
    public double TargetRevenue { get; internal set; }
    public double[] Averages { get; internal set; } = new double[7];
    public int Visits { get; internal set; }
    public string Confidence { get; internal set; } = "Low";
    public string Warning { get; internal set; } = "";
}

internal static class Optimizer
{
    // Given N opportunities and k books, expected sales are
    // F(N,k) = F(N-1,k) + p(k) * (1 + F(N-1,k-1) - F(N-1,k)).
    // Mix those conditional expectations using a Poisson opportunity count.
    // Descending k leaves the previous step intact at k-1.
    internal static double[] Expected(double[] chance, int max, double mean)
    {
        var result = new double[max + 1];
        if (max == 0 || mean <= 0) return result;
        mean = Math.Min(mean, 500); // Bound work for extreme data.
        int steps = (int)Math.Ceiling(mean + 10 * Math.Sqrt(mean) + 15);
        var conditional = new double[max + 1];
        double probability = Math.Exp(-mean);
        for (int n = 1; n <= steps; ++n)
        {
            probability *= mean / n;
            for (int k = max; k > 0; --k)
            {
                conditional[k] += chance[k] * (1 + conditional[k-1] - conditional[k]);
                result[k] += probability * conditional[k];
            }
        }
        return result;
    }

    internal static double[][] Revenue(StockFrame frame, double[] mean)
    {
        var values = new double[7][];
        for (int g = 0; g < 7; g++)
        {
            values[g] = Expected(frame.Chance[g], Math.Min(frame.Capacity, frame.Available[g]), mean[g] * frame.Traffic);
            for (int k = 1; k < values[g].Length; k++) values[g][k] *= frame.Price[g];
        }
        return values;
    }

    // Bounded integer knapsack. Each transition fixes one genre's entire quantity.
    // Exact ties prefer fewer manual additions and removals. Stable iteration breaks further ties.
    internal static Advice Allocate(StockFrame frame, double[][] values)
    {
        int slots = Math.Min(frame.Capacity, frame.Available.Sum(x => Math.Min(frame.Capacity, x)));
        var best = Enumerable.Repeat(double.NegativeInfinity, slots + 1).ToArray();
        var moves = new int[slots + 1];
        var pick = new int[7, slots + 1];
        var advice = new Advice();
        best[0] = 0;
        for (int g = 0; g < 7; g++)
        {
            advice.CurrentRevenue += values[g][frame.Current[g]];
            for (int n = slots; n > 0; n--)
            {
                // Keeping k=0 is already represented by best[n].
                moves[n] += frame.Current[g];
                int limit = Math.Min(n, values[g].Length - 1);
                for (int k = 1; k <= limit; k++)
                {
                    var candidate = best[n-k] + values[g][k];
                    if (double.IsNegativeInfinity(candidate)) continue;
                    var changes = moves[n-k] + Math.Abs(k - frame.Current[g]);
                    if (candidate > best[n] + 1e-9 ||
                        (Math.Abs(candidate - best[n]) <= 1e-9 && changes < moves[n]))
                    {
                        best[n] = candidate;
                        moves[n] = changes;
                        pick[g, n] = k;
                    }
                }
            }
            moves[0] += frame.Current[g];
        }
        advice.TargetRevenue = best[slots];
        for (int g = 6; g >= 0; g--)
        {
            advice.Target[g] = pick[g, slots];
            slots -= advice.Target[g];
        }
        return advice;
    }
}

/// A visit from the game and, where possible, the matching shelf snapshot.
internal sealed class Observation
{
    public int Age;
    public int[] Sold = new int[7];
    public int? Weather;
    public Snapshot Start;
}

// Shelf edits change the allocation and current earnings, but fitting the same
// sales history each time a book moves would introduce avoidable frame stalls.
internal sealed class Demand
{
    private readonly string location, effects;
    private readonly int? weather;
    private readonly double reference;
    private readonly double[] preference;
    public readonly double[] Opportunities;
    public readonly Totals Local;
    public readonly int Tracked;

    public Demand(StockFrame frame, double[] opportunities, Totals local, int tracked)
    {
        location = frame.Location;
        effects = frame.Effects;
        weather = frame.Weather;
        preference = frame.Preference?.ToArray() ?? Array.Empty<double>();
        reference = frame.ReferenceChance;
        Opportunities = opportunities;
        Local = local;
        Tracked = tracked;
    }

    public bool Matches(StockFrame frame)
        => frame.Location == location && frame.Weather == weather && frame.Effects == effects &&
           frame.ReferenceChance == reference && preference.SequenceEqual(frame.Preference ?? Array.Empty<double>());
}

internal static class Forecast
{
    private const double Decay = .9170040432046712; // Half weight after eight location visits.
    private const double PriorVisits = 1.5;

    internal static Demand Estimate(StockFrame frame, SalesHistory history, Tracking tracking)
    {
        var local = history.At(frame.Location);
        var rows = history.Observations(frame.Location, tracking);
        var global = history.Global();
        double typicalVolume = global.Count > 0 ? global.Sold.Sum() / (double)global.Count : 14;
        double volume = (local.Sold.Sum() + 2 * typicalVolume) / (local.Count + 2);
        var overallMix = global.Sold.Select(n => (n + 2.0) / (global.Sold.Sum() + 14)).ToArray();
        double preferenceTotal = frame.Preference?.Sum() ?? 0;
        var opportunities = new double[7];
        int tracked = rows.Count(row => row.Start != null);
        for (int g = 0; g < 7; g++)
        {
            // Historical sales without shelf observations are a weak baseline only.
            // With no game preference, temper the global stock bias with a uniform prior.
            double share = preferenceTotal > 0
                ? .8 * frame.Preference![g] / preferenceTotal + .2 * overallMix[g]
                : .6 * overallMix[g] + .4 / 7;
            double sales = PriorVisits * volume * share;
            double exposure = PriorVisits * frame.ReferenceChance;
            var observed = new List<(Snapshot start, double weight)>();
            int residual = local.Sold[g];
            foreach (var row in rows)
            {
                residual -= row.Sold[g];
                double weight = Math.Pow(Decay, row.Age);
                if (frame.Weather.HasValue && row.Weather.HasValue && row.Weather != frame.Weather) weight *= .65;
                if (row.Start != null)
                {
                    // A genre that was absent tells us nothing about its demand.
                    if (row.Start.Stock[g] == 0) continue;
                    if (!string.IsNullOrEmpty(frame.Effects) && row.Start.Effects == frame.Effects) weight *= 1.15;
                    if (row.Start.Traffic <= 0) continue;
                    observed.Add((row.Start, weight));
                }
                else exposure += weight * frame.ReferenceChance;
                sales += weight * row.Sold[g];
            }
            // The game's totals can cover more days than its recent-day buffer.
            // Subtract all rows already used before adding the older per-visit average.
            int older = local.Count - rows.Count;
            if (older > 0 && residual >= 0)
            {
                double weight = Math.Pow(Decay, rows.Count) * (1 - Math.Pow(Decay, older)) / (1 - Decay);
                exposure += weight * frame.ReferenceChance;
                sales += weight * residual / older;
            }
            opportunities[g] = Fit(g, sales, exposure, observed);
        }
        return new Demand(frame, opportunities, local, tracked);
    }

    internal static Advice Calculate(StockFrame frame, Demand demand)
    {
        var local = demand.Local;
        var advice = Optimizer.Allocate(frame, Optimizer.Revenue(frame, demand.Opportunities));
        advice.Visits = local.Count;
        if (local.Count > 0) advice.Averages = local.Sold.Select(x => x / (double)local.Count).ToArray();
        advice.Confidence = demand.Tracked >= 8 ? "High" : local.Count >= 3 ? "Medium" : "Low";
        return advice;
    }

    // Fit expected opportunity count to realized sales. Depletion limits the sales
    // predicted for each observed starting stock, so stockouts can imply latent demand.
    private static double Fit(int g, double sales, double exposure, List<(Snapshot start, double weight)> samples)
    {
        double lo = 0, hi = Math.Min(500, sales / exposure);
        if (samples.Count == 0) return hi;
        for (int iter = 0; iter < 16; ++iter)
        {
            double mid = (lo + hi) / 2;
            double expected = exposure * mid;
            foreach (var (start, weight) in samples)
            {
                int k = start.Stock[g];
                expected += weight * Optimizer.Expected(start.Chance[g], k, mid * start.Traffic)[k];
            }
            if (expected < sales) lo = mid;
            else hi = mid;
        }
        return (lo + hi) / 2;
    }
}
