#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SmartStock;

internal sealed class Totals
{
    public int Count;
    public int[] Sold = new int[7];

    public void Add(int[] sold, int count = 1)
    {
        Count += count;
        for (int i = 0; i < 7; ++i) Sold[i] += sold[i];
    }
}

internal sealed class Day
{
    public readonly string Date, Location;
    public readonly int[] Sold;
    public readonly int? Weather;
    public readonly int Coins;
    public Day(string date, string location, int[] sold, int? weather, int coins)
        => (Date, Location, Sold, Weather, Coins) = (date, location, sold, weather, coins);
}

internal sealed class SalesHistory
{
    public string Profile = "";
    public string Today = "";
    public readonly List<Day> Days = new();
    private readonly Dictionary<string, Totals> byLocation = new(StringComparer.Ordinal);
    public Totals At(string location) => byLocation.TryGetValue(location, out var totals) ? totals : new Totals();

    public Totals Global()
    {
        var sum = new Totals();
        foreach (var totals in byLocation.Values) sum.Add(totals.Sold, totals.Count);
        return sum;
    }

    private static string Date(JsonElement value)
        => string.Join("-", new[] { "year", "season", "day" }.Select(part => value.GetProperty(part).GetInt32()));

    private static int[] Counts(JsonElement array)
    {
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != 7) return null;
        var counts = array.EnumerateArray().Select(x => x.GetInt32()).ToArray();
        return counts.Any(x => x < 0 || x > 10_000_000) ? null : counts;
    }

    public static SalesHistory Read(string path)
    {
        // Tiny Bookshop is the only writer of the save. Do not lock it during autosave.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var doc = JsonDocument.Parse(file);
        var root = doc.RootElement;
        var dict = root.GetProperty("_saveStringDict");
        var keys = dict.GetProperty("keyData").EnumerateArray().Select(x => x.GetString()).ToList();
        var values = dict.GetProperty("valueData");
        JsonDocument Part(string name)
        {
            int index = keys.IndexOf(name);
            if (index < 0 || index >= values.GetArrayLength()) throw new InvalidDataException(name);
            return JsonDocument.Parse(values[index].GetString()!);
        }
        using var game = Part("Gameplay.GameState");
        using var stats = Part("Gameplay.Statistics.StatisticsData");
        var history = new SalesHistory
        {
            Profile = root.GetProperty("id").ToString() + "-" + game.RootElement.GetProperty("seed").ToString(),
            Today = Date(root.GetProperty("currentDate"))
        };
        var seen = new HashSet<string>();
        foreach (var row in stats.RootElement.GetProperty("days").EnumerateArray())
        {
            string date = Date(row.GetProperty("Day"));
            if (date == history.Today || !seen.Add(date)) continue;
            var paths = row.GetProperty("LocationsVisited").GetProperty("paths");
            var sold = Counts(row.GetProperty("BooksSold"));
            // Ambiguous days cannot be attributed to one location.
            if (paths.GetArrayLength() != 1 || sold == null) continue;
            string location = paths[0].GetString();
            if (string.IsNullOrWhiteSpace(location)) continue;
            int? weather = row.TryGetProperty("weather", out var w) && w.TryGetInt32(out var weatherId) ? weatherId : null;
            int coins = row.TryGetProperty("MoneyEarned", out var c) && c.TryGetInt32(out var value) ? value : 0;
            history.Days.Add(new Day(date, location, sold, weather, coins));
        }
        if (stats.RootElement.TryGetProperty("locationData", out var data) &&
            data.TryGetProperty("keyData", out var names) && data.TryGetProperty("valueData", out var entries))
        {
            int length = Math.Min(names.GetArrayLength(), entries.GetArrayLength());
            for (int i = 0; i < length; i++)
            {
                var location = names[i].GetString();
                var sold = Counts(entries[i].GetProperty("soldBooks"));
                int n = entries[i].GetProperty("daysAtLocation").GetInt32();
                if (n > 0 && n < 1_000_000 && !string.IsNullOrWhiteSpace(location) && sold != null)
                    history.byLocation[location] = new Totals { Count = n, Sold = sold };
            }
        }
        foreach (var group in history.Days.GroupBy(d => d.Location))
        {
            var recent = new Totals();
            foreach (var row in group) recent.Add(row.Sold);
            var total = history.At(group.Key);
            if (total.Count <= recent.Count || total.Sold.Where((x,g) => x < recent.Sold[g]).Any())
                history.byLocation[group.Key] = recent;
        }
        return history;
    }

    // Fill the recent observations using daily rows first. If a day has already
    // aged out of the save's rolling buffer, use a matching learned visit by ordinal.
    // The forecast counts any remaining lifetime totals separately.
    public List<Observation> Observations(string location, Tracking tracking)
    {
        var total = At(location);
        var left = (int[])total.Sold.Clone();
        var rows = new List<Observation>();
        var starts = tracking.Completed.Where(s => s.Location == location)
            .GroupBy(s => s.Visit).ToDictionary(group => group.Key, group => group.Last());
        var recent = Days.Where(d => d.Location == location).Reverse().Take(32).ToArray();
        for (int age = 0; age < Math.Min(total.Count, 32); age++)
        {
            starts.TryGetValue(total.Count - age, out var start);
            if (start != null && !start.IsValid(true)) start = null;
            var day = age < recent.Length ? recent[age] : null;
            if (day != null && start != null && (day.Date != start.Date || !day.Sold.SequenceEqual(start.Sold!)))
                start = null;
            var sold = day?.Sold ?? start?.Sold;
            if (sold == null || sold.Where((x, g) => x > left[g]).Any()) break;
            for (int g = 0; g < 7; g++) left[g] -= sold[g];
            rows.Add(new Observation { Age = age, Sold = sold, Weather = day?.Weather ?? start?.Weather, Start = start });
        }
        return rows;
    }
}

