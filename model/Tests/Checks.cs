#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Security.Cryptography;
using SmartStock;

internal static class Checks
{
    private static int assertions;
    private static readonly string Work = Path.Combine(Path.GetTempPath(), "SmartStock-" + Guid.NewGuid().ToString("N"));

    private static void Assert(bool test, string message)
    {
        if (!test) throw new Exception(message);
        assertions++;
    }
    private static void Near(double actual, double expected, string name)
        => Assert(Math.Abs(actual - expected) < 1e-7, $"{name}: expected {expected}, got {actual}");

    private static StockFrame Frame(int cap = 40)
        => new()
        {
            Capacity = cap, Location = "location_Beach", Available = Enumerable.Repeat(cap, 7).ToArray(),
            Chance = Enumerable.Range(0, 7).Select(_ => Enumerable.Range(0, cap+1)
                .Select(n => n == 0 ? 0 : Math.Min(.92, .21 + n * .07)).ToArray()).ToArray()
        };

    private static void AllocationChecks()
    {
        Near(Optimizer.Expected(new[] { 0d, .8 }, 1, 2.6)[1], 1 - Math.Exp(-.8 * 2.6), "one slot");
        Near(Optimizer.Expected(new[] { 0d, 1d, 1d }, 2, 1.5)[2], 2 - 3.5 * Math.Exp(-1.5), "two slots");
        Near(Optimizer.Expected(new[] { 0d, 0d, 1d }, 2, 2.6)[2], 1 - Math.Exp(-2.6), "remaining stock chance");
        Near(Optimizer.Expected(new[] { 0d, .3, .7 }, 2, 0)[2], 0, "empty day");
        Near(Optimizer.Expected(new[] { 0d, .5, .8 }, 2, 500)[2], 2, "high demand");
        var random = new Random(3490);
        for (int test = 0; test < 250; test++)
        {
            var frame = Frame(random.Next(10));
            for (int g = 0; g < 7; g++)
            {
                frame.Available[g] = random.Next(6);
                frame.Current[g] = Math.Min(frame.Capacity - frame.Current.Sum(), random.Next(frame.Available[g] + 1));
                frame.Price[g] = random.Next(0, 5);
            }
            var mean = Enumerable.Range(0, 7).Select(_ => (double)random.Next(4)).ToArray();
            var values = Optimizer.Revenue(frame, mean);
            var dp = Optimizer.Allocate(frame, values);
            int slots = Math.Min(frame.Capacity, frame.Available.Sum());
            double best = -1;
            int moves = int.MaxValue;
            void Enumerate(int g, int left, double revenue, int changes)
            {
                if (g == 7)
                {
                    if (left == 0 && (revenue > best + 1e-9 || (Math.Abs(revenue - best) <= 1e-9 && changes < moves)))
                        (best, moves) = (revenue, changes);
                    return;
                }
                for (int k = 0; k <= Math.Min(left, frame.Available[g]); k++)
                    Enumerate(g+1, left-k, revenue+values[g][k], changes+Math.Abs(k-frame.Current[g]));
            }
            Enumerate(0, slots, 0, 0);
            Near(dp.TargetRevenue, best, "DP versus enumeration");
            Near(dp.Target.Select((k,g) => values[g][k]).Sum(), best, "backtrack");
            Assert(dp.Target.Sum() == slots, "slot count");
            Assert(dp.Target.Select((k,g) => Math.Abs(k-frame.Current[g])).Sum() == moves, "manual move tie-break");
        }
        Console.WriteLine("250 exhaustive small-inventory comparisons and analytic probability checks passed.");
    }

