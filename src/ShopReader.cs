using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using Gameplay.Statistics;
using Core.Genre;
using Framework.Save;
using Gameplay;
using Gameplay.InventorySystem;
using Gameplay.Location;
using Gameplay.GameplayEffects;
using Gameplay.StockingScreen;
using UnityEngine;

namespace SmartStock;

// All game object access stays on Unity's main thread. No sales tests or purchases are simulated in the game.
internal sealed class ShopReader
{
    private string signature;
    private StockFrame previous;
    private string[] previousEffects;
    private string[] previousSources;
    private string location;
    private double[] preferences;
    private DayEffects day = new();
    private float checkProfiles;
    private static string Join<T>(T[] values) => string.Join(",",values.Select(v => Convert.ToString(v,CultureInfo.InvariantCulture)));
    private static void Trace(string message) { if (Plugin.Diagnostics) Plugin.Logger.LogInfo(message); }
    public void Reset() { previous = null; signature = null; location = null; checkProfiles = 0; preferences = null; }
    public string SavePath()
    {
        var save = GameSave.Instance;
        string path = save.FilePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = GameSave.ToSaveFile(save.id);
        if (File.Exists(path)) return path;
        var files = Directory.GetFiles(Application.persistentDataPath, save.SaveName + ".save", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "Saves" && Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(f))) != "Backup").ToArray();
        if (files.Length == 1) return files[0];
        return path ?? "";
    }

    public string Read(StockingScreen screen, out StockFrame frame, out PanelData panel)
    {
        panel = new PanelData();
        frame = null;
        var template = screen.loadedTemplate;
        var inv = Inventory.Instance;
        var game = GameState.Instance;
        var curve = SalesCurve.instance;
        if (!template || inv == null || game == null || !curve) return null;
        string id = template._path;
        if (string.IsNullOrEmpty(id)) id = game.selectedLocation;
        if (string.IsNullOrEmpty(id)) return null;
        var shelves = inv.ShelfManagerInstance;
        int cap = shelves.totalCapacity._value;
        if (cap <= 0 || cap > 1024) return null;
        var current = new int[7];
        var owned = new int[7];
        var stock = inv.Storage;
        var shop = shelves.InShelves;
        for (int g=0;g<7;g++)
        {
            current[g] = shop[g]._value;
            owned[g] = current[g] + stock[g]._value;
        }
        if (current.Sum() != shelves.totalBooksInShop._value || current.Sum() > cap) return null;
        var priceProp = inv.MoneyPerBook.Get();
        int price = priceProp ? priceProp.GetValueInt() : 3;
        var weather = Core.WeatherManager.todaysWeather;
        var visitorProp = template.visitorCountBoost;
        double traffic = VisitorMultiplier(visitorProp);
        var min = curve.minSaleChance; var max = curve.maxSaleChance;
        var mods = new float[7];
        var checks = new float[7];
        for (int g=0;g<7;g++)
        {
            var genre=(Genre)g;
            var prop = curve._genres[g];
            mods[g] = prop ? prop.GetModifierPercentage() : 0;
            checks[g] = curve.EvaluateNormalized(5,genre);
        }
        if (location != id || Time.realtimeSinceStartup >= checkProfiles)
        {
            bool debug = location != id;
            location = id;
            checkProfiles = Time.realtimeSinceStartup + 6;
            preferences = Preferences(template,debug);
        }
        var extras = new int[7];
        if (day.Name.Length > 0)
        {
            if (day.Coins != 0 && !AlreadyActive(priceProp,day.Name)) price = Math.Max(0,price+day.Coins);
            if (day.Visitors != 0 && !AlreadyActive(visitorProp,day.Name)) traffic += day.Visitors / 100d;
            for (int g=0;g<7;g++)
                if (day.Points[g] != 0 && !AlreadyActive(curve._genres[g],day.Name))
                {
                    extras[g] = day.Points[g];
                    mods[g] += extras[g];
                }
        }
        var effects = FormattableString.Invariant($"{weather} {price} {traffic:0.000} {Join(mods)} {Join(checks)} {day.Name}");
        string key = $"{id}/{cap}/{Join(owned)}/{effects}/{min?.GetValue()}/{max?.GetValue()}/{Join(preferences ?? Array.Empty<double>())}";
        string change = key + "/" + Join(current);
        panel.Location = template.GetName();
        if (string.IsNullOrWhiteSpace(panel.Location)) panel.Location = id.Replace("location_","").Replace("_"," ");
        panel.Current = current; panel.Capacity = cap; panel.Available = owned;
        string activity = day.Name == "" ? weather.ToString() : weather + " / " + day.Name;
        panel.Note = $"{activity}   /   {price} coins per book   /   Visitors {traffic-1:+0%;-0%;0%}";
        if (signature == key && previous != null)
        {
            panel.Effects = previousEffects;
            panel.Sources = previousSources;
            frame = previous;
            if (!frame.Current.SequenceEqual(current))
            {
                frame = new StockFrame {Location=id,Capacity=cap,Current=current,Available=owned,Price=previous.Price,
                    Weather=previous.Weather,Effects=effects,Traffic=traffic,Preference=preferences,Chance=previous.Chance,ReferenceChance=previous.ReferenceChance};
                previous = frame;
            }
            return change;
        }
        var chance = new double[7][];
        Trace($"Live: {id} / {game.selectedLocation} | {weather}, money {price} [{priceProp?.path}], visitors {Describe(visitorProp)}, boundaries {Describe(min)} / {Describe(max)}");
        for (int g=0;g<7;g++)
        {
            var genre = (Genre)g;
            var prop = curve._genres[g];
            var probabilities = chance[g] = new double[Math.Min(owned[g],cap)+1];
            for (int k=1;k<probabilities.Length;k++)
            {
                float p = curve.EvaluateNormalized(k,genre);
                if (!float.IsFinite(p) || p < -.001 || p > 1.001) throw new InvalidDataException("Unexpected normalized probability: "+p);
                probabilities[k] = extras[g] == 0 ? Math.Clamp(p,0,1) :
                    Math.Clamp(p + extras[g]/100d,(min?.GetValue() ?? 0)/100d,(max?.GetValue() ?? 100)/100d);
            }
            panel.Effects[g] = (mods[g] / 100d).ToString("+0%;-0%;0%", CultureInfo.InvariantCulture);
            try
            {
                var lines = prop ? prop.GetDescriptionOfMyIncomingEffects() : "";
                panel.Sources[g] = string.Join("   /   ", (lines ?? "").Split(new[]{"<br>", "<br/>","\n"},StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
            catch { panel.Sources[g] = ""; }
            if (extras[g] != 0) panel.Sources[g] = $"{extras[g]:+0;-0}% from {day.Name}   " + panel.Sources[g];
            if (Plugin.Diagnostics)
                Trace($"{genre}: {current[g]}/{owned[g]} invTotal={inv.TotalBooks(genre)}, property {Describe(prop)}, sale {GenreUtility.ToSaleChance(genre)}, curve at n={current[g]} {curve.Evaluate(current[g],genre)} norm {curve.EvaluateNormalized(current[g],genre)}, 1/5/10 {curve.EvaluateNormalized(1,genre)}/{checks[g]}/{curve.EvaluateNormalized(10,genre)}");
        }
        frame = new StockFrame {Location=id, Capacity=cap, Current=current, Available=owned, Chance=chance,ReferenceChance=.52,
            Price=Enumerable.Repeat((double)price,7).ToArray(), Weather=(int)weather, Effects=effects,Traffic=traffic,Preference=preferences};
        previous = frame; previousEffects = panel.Effects; previousSources = panel.Sources; signature = key;
        return change;
    }

    private static string Describe(BoostableProperty p) => p ? $"{p.path}:val={p.GetValue()},mod={p.GetModifierPercentage()},boosts={p.Boosts?.Count}" : "-";
    private static double VisitorMultiplier(BoostableProperty prop)
    {
        if (!prop) return 1;
        double factor = prop.GetValue();
        return double.IsFinite(factor) ? Math.Clamp(factor,0,10) : 1;
    }

    // Read templates only. Spawning a visitor or rolling a sales test would change game state.
    private static bool AlreadyActive(BoostableProperty property,string eventName)
    {
        if (!property) return false;
        var boosts = property.Boosts;
        if (boosts == null) return false;
        for (int i=0;i<boosts.Count;i++)
        {
            var name = boosts[i]?.GameplayEffectName();
            if (name != null && name.Replace(" ","").Contains(eventName.Replace(" ",""),StringComparison.OrdinalIgnoreCase)) return true;
        }
        return property.GetDescriptionOfMyIncomingEffects()?.Contains(eventName,StringComparison.OrdinalIgnoreCase) == true;
    }
    private double[] Preferences(LocationTemplate template,bool debug)
    {
        day = new DayEffects();
        try
        {
            var profiles = Resources.FindObjectsOfTypeAll<LocationVisitorProfile>();
            var weights = new double[7];
            int matched = 0;
            var today = DayData.Today?.events;
            var events = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (today != null) for (int i=0;i<today.Count;i++) events.Add(today[i]);
            day = DayEffects.For(location,events,false);
            bool orientation = false;
            for (int i=0;i<profiles.Length;i++)
            {
                var profile = profiles[i];
                var places = profile.locationTemplates;
                if (places == null) continue;
                bool here = false;
                for (int j=0;j<places.Count;j++) if (places[j] == template) { here = true; break; }
                if (!here) continue;
                matched++;
                var entries = profile.locationVisitorProfiles;
                if (entries == null) continue;
                string key = profile.name.Replace("locationVisitorConfig_","");
                bool special = events.Contains("scheduledEvent_"+key) || key == "Mega Savings Day Visitors" && events.Contains("scheduledEvent_Mega Savings Day");
                bool active = profile.IsAvailable() || profile.condition?.Evaluate() == true;
                if (key == "Orientation Day University" && active) orientation = true;
                bool basic = key.Contains("Visitors Base") || key.Contains("Base Visitors");
                if (debug && Plugin.Diagnostics) Trace($"Profile {profile.name}: {entries.Length} entries, active {active}, base {basic}, event {special}, cond {profile.condition?.Evaluate()}, total {profile.Total}, factor {profile.dynamicFloat?.currentValue}");
                if (!active && !basic && !special) continue;
                double factor = Math.Max(0,profile.dynamicFloat?.currentValue ?? 1);
                for (int j=0;j<entries.Length;j++)
                {
                    var entry = entries[j];
                    var v = entry.Template;
                    if (!v) continue;
                    int a = (int)v.preference01, b = (int)v.preference02;
                    if (debug && Plugin.Diagnostics) Trace($"Visitor {v.name}: {a}/{b} x{entry.count}");
                    if (a >= 0 && a < 7) weights[a] += entry.count * factor;
                    if (b >= 0 && b < 7) weights[b] += entry.count * factor;
                }
            }
            day = DayEffects.For(location,events,orientation);
            if (debug) Trace($"Profiles {matched}/{profiles.Length}: {Join(weights)}, event {day.Name}");
            return weights.Sum() > 0 ? weights : null;
        }
        catch(Exception ex) { if(debug) Trace("Visitor profiles unavailable: " + ex.Message); return null; }
    }
}
