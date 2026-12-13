#nullable disable
using System;

namespace SmartStock;

public static class ShelfPlan
{
    private const int Genres = 7;

    /// Returns a new layout in physical slot order. Owned counts include shelved copies.
    public static int[] Build(int[] current, int[] target, int[] owned)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(owned);
        if (target.Length != Genres || owned.Length != Genres)
            throw new ArgumentException("Expected seven genre counts.");

        long supply = 0, requested = 0;
        for (int g = 0; g < Genres; ++g)
        {
            if (owned[g] < 0 || target[g] < 0 || target[g] > owned[g])
                throw new ArgumentException("Invalid inventory or unavailable target.");
            supply += owned[g];
            requested += target[g];
        }
        if (requested != Math.Min(current.Length, supply))
            throw new ArgumentException("Targets must fill the available shelf space up to the owned quantity.", nameof(target));

        // Each genre can retain at most min(current count, target count) copies.
        // Reserve those slots before assigning any empty or vacated slots.
        var result = (int[])current.Clone();
        var remaining = (int[])target.Clone();
        var seen = new int[Genres];
        for (int i = 0; i < current.Length; ++i)
        {
            int g = current[i];
            if (g == -1) continue;
            if (g < 0 || g >= Genres || ++seen[g] > owned[g])
                throw new ArgumentException("Invalid shelf genre or more copies shelved than owned.", nameof(current));
            if (remaining[g] > 0) --remaining[g];
            else result[i] = -1;
        }

        int next = 0;
        for (int i = 0; i < result.Length; ++i)
        {
            if (result[i] != -1) continue;
            while (next < Genres && remaining[next] == 0) ++next;
            if (next == Genres) break;
            result[i] = next;
            --remaining[next];
        }
        return result;
    }
}