    private static void ShelfChecks()
    {
        static int[] Counts(int[] books) => Enumerable.Range(0, 7).Select(g => books.Count(b => b == g)).ToArray();
        static void Reject(int[] slots, int[] target, int[] owned)
        {
            try { ShelfPlan.Build(slots, target, owned); }
            catch (ArgumentException) { Assert(true, "invalid layout rejected"); return; }
            throw new Exception("Accepted an invalid shelf plan.");
        }
        int[] zero = new int[7], one = Counts(new[] { 0 }), empty = { -1 };
        Reject(null!, zero, zero);
        Reject(empty, null!, zero);
        Reject(empty, zero, null!);
        Reject(empty, new int[6], zero);
        Reject(empty, zero, new int[8]);
        Reject(new[] { -2 }, zero, zero);
        Reject(new[] { 7 }, zero, zero);
        Reject(new[] { 0, 0 }, one, one);
        Reject(empty, zero, one);
        Reject(empty, one, Counts(new[] { 1 }));
        Reject(empty, Counts(new[] { 0, 1 }), Counts(new[] { 0, 1 }));
        Reject(empty, new[] { -1, 2, 0, 0, 0, 0, 0 }, Counts(new[] { 1, 1 }));
        Reject(empty, zero, new[] { -1, 1, 0, 0, 0, 0, 0 });
        Assert(ShelfPlan.Build(empty, zero, zero).SequenceEqual(empty), "empty inventory");
        Assert(ShelfPlan.Build(empty, one, Enumerable.Repeat(int.MaxValue, 7).ToArray())[0] == 0, "wide inventory totals");
        Assert(ShelfPlan.Build(new[] { 3, -1, 3, 4 }, Counts(new[] { 1, 3, 4, 6 }), Counts(new[] { 1, 3, 3, 4, 6 }))
            .SequenceEqual(new[] { 3, 1, 6, 4 }), "retain earliest copies and group new books");

        var random = new Random(78145);
        for (int trial = 0; trial < 1000; trial++)
        {
            int capacity = random.Next(101);
            var books = Enumerable.Range(0, random.Next(150)).Select(_ => random.Next(7)).ToArray();
            var owned = Counts(books);
            var target = Counts(books.OrderBy(_ => random.Next()).Take(capacity).ToArray());
            var current = books.Take(random.Next(capacity + 1)).Concat(Enumerable.Repeat(-1, capacity))
                .Take(capacity).OrderBy(_ => random.Next()).ToArray();
            var original = current.ToArray();
            var wanted = target.ToArray();
            var before = Counts(current);
            var result = ShelfPlan.Build(current, target, owned);
            Assert(!ReferenceEquals(current, result) && current.SequenceEqual(original) && target.SequenceEqual(wanted)
                && owned.SequenceEqual(Counts(books)), "unchanged inputs");
            Assert(result.Length == capacity && result.All(b => b >= -1 && b < 7) && Counts(result).SequenceEqual(target),
                "valid slots and exact genre totals");
            int kept = result.Where((b, i) => b >= 0 && b == current[i]).Count();
            Assert(kept == before.Zip(target, Math.Min).Sum(), "maximum number of copies kept in place");
            var filled = result.Where((b, i) => b < 0 || b != current[i]).Select(b => b < 0 ? 7 : b);
            Assert(filled.SequenceEqual(filled.OrderBy(b => b)), "new books grouped with remaining blanks last");
            Assert(result.SequenceEqual(ShelfPlan.Build(current, target, owned)), "repeatable layout");
            Assert(result.SequenceEqual(ShelfPlan.Build(result, target, owned)), "already stocked layout");
        }
        Console.WriteLine("1,000 randomized shelf placements plus inventory and validation checks passed.");
    }

