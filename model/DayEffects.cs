using System;
using System.Collections.Generic;

namespace SmartStock;

// At stocking time some effects are scheduled but the location has not activated them yet.
// Keep these separate from live modifiers. The input names come from the in-game calendar.
internal sealed class DayEffects
{
    public string Name = "";
    public int Coins;
    public int Visitors;
    public int[] Points = new int[7];

    public static DayEffects For(string location, ISet<string> events, bool orientation)
    {
        var result = new DayEffects();
        if (location == "location_Supermarket" && events.Contains("scheduledEvent_Mega Savings Day"))
        {
            result.Name = "Mega Savings Day";
            result.Coins = -1;
            result.Visitors = 15;
            Array.Fill(result.Points,10);
        }
        if (location == "location_Beach" && events.Contains("scheduledEvent_Beach Bonfire"))
        {
            result.Name = "Bonfire";
            result.Points[4] = result.Points[6] = 5;
        }
        if (location == "location_University" && orientation)
        {
            result.Name = "Orientation Week";
            result.Visitors = 10;
            Array.Fill(result.Points,-5);
            result.Points[2] = result.Points[4] = 10;
        }
        return result;
    }
}
