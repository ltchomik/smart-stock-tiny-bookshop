using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;

namespace SmartStock;

internal sealed class Notebook
{
    private const int Ink = 0x38343a, Blue = 0x405673, Light = 0x605e5b;
    private const int Paper = 0xfffdf4, Green = 0x186652, Red = 0xac4235;
    private const int Width = 406, Height = 520, Row = 33, First = 123;
    private const TextAlignmentOptions Left = TextAlignmentOptions.Left;
    private const TextAlignmentOptions Right = TextAlignmentOptions.Right;
    private const TextAlignmentOptions Mid = TextAlignmentOptions.Center;
    private static readonly string[] Genres = {"Crime","Drama","Fact","Fantasy","Classic","Kids","Travel"};
    private static readonly int[] Angles = { 6,-5,3,-4,5,-3,4 };
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private readonly Stationery art = new();
    private Panel legacy;
    private bool compact, dragging, dirty = true;
    private float ax = .917f, ay = .39f, dx, dy, until;
    private int lastHover = -99;
    private string notice;
    private PanelData shown, pressed, request;

    internal PanelData TakeRequest()
    {
        if (legacy != null) return legacy.TakeRequest();
        var click = request; request = null;
        return click;
    }
    internal void ResetInput()
    {
        legacy?.ResetInput();
        pressed = request = null;
        dragging = false; dirty = true;
        notice = null;
    }
    internal void Hide()
    {
        if (shown == null) return;
        art.Hide(); shown = null;
        ResetInput();
    }
    internal void Release()
    {
        ResetInput();
        shown = null;
        art.Dispose();
    }
    internal void ToggleCompact()
    {
        if (legacy != null) { legacy.ToggleCompact(); return; }
        compact = !compact; ResetInput();
    }
    internal void SwapSide()
    {
        if (legacy != null) { legacy.SwapSide(); return; }
        ax = ax > .5f ? .29f : .917f; ResetInput();
    }
    internal void Notify(string message)
    {
        if (legacy != null) { legacy.Notify(message); return; }
        notice = message; until = Time.realtimeSinceStartup + 3; dirty = true;
    }

    internal void Draw(PanelData data)
    {
        if (legacy == null)
        {
            try { Render(data); return; }
            catch (Exception e)
            {
                // Maintain recommendations on game builds with missing Unity UI bindings.
                Plugin.Logger.LogWarning("Paper list unavailable, using simple panel: " + e);
                legacy = new Panel();
                art.Hide();
                art.Dispose();
            }
        }
        legacy.Draw(data);
    }

