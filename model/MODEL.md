# How Smart Stock chooses a mix

The target is estimated **gross book revenue for one selling day** at the selected location. Buying costs, travel fees and non-book income are excluded. If every book pays the same amount, the best mix for expected revenue also sells the most books on average.

## Reading the panel

- The average for each genre is the total sold there divided by completed visits. It describes past sales and can understate demand if books ran out.
- The suggested count is a whole number. A genre may get zero copies. The optimizer fills as many slots as your inventory allows and prefers fewer manual changes when earnings tie.
- Current and target earnings use the same forecast. The difference is an estimate. Random visits, story events, special customer requests and changes during the day can affect the actual outcome.
- Confidence describes the amount of history available. Low means fewer than three visits. Medium means at least three. High requires eight visits with matching starting stock records. These labels do not give a measured prediction error.

## Estimating demand

Smart Stock reads completed daily records and lifetime location totals from the active save. The game stores seven counts per day ordered Crime, Drama, Fact, Fantasy, Classics, Kids and Travel. Smart Stock skips the current day and avoids assigning ambiguous days to a single location. Recent sales are subtracted from lifetime totals before using the older average, so each sale is counted once.

The model gives recent visits more influence, halving the weight after eight visits to the same location. It uses up to 32 individual visits, then combines older visits as a weighted average. Visits with different weather receive 65% weight when both weather values are known. A matching recorded effect description adds 15% to a visit's weight. This changes how much evidence a visit contributes. The effect itself enters the current probability curve or payout only once.

For sparse history the model mixes in the equivalent of 1.5 visits using available visitor preferences and your overall sales mix. If the game does not supply preference weights, the starting mix uses 60% overall sales and 40% equal shares. A completely new save starts with an assumed 14 sales per day. For visits without a shelf snapshot, the plugin uses a 52% reference probability to convert prior sales into shopping opportunities. The standalone library defaults to 60% if a caller supplies no reference. These are modeling assumptions.

The 52% value is the rounded harmonic mean of internal curve values at the stock levels traversed by 413 sales across 17 locally matched visits. It is a calibration assumption. We cannot observe every failed purchase attempt. The first build generally underestimated demand in those visits, and the new calibration has not yet been evaluated on independent visits.

On game version 1.1.16, the internal sales curve and the genre utility returned identical percentages. The stocking tooltips for Crime, Kids and Classic showed values around 20 percentage points lower. The model uses the internal curve as a predictor, and reports only the bonus in the Effect column. The actual chance per customer remains uncertain.

The adapter reads live modifiers and also anticipates three location events using the [Tiny Bookshop location effects table](https://tiny-bookshop.fandom.com/wiki/Locations). Mega Savings Day, Beach Bonfire and University Orientation Week are applied to their own locations when detected. The adapter checks the named live boosts to avoid adding a scheduled bonus twice. Other story or visitor effects that only activate after opening may be missed.

## Learning from your shop

With learning enabled, Smart Stock stores the latest observed stock, chances, payout, traffic, location and available condition details in a separate local JSON file. On the next stocking screen it matches the snapshot to a completed day by profile, date, location and visit number. Sold counts come from the game. Remaining stock is inferred by subtracting sales from the last observed starting counts. Incompatible records are skipped. A missed last-second shelf change can still affect an observation.

The model accounts for how many copies were available and their sale probabilities as the shelf emptied. Selling out can support a higher demand estimate. A genre that was absent provides no direct evidence of zero demand. The file retains up to 512 matched visits per save profile and one pending snapshot. Disabling learning leaves the game's own sales history available.

## Comparing allocations

The model approximates shopping opportunities independently for each genre with a Poisson distribution. For each possible starting count it computes expected sales as books disappear. A successful purchase reduces stock by one, changing the chance for the next opportunity. A failed purchase leaves the shelf unchanged. The forecast uses the current probability curve, traffic multiplier and price supplied by the game adapter. Missing traffic information defaults to a neutral multiplier. The default payout is three coins.

Dynamic programming compares every feasible quantity per genre for every capacity up to the current shelf limit. It finds the highest modeled revenue for the number of books that fit. It cannot predict the actual sequence of customers, substitutions across genres, or discretionary in-game recommendations.

## Applying a recommendation

Each click uses the target on screen. The plugin checks the location, capacity, counts, available inventory and model inputs again before making changes. For each genre it keeps the smaller of the current count and target count in their slots. This preserves the maximum possible number of matching slots. It returns any excess to storage and assigns the remaining targets to the open slots in genre order. The game chooses the individual titles for new placements.

The plugin checks the resulting slots and counts against the target and verifies that each genre's total across storage and shelves is unchanged. If a placement fails and the totals still balance, it attempts to restore the initial genre layout through the same game methods. Individual titles may differ after a reversal. No save files are edited by the placement code.

## Running the independent checks

The tests need the .NET 6 SDK and no game libraries. From this folder run

```powershell
dotnet build Tests/Checks.csproj -c Release --configfile Tests/NuGet.Config
dotnet Tests/bin/Release/net6.0/Checks.dll
```

To include read-only checks for a compatible save, append its quoted full path to the second command. The optional `--original-prefix` flag checks a specific 14-day reference history. Omit it for other saves. The comparison of 250 small randomized inventories against exhaustive enumeration checks the allocation algorithm. It does not measure how accurately customer behavior is forecast.