    private static void GameChecks(string path, bool checkPrefix)
    {
        byte[] before = SHA256.HashData(File.ReadAllBytes(path));
        var history = SalesHistory.Read(path);
        var global = history.Global();
        Console.WriteLine($"Loaded real game data: {global.Count} visits, {global.Sold.Sum()} books total. Recent {history.Days.Count} days earned {history.Days.Sum(d => d.Coins)}.");
        if (checkPrefix)
        {
            Assert(history.Days.Count >= 14, "14 days required for this snapshot");
            var prefix = history.Days.Take(14);
            Assert(prefix.Sum(d => d.Sold.Sum()) == 206 && prefix.Sum(d => d.Coins) == 618, "original 14-day totals");
            Assert(prefix.Count(d => d.Location == "location_Beach") == 5, "beach visits");
            Assert(Enumerable.Range(0, 7).Select(g => prefix.Where(d => d.Location == "location_Beach")
                .Sum(d => d.Sold[g])).SequenceEqual(new[] { 25, 0, 2, 17, 4, 27, 1 }), "beach sales by genre");
            Console.WriteLine("First 14 completed days verified: 206 sales, 618 coins, all seven Beach totals matched.");
        }
        Assert(history.Days.All(d => d.Date != history.Today), "unfinished day excluded");
        var a = new Advisor(path, Path.Combine(Work, "live.json"));
        var frame = Frame();
        var beach = a.Suggest(frame);
        Assert(beach.Warning == "", "parse game data");
        Assert(beach.Visits == history.At(frame.Location).Count, "visit count");
        Assert(beach.Target.Sum() == 40, "capacity");
        frame.Current = (int[])beach.Target.Clone();
        var filled = a.Suggest(frame);
        Near(filled.CurrentRevenue, beach.TargetRevenue, "forecast continuity");
        Assert(filled.Target.SequenceEqual(beach.Target), "stable stocking");
        frame.Location = "location_Waterfront";
        var water = a.Suggest(frame);
        if (checkPrefix) Assert(!water.Target.SequenceEqual(beach.Target), "local demand changes targets");
        else Assert(water.Visits == history.At(frame.Location).Count, "second location visit count");
        frame.Price = Enumerable.Repeat(6.0, 7).ToArray();
        Near(a.Suggest(frame).TargetRevenue, 2 * water.TargetRevenue, "pay modifier");
        frame.Traffic = 1.5;
        Assert(a.Suggest(frame).TargetRevenue > 2 * water.TargetRevenue, "traffic modifier");
        frame.Location = "location_Unvisited";
        frame.Preference = Enumerable.Repeat(1.0, 7).ToArray();
        var cold = a.Suggest(frame);
        Assert(cold.Visits == 0 && cold.Confidence == "Low" && cold.TargetRevenue > 0, "cold start");
        frame.Preference = new[] { 0d, 1, 0, 0, 0, 0, 0 };
        Assert(a.Suggest(frame).Target[1] > cold.Target[1], "prior preference");
        frame.Chance[1] = new double[41];
        Assert(a.Suggest(frame).Target[1] == 0, "no sale chance");
        frame.Current = new int[7];
        frame.Available = new[] { 0, 0, 2, 1, 5, 1, 0 };
        Assert(a.Suggest(frame).Target.SequenceEqual(frame.Available), "insufficient stock");
        frame.Available = new int[7];
        Assert(a.Suggest(frame).Target.Sum() == 0, "empty store");
        frame.Available[2] = 4;
        frame.Chance[2][2] = double.NaN;
        bool rejected = false;
        try { a.Suggest(frame); } catch (ArgumentException) { rejected = true; }
        Assert(rejected, "invalid probability");
        Assert(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))), "game save integrity");
        Console.WriteLine("Read-only game checks passed, including location, inventory, price, traffic and preference changes.");
    }

    private static string Fixture(int day, int count, int sold, int older, int seed = 12)
    {
        object Date(int i) => new { day = i, season = 1, year = 0 };
        int[] Array7(int k) => new[] { k, 0, 0, 0, 0, 0, 0 };
        var stats = new
        {
            days = new[]
            {
                new { Day = Date(day - 1), LocationsVisited = new { paths = new[] { "location_Beach" } },
                    BooksSold = Array7(sold), weather = 0, MoneyEarned = 3 * sold },
                new { Day = Date(day), LocationsVisited = new { paths = Array.Empty<string>() },
                    BooksSold = Array7(0), weather = 1, MoneyEarned = 0 }
            },
            locationData = new { keyData = new[] { "location_Beach" }, valueData = new[] { new { daysAtLocation = count, soldBooks = Array7(sold + older) } } }
        };
        var dict = new { keyData = new[] { "Gameplay.GameState", "Gameplay.Statistics.StatisticsData" },
            valueData = new[] { JsonSerializer.Serialize(new { seed }), JsonSerializer.Serialize(stats) } };
        return JsonSerializer.Serialize(new { id = 1, currentDate = Date(day), _saveStringDict = dict });
    }

    private static void TrackingChecks()
    {
        string path = Path.Combine(Work, "synthetic.save"), learning = Path.Combine(Work, "learning.json");
        File.WriteAllText(path, Fixture(1, 1, 4, 0));
        var advisor = new Advisor(path, learning);
        var frame = Frame();
        frame.Effects = "test"; frame.Weather = 0;
        frame.Current[0] = 3;
        advisor.Remember(frame);
        frame.Current[0] = 4;
        advisor.Remember(frame);
        Tracking Read() => JsonSerializer.Deserialize<Dictionary<string, Tracking>>(File.ReadAllText(learning))!["1-12"];
        Assert(Read().Pending!.Stock[0] == 4, "latest stock persisted");
        advisor.Refresh();
        Assert(Read().Completed.Count == 0, "pending not learned");
        File.WriteAllText(path, Fixture(2, 2, 4, 4));
        advisor.Refresh();
        advisor.Refresh();
        var learned = Read();
        Assert(learned.Completed.Count == 1 && learned.Pending == null && learned.Completed[0].Remaining![0] == 0, "stockout persisted once");
        Assert(advisor.Suggest(frame).Visits == 2 && advisor.Suggest(frame).Averages[0] == 4, "lifetime reconciliation");
        Assert(advisor.Suggest(frame).CurrentRevenue > new Advisor(path, Path.Combine(Work, "empty.json")).Suggest(frame).CurrentRevenue, "stockout raises demand");
        advisor.Remember(frame);
        File.WriteAllText(path, Fixture(3, 3, 3, 8));
        advisor.Refresh();
        Assert(Read().Completed.Count == 2 && Read().Completed[1].Remaining![0] == 1, "unsold stock retained");
        Assert(SalesHistory.Read(path).Observations(frame.Location, Read()).Count == 2, "aged-out visit recovered from private history");
        File.WriteAllText(path, Fixture(1, 1, 4, 0));
        advisor.Refresh();
        Assert(Read().Completed.Count == 0, "rollback removes future samples");
        advisor.Remember(frame);
        File.WriteAllText(path, Fixture(2, 2, 7, 4));
        advisor.Refresh();
        Assert(Read().Completed.Count == 0, "impossible sales ignored");
        File.WriteAllText(learning, "broken");
        advisor.Refresh();
        advisor.Remember(frame);
        Assert(File.ReadAllText(learning) == "broken" && advisor.Warning.Length > 0, "bad history preserved");
        File.WriteAllText(path, "corrupt");
        advisor.Refresh();
        Assert(advisor.Suggest(frame).Warning.Length > 0 && advisor.Suggest(frame).Target.Sum() == 40, "missing save fallback");
        Console.WriteLine("Learning checks passed for restocking, repeated reads, rollover, rollback and damaged files.");
    }

    public static void Main(string[] args)
    {
        Directory.CreateDirectory(Work);
        try
        {
            AllocationChecks();
            ShelfChecks();
            var special = new System.Collections.Generic.HashSet<string>{"scheduledEvent_Mega Savings Day","scheduledEvent_Beach Bonfire"};
            var market = DayEffects.For("location_Supermarket",special,false);
            Assert(market.Coins == -1 && market.Visitors == 15 && market.Points.All(x => x==10),"savings adjustments");
            Assert(DayEffects.For("location_Beach",special,false).Points.SequenceEqual(new[]{0,0,0,0,5,0,5}),"bonfire adjustments");
            Assert(DayEffects.For("location_University",special,true).Points.SequenceEqual(new[]{-5,-5,10,-5,10,-5,-5}),"orientation adjustments");
            Assert(DayEffects.For("location_Lighthouse",special,true).Name == "", "no effect leak");
            TrackingChecks();
            if (args.Length > 0) GameChecks(args[0], args.Contains("--original-prefix"));
            Console.WriteLine($"PASS {assertions} checks.");
        }
        finally
        {
            foreach (string f in Directory.EnumerateFiles(Work)) File.Delete(f);
            Directory.Delete(Work);
        }
    }
}