    private void Render(PanelData d)
    {
        var evt = Event.current;
        if (evt == null) return;
        var type = evt.type;
        if (type != EventType.Repaint && type != EventType.MouseDown &&
            type != EventType.MouseUp && type != EventType.MouseDrag) return;
        float sw = Screen.width, sh = Screen.height;
        if (sw < 1 || sh < 1) return;
        // Keep the note between the shelves and the edge labels at the game's default zoom.
        float scale = Math.Min(Math.Clamp(Math.Min(sw/1536f,sh/864f),.78f,3.5f),
            Math.Min(sw/(Width+22),sh/(Height+26)));
        bool waiting = !string.IsNullOrWhiteSpace(d.Status);
        int w = compact ? 265 : Width, h = compact ? 65 : waiting ? 134 : Height;
        float gap = scale*10, spaceX = sw-2*gap-w*scale, spaceY = sh-2*gap-h*scale;
        float x = MathF.Round(gap+spaceX*ax), y = MathF.Round(gap+spaceY*ay);
        var m = evt.mousePosition;
        float mx = (m.x-x)/scale, my = (m.y-y)/scale;
        bool title = mx >= 2 && mx < w && my >= 3 && my <= 63;
        bool fold = title && mx >= w-54;
        bool active = !compact && !waiting;
        bool overButton = active && mx >= 56 && mx <= 350 && my >= 444 && my <= 489;
        if (notice != null && Time.realtimeSinceStartup >= until) { notice = null; dirty = true; }
        bool enabled = active && notice == null && !d.Target.SequenceEqual(d.Current);
        if (type != EventType.Repaint)
        {
            if (evt.button != 0) return;
            if (type == EventType.MouseDown)
            {
                pressed = null; dragging = false;
                if (fold) ToggleCompact();
                else if (title) { dragging = true; dx = m.x-x; dy = m.y-y; }
                else if (overButton) { if (enabled && shown == d) pressed = d; dirty = true; }
                else return;
                evt.Use();
            }
            else if (type == EventType.MouseUp && pressed != null)
            {
                if (overButton && enabled && pressed == d) request = d;
                pressed = null; dirty = true; evt.Use();
            }
            else if (dragging)
            {
                ax = Math.Clamp((m.x-dx-gap)/Math.Max(1,spaceX),0,1);
                ay = Math.Clamp((m.y-dy-gap)/Math.Max(1,spaceY),0,1);
                if (type == EventType.MouseUp) dragging = false;
                evt.Use();
            }
            return;
        }

        int row = active && mx >= 12 && mx <= Width-12 && my >= First && my < First+7*Row
            ? (int)((my-First)/Row) : -1;
        int hover = fold ? -2 : title ? -3 : overButton && enabled ? -4 : row;
        if (shown == d && !dirty && lastHover == hover && !dragging && art.Ready &&
            sw == lastW && sh == lastH && x == lastX && y == lastY) return;
        bool redraw = dirty || shown != d || lastHover != hover || !art.Ready;
        art.Open();
        art.Position(x,y,scale);
        lastX = x; lastY = y; lastW = sw; lastH = sh;
        if (!redraw) return;
        art.Begin();
        Header(d,w,h,fold);
        if (!compact)
        {
            if (waiting) art.Write(d.Status,19,63,368,58,17,Ink,Mid,0,true);
            else
            {
                Rows(d,row);
                if (row >= 0) Details(d,row);
                else Estimate(d);
                Button(d,enabled,overButton);
                art.Write(title ? "Drag to move    F7  swap sides    F8  hide" :
                    row >= 0 ? "Owned copies include books on display" : "Hover over a book for details",
                    20,490,366,20,13,Light);
            }
        }
        art.End();
        lastHover = hover; shown = d; dirty = false;
    }
    private float lastX, lastY, lastW, lastH;

    private void Header(PanelData d,int w,int h,bool fold)
    {
        art.Print("sheet",3,6,w,h,-.45f,0x191e34,.25f);
        art.Print("sheet",0,0,w,h,-.45f);
        art.Print("header",12,14,w-67,50,1.2f,0x352d30,.18f);
        art.Print("header",11,11,w-67,50,1.2f);
        string location = string.IsNullOrWhiteSpace(d.Location) ? "Stock list" : d.Location;
        art.Write(location,28,12,w-100,45,compact ? 20 : 26,Paper,Mid,1.2f);
        art.Print("tape",-3,3,71,20,15);
        if (fold) art.Print("tape",w-50,20,37,28,6,0xffebaf,.8f);
        art.Print(null,w-43,32,21,3,3,Blue);
        if (compact) art.Print(null,w-34,23,3,21,-4,Blue);
    }