internal sealed class Snapshot
{
    public string Date { get; set; } = "";
    public int Visit { get; set; }
    public string Location { get; set; } = "";
    public int[] Stock { get; set; } = Array.Empty<int>();
    public double[][] Chance { get; set; } = Array.Empty<double[]>();
    public double[] Price { get; set; } = Array.Empty<double>();
    public double Traffic { get; set; }
    public int? Weather { get; set; }
    public string Effects { get; set; } = "";
    public int[] Sold { get; set; }
    public int[] Remaining { get; set; }

    public bool IsValid(bool completed)
    {
        if (Stock?.Length != 7 || Chance?.Length != 7 || Traffic < 0 || Traffic > 100 ||
            string.IsNullOrWhiteSpace(Location) || Visit < 1 || (completed && Sold?.Length != 7)) return false;
        for (int g = 0; g < 7; g++)
        {
            if (Stock[g] < 0 || Stock[g] > 1024 || Chance[g] == null || Chance[g].Length <= Stock[g] ||
                Chance[g].Any(x => x < 0 || x > 1) || (completed && (Sold![g] < 0 || Sold[g] > Stock[g]))) return false;
        }
        return true;
    }

    public static Snapshot Capture(StockFrame frame, SalesHistory history)
        => new()
        {
            Date = history.Today, Location = frame.Location, Visit = history.At(frame.Location).Count + 1,
            Stock = (int[])frame.Current.Clone(), Price = (double[])frame.Price.Clone(),
            Chance = frame.Chance.Select((curve,g) => curve.Take(frame.Current[g] + 1).ToArray()).ToArray(),
            Traffic = frame.Traffic, Weather = frame.Weather, Effects = frame.Effects
        };
}

internal sealed class Tracking
{
    public Snapshot Pending { get; set; }
    public List<Snapshot> Completed { get; set; } = new();

    public bool Reconcile(SalesHistory history)
    {
        // A restored save should not inherit observations from the future.
        bool changed = Completed.RemoveAll(s => s == null || !s.IsValid(true) ||
            s.Visit > history.At(s.Location).Count) != 0;
        var pending = Pending;
        if (pending == null || pending.Date == history.Today) return changed;
        Pending = null;
        if (!pending.IsValid(false)) return true;
        var day = history.Days.Find(d => d.Date == pending.Date && d.Location == pending.Location);
        if (day == null) return true;
        int later = history.Days.SkipWhile(d => d != day).Skip(1).Count(d => d.Location == day.Location);
        if (pending.Visit != history.At(day.Location).Count - later) return true;
        pending.Sold = day.Sold;
        if (!pending.IsValid(true)) return true; // Missed shelf changes or an incompatible save.
        pending.Remaining = pending.Stock.Zip(day.Sold, (a,b) => a - b).ToArray();
        pending.Weather = day.Weather ?? pending.Weather;
        Completed.RemoveAll(s => s.Date == day.Date || (s.Location == day.Location && s.Visit == pending.Visit));
        Completed.Add(pending);
        if (Completed.Count > 512) Completed.RemoveRange(0, Completed.Count - 512);
        return true;
    }
}

public sealed class Advisor
{
    private readonly string savePath, historyPath;
    private SalesHistory history = new();
    private Dictionary<string, Tracking> profiles;
    private Tracking tracking = new();
    private Demand demand;
    public string Warning { get; private set; } = "";

    public Advisor(string releaseSavePath, string historyFilePath)
    {
        savePath = releaseSavePath;
        historyPath = historyFilePath;
        Refresh();
    }

    public void Refresh()
    {
        Warning = "";
        demand = null;
        profiles = null;
        tracking = new Tracking();
        try { history = SalesHistory.Read(savePath); }
        catch (Exception)
        {
            history = new SalesHistory();
            Warning = "Save unavailable. Using a starter estimate.";
            return;
        }
        try
        {
            if (string.IsNullOrWhiteSpace(historyPath)) return; // Learning disabled.
            if (!string.Equals(Path.GetExtension(historyPath), ".json", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFullPath(savePath), Path.GetFullPath(historyPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Use a separate JSON file for learning.");
            profiles = File.Exists(historyPath)
                ? JsonSerializer.Deserialize<Dictionary<string, Tracking>>(File.ReadAllText(historyPath)) ?? throw new InvalidDataException()
                : new Dictionary<string, Tracking>();
            if (profiles.TryGetValue(history.Profile, out var saved)) tracking = saved;
            else profiles[history.Profile] = tracking;
            if (tracking.Reconcile(history)) Persist();
        }
        catch (Exception)
        {
            // Never overwrite an unreadable model file.
            tracking = new Tracking();
            profiles = null;
            Warning = "Learning unavailable. Using game history.";
        }
    }

    public Advice Suggest(StockFrame frame)
    {
        frame.Validate();
        if (demand == null || !demand.Matches(frame)) demand = Forecast.Estimate(frame, history, tracking);
        var advice = Forecast.Calculate(frame, demand);
        advice.Warning = Warning;
        return advice;
    }

    public void Remember(StockFrame frame)
    {
        if (profiles == null) return;
        frame.Validate();
        tracking.Pending = Snapshot.Capture(frame, history);
        Persist();
    }

    private void Persist()
    {
        string temp = historyPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(historyPath))!);
            File.WriteAllText(temp, JsonSerializer.Serialize(profiles));
            File.Move(temp, historyPath, true);
        }
        catch (Exception)
        {
            Warning = "Learning file unavailable. Using game history.";
            profiles = null;
            try { File.Delete(temp); } catch (Exception) { }
        }
    }
}