    private void Rows(PanelData d,int row)
    {
        string visits = d.Visits == 1 ? "1 visit" : d.Visits+" visits";
        string confidence = (d.Confidence ?? "").Replace(" confidence","",StringComparison.OrdinalIgnoreCase);
        art.Write($"On shelf   {d.Current.Sum()} / {d.Capacity}",21,65,170,27,18,Blue,Left);
        art.Write(visits + (confidence.Length > 0 ? "   /   "+confidence+" confidence" : ""),193,65,192,27,14,Light,Right);
        Line(94,1.6f);
        art.Write("Books",22,95,110,28,16,Blue,Left);
        art.Write("Now",133,95,53,28,16,Blue);
        art.Write("Target",186,95,74,28,16,Blue);
        art.Write("Move",260,95,60,28,16,Blue);
        art.Write("Effect",319,95,70,28,16,Blue);
        for (int i=0; i<7; ++i)
        {
            int y = First+i*Row;
            if (row == i) art.Print("sheet",14,y,377,Row,-.25f,0xb9e1db,.68f);
            art.Print("book"+i,22,y+4,23,29,Angles[i],0x302729,.22f);
            art.Print("book"+i,21,y+2,23,29,Angles[i]);
            art.Write(Genres[i],50,y,84,Row,18,Ink,Left,Angles[i]*.1f);
            art.Write(d.Current[i].ToString(),134,y,51,Row,19,Ink);
            art.Print("tape",198,y+5,51,24,Angles[i]*.56f,0xffeeaf,.82f);
            art.Write(d.Target[i].ToString(),193,y,60,Row,21,Ink);
            int move = d.Target[i]-d.Current[i];
            if (move != 0) art.Write(move.ToString("+0;-0;0",Invariant),262,y,56,Row,19,move > 0 ? Green : Red);
            else Tick(290,y+17);
            string effect = d.Effects[i] ?? "?";
            int tint = effect.StartsWith("+") ? Green : effect.StartsWith("-") || effect.StartsWith("−") ? Red : Light;
            art.Write(effect,320,y,69,Row,16,tint);
            Line(y+Row,i==6 ? 1.6f : 1);
        }
    }

    private void Line(int y,float thickness)
    {
        art.Print("tape",18,y,370,thickness,(y%3-1)*.12f,0x607f95,thickness>1 ? .84f : .39f);
    }
    private void Tick(float x,float y)
    {
        art.Print(null,x-9,y+1,9,2.6f,-42,Green);
        art.Print(null,x-4,y-2,16,2.6f,48,Green);
    }

    private static string Coins(double n,bool sign = false) =>
        double.IsFinite(n) ? n.ToString(sign ? "+0.0;-0.0;0.0" : "0.0",Invariant) : "?";

    private void Estimate(PanelData d)
    {
        double gain = Math.Round(d.TargetRevenue,1)-Math.Round(d.CurrentRevenue,1);
        art.Print("coin",20,366,24,24,-5);
        art.Write("Est. coins",50,359,100,37,17,Ink,Left);
        art.Write(Coins(d.CurrentRevenue),146,359,63,37,19,Ink,Right);
        art.Print(null,218,377,20,2,3,Ink);
        art.Print(null,229,374,10,2.2f,-34,Ink);
        art.Print(null,229,380,10,2.2f,37,Ink);
        art.Write(Coins(d.TargetRevenue),247,359,63,37,21,Blue,Left);
        art.Write("("+Coins(gain,true)+")",309,359,77,37,16,gain<-.05 ? Red : Green,Right);
        var note = d.Note ?? "";
        var pieces = note.Split("   /   ");
        if (pieces.Length == 3)
        {
            art.Write(pieces[0],18,395,370,22,15,Blue);
            art.Write(pieces[1]+"     /     "+pieces[2],18,416,370,22,14,Light);
        }
        else art.Write(note,20,393,366,46,15,Light,Mid,0,true);
    }

    private void Details(PanelData d,int g)
    {
        string avg = d.Visits == 0 ? "First visit" : d.Average[g].ToString("0.0",Invariant)+" sold per visit";
        art.Write($"{Genres[g]}    /    {d.Available[g]} owned    /    {avg}",18,355,370,30,16,Blue);
        string source = d.Sources[g];
        art.Write(string.IsNullOrWhiteSpace(source) ? "No individual effects listed" : source,
            18,385,370,54,15,Ink,Mid,0,true);
    }

    private void Button(PanelData d,bool enabled,bool hovered)
    {
        bool down = enabled && hovered && pressed == d;
        int y = down ? 447 : enabled && hovered ? 441 : 443;
        if (!down) art.Print("button",57,449,294,44,.5f,0x312b24,.27f);
        if (enabled || notice != null)
        {
            art.Print("button",56,y,294,45,.5f,down ? 0xcaddde : 0xffffff);
            art.Write(notice ?? "Apply recommendation",65,y,276,44,notice == null ? 20 : 15,Paper,Mid,.5f,notice != null);
        }
        else
        {
            art.Print("sheet",56,y,294,45,.5f,0xcee0cd);
            Tick(96,y+23);
            art.Write("Shelves match target",110,y,224,44,18,Green,Mid,.5f);
        }
    }
}
