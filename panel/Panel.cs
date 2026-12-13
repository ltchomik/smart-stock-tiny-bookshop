#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SmartStock;

/// <summary>All rows use Core.Genre ordering. Available includes copies already shelved.</summary>
public sealed class PanelData
{
    public string Location = "";
    public string Confidence = "";
    public string Status = "";
    public string Note = "";
    public int Visits;
    public int Capacity;
    public double CurrentRevenue;
    public double TargetRevenue;
    public int[] Current = new int[7];
    public int[] Target = new int[7];
    public int[] Available = new int[7];
    public double[] Average = new double[7];
    public string[] Effects = new string[7];
    public string[] Sources = new string[7];
}

/// <summary>Created once by the behaviour. Draw runs on Unity's main thread in OnGUI.</summary>
public sealed class Panel
{
    private static readonly string[] Genres = { "Crime", "Drama", "Fact", "Fantasy", "Classics", "Kids", "Travel" };
    private static readonly int[] Tints = { 0xf88176, 0xffac6f, 0xf5d36d, 0xc5a0ef, 0xeae2d3, 0x99d985, 0x73c8f5 };
    private const int Ink = 0x132a30, Deep = 0x102329, Header = 0x234447, Stripe = 0x1b343a;
    private const int Paper = 0xfff5df, Muted = 0xbad1cb, Gold = 0xffd380, Mint = 0x95e6bd, Rose = 0xffa89d;
    private const int FullWidth = 424, SmallWidth = 240;
    private const TextAnchor Left = TextAnchor.MiddleLeft, Mid = TextAnchor.MiddleCenter, Right = TextAnchor.MiddleRight;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private bool compact, dragging;
    private PanelData pressed, request;
    private string notice;
    private float noticeUntil;
    private float dragX, dragY, anchorX = 0.92f, anchorY = 0.32f;
    private float originX, originY, scale;
    private readonly Dictionary<(int, int, TextAnchor, bool, bool), GUIStyle> styles = new();
    private GUIStyle background;

    public void ResetInput() { dragging = false; pressed = request = null; notice = null; }
    public void ToggleCompact() { compact = !compact; ResetInput(); }
    public void SwapSide() { anchorX = anchorX > .5f ? 0.32f : .92f; ResetInput(); }
    public PanelData TakeRequest() { var value = request; request = null; return value; }
    public void Notify(string text) { notice = text; noticeUntil = Time.realtimeSinceStartup + 3f; }

    private static bool NeedsFill(PanelData d)
    {
        for (int i = 0; i < 7; ++i) if (d.Current[i] != d.Target[i]) return true;
        return false;
    }

    public void Draw(PanelData d)
    {
        if (d == null) return;
        var evt = Event.current;
        if (evt == null) return;
        EventType type = evt.type;
        if (type != EventType.Repaint && type != EventType.MouseDown &&
            type != EventType.MouseUp && type != EventType.MouseDrag) return;

        float sw = Screen.width, sh = Screen.height;
        if (sw < 1 || sh < 1) return;
        float preferred = Math.Clamp(Math.Min(sw / 1550f, sh / 840f), 0.82f, 3f);
        scale = Math.Min(preferred, Math.Min(sw / (FullWidth + 22), sh / 482f));
        int width = compact ? SmallWidth : FullWidth;
        bool waiting = !string.IsNullOrWhiteSpace(d.Status);
        int height = compact ? 42 : waiting ? 102 : 458;
        float gap = 10 * scale, roomX = sw - 2 * gap - width * scale, roomY = sh - 2 * gap - height * scale;
        originX = gap + roomX * anchorX;
        originY = gap + roomY * anchorY;

        // Queue at most one action for a press and release on the same live recommendation.
        bool button = !compact && !waiting && R(13, 412, 398, 35).Contains(evt.mousePosition);
        if (notice != null && Time.realtimeSinceStartup >= noticeUntil) notice = null;
        bool enabled = !compact && !waiting && notice == null && NeedsFill(d);
        if (type != EventType.Repaint)
        {
            var mouse = evt.mousePosition;
            if (type == EventType.MouseDown)
            {
                dragging = false;
                pressed = null;
                if (evt.button == 0 && button)
                {
                    if (enabled) pressed = d;
                    evt.Use();
                    return;
                }
                if (evt.button != 0 || !R(0, 0, width, 42).Contains(mouse)) return;
                if (R(width - 42, 0, 42, 42).Contains(mouse)) ToggleCompact();
                else { dragging = true; dragX = mouse.x - originX; dragY = mouse.y - originY; }
                evt.Use();
            }
            else if (type == EventType.MouseUp && evt.button == 0 && pressed != null)
            {
                if (button && enabled && pressed == d) request = d;
                pressed = null;
                evt.Use();
            }
            else if (dragging && evt.button == 0)
            {
                anchorX = Math.Clamp((mouse.x - dragX - gap) / Math.Max(1f, roomX), 0f, 1f);
                anchorY = Math.Clamp((mouse.y - dragY - gap) / Math.Max(1f, roomY), 0f, 1f);
                if (type == EventType.MouseUp) dragging = false;
                evt.Use();
            }
            return;
        }

        Color color = GUI.color, text = GUI.contentColor, back = GUI.backgroundColor;
        try
        {
            GUI.color = GUI.contentColor = GUI.backgroundColor = Color.white;
            Box(3, 4, width, height, 0x09171c);
            Box(0, 0, width, height, Ink);
            Box(0, 0, width, 42, Header);
            // A trio of book spines doubles as a drag handle.
            Box(13, 15, 4, 15, Gold);
            Box(19, 11, 5, 19, Paper);
            Box(26, 13, 4, 17, Mint);
            string location = string.IsNullOrWhiteSpace(d.Location) ? "Stock planner" : d.Location;
            int limit = compact ? width - 83 : width - 158;
            Text(40, 0, limit, 42, location, location.Length > limit / 10 ? 14 : 17, Paper, Left, true);
            if (!compact) Text(width - 116, 0, 66, 42, "F8  hide", 12, Muted, Right);
            Box(width - 37, 7, 28, 28, R(width - 42, 0, 42, 42).Contains(evt.mousePosition) ? Stripe : Ink);
            Box(width - 29, 20, 12, 2, Paper);
            if (compact) { Box(width - 24, 15, 2, 12, Paper); return; }
            if (waiting) { Text(14, 44, width - 28, 56, d.Status, 14, Paper, Left, false, true); return; }
            DrawTable(d);
            int fill = pressed == d && button ? 0xeeb461 : button ? 0xffe4ab : Gold;
            Box(13, 412, 398, 35, enabled ? fill : Header);
            Text(13, 412, 398, 35, notice ?? (enabled ? "Apply recommendation" : "Shelves match target"),
                notice == null ? 15 : 13, notice != null ? Rose : enabled ? Deep : Mint, Mid, true);
        }
        finally
        {
            GUI.backgroundColor = back;
            GUI.contentColor = text;
            GUI.color = color;
        }
    }

    private void DrawTable(PanelData d)
    {
        int current = 0, target = 0;
        for (int i = 0; i < 7; i++) { current += d.Current[i]; target += d.Target[i]; }
        int free = Math.Max(0, d.Capacity - current);
        Text(13, 44, 184, 28, $"Shelf   {current} / {d.Capacity}    ({free} free)", 13, Paper, Left, true);
        string visits = d.Visits == 1 ? "1 visit" : $"{d.Visits} visits";
        string confidence = d.Confidence?.Trim() ?? "";
        if (confidence.Length != 0 && !confidence.Contains("confidence", StringComparison.OrdinalIgnoreCase))
            confidence += " confidence";
        Text(196, 44, 215, 28, confidence.Length == 0 ? visits : visits + "   /   " + confidence, 12, Muted, Right);
        Box(0, 73, FullWidth, 24, Deep);
        Text(13, 73, 82, 24, "Genre", 12, Muted, Left, true);
        Text(94, 73, 40, 24, "Now", 12, Muted, Mid, true);
        Text(136, 73, 50, 24, "Target", 12, Gold, Mid, true);
        Text(190, 73, 50, 24, "Move", 12, Muted, Mid, true);
        Text(243, 73, 52, 24, "Owned", 12, Muted, Mid, true);
        Text(298, 73, 52, 24, "Avg", 12, Muted, Mid, true);
        Text(351, 73, 65, 24, "Effect", 12, Muted, Mid, true);
        var pointer = Event.current.mousePosition;
        int hovered = -1;
        for (int i = 0; i < 7; i++)
        {
            int y = 97 + 26 * i;
            if (R(0, y, FullWidth, 26).Contains(pointer)) hovered = i;
            if ((i & 1) == 1) Box(0, y, FullWidth, 26, Stripe);
            Box(136, y, 50, 26, (i & 1) == 1 ? 0x41473a : 0x374035);
            Box(13, y + 6, 5, 14, Tints[i]);
            Text(24, y, 70, 26, Genres[i], 14, Paper);
            Text(94, y, 40, 26, d.Current[i].ToString(Invariant), 14, Paper, Mid);
            Text(136, y, 50, 26, d.Target[i].ToString(Invariant), 15, Gold, Mid, true);
            int move = d.Target[i] - d.Current[i];
            Text(190, y, 50, 26, move == 0 ? "OK" : Signed(move), move == 0 ? 12 : 15,
                move == 0 ? Muted : move > 0 ? Mint : Rose, Mid, move != 0);
            Text(243, y, 52, 26, d.Available[i].ToString(Invariant), 14, Muted, Mid);
            string avg = d.Visits > 0 && d.Average != null && i < d.Average.Length
                ? d.Average[i].ToString("0.0", Invariant) : "-";
            Text(298, y, 52, 26, avg, 14, Muted, Mid);
            string effect = d.Effects[i] ?? "?";
            int tint = effect.StartsWith("+", StringComparison.Ordinal) ? Mint :
                effect.StartsWith("-", StringComparison.Ordinal) || effect.StartsWith("−", StringComparison.Ordinal) ? Rose : Muted;
            Text(351, y, 65, 26, effect, effect.Length > 6 ? 11 : 13, tint, Mid);
        }

        Text(13, 280, 183, 26, $"Target   {target} / {d.Capacity}", 13, Gold, Left, true);
        Text(196, 280, 215, 26, "Hover a row for effects", 12, Muted, Right);
        Box(13, 306, 398, 5, Deep);
        float start = 13;
        for (int i = 0; i < 7 && d.Capacity > 0; i++)
        {
            float length = 398f * d.Target[i] / d.Capacity;
            if (length > 0) Box(start, 306, length, 5, Tints[i]);
            start += length;
        }

        // Estimated gross receipts, not cash on hand or net profit.
        Box(0, 323, FullWidth, 60, Deep);
        Text(13, 326, 128, 21, "Est. coins now", 12, Muted);
        Text(153, 326, 138, 21, "At target", 12, Muted);
        Text(298, 326, 113, 21, "Difference", 12, Muted, Right);
        Text(13, 345, 128, 31, Coins(d.CurrentRevenue), 20, Paper, Left, true);
        Text(153, 345, 138, 31, Coins(d.TargetRevenue), 20, Gold, Left, true);
        double gain = Math.Round(d.TargetRevenue,1) - Math.Round(d.CurrentRevenue,1);
        Text(298, 345, 113, 31, Coins(gain, true), 20, gain < -0.04999f ? Rose : Mint, Right, true);
        if (hovered < 0)
        {
            if (!string.IsNullOrWhiteSpace(d.Note)) Text(13, 383, 398, 25, d.Note, 12, Muted);
        }
        else
        {
            string source = d.Sources[hovered];
            if (string.IsNullOrWhiteSpace(source)) source = Genres[hovered] + "   /   No individual effects listed";
            Box(0, 323, FullWidth, 85, Deep);
            Text(13, 325, 398, 22, Genres[hovered] + "   /   " + (d.Visits > 0 ? d.Average[hovered].ToString("0.0", Invariant) + " sold per visit" : "First visit"), 13, Gold, Left, true);
            Text(13, 346, 398, 58, source, source.Length > 130 ? 11 : 13, Paper, Left, false, true);
        }
    }

    private static string Coins(double n, bool signed = false) =>
        !double.IsFinite(n) ? "-" : n.ToString(signed ? "+0.0;-0.0;0.0" : "0.0", Invariant);
    private static string Signed(int n) => n.ToString("+0;-0;0", Invariant);
    private static Color ColorOf(int n) => new(((n >> 16) & 255) / 255f, ((n >> 8) & 255) / 255f, (n & 255) / 255f, 1);
    private Rect R(float x, float y, float w, float h)
    {
        float left = MathF.Round(originX + x * scale), top = MathF.Round(originY + y * scale);
        return new Rect(left, top, MathF.Round(originX + (x + w) * scale) - left,
            MathF.Round(originY + (y + h) * scale) - top);
    }

    // GUI.DrawTexture is stripped in the Windows player. GUI.Label survives stripping.
    private void Box(float x, float y, float w, float h, int rgb)
    {
        if (background == null)
        {
            background = new GUIStyle();
            background.normal.background = background.hover.background = Texture2D.whiteTexture;
        }
        GUI.backgroundColor = ColorOf(rgb);
        GUI.Label(R(x, y, w, h), "", background);
    }

    private void Text(int x, int y, int w, int h, string text, int size, int rgb,
        TextAnchor anchor = Left, bool bold = false, bool wrap = false)
    {
        int px = Math.Max(8, (int)MathF.Round(size * scale));
        var key = (px, rgb, anchor, bold, wrap);
        if (!styles.TryGetValue(key, out var style))
        {
            style = new GUIStyle
            {
                alignment = anchor,
                fontSize = px,
                fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                wordWrap = wrap,
                clipping = TextClipping.Clip,
                richText = false
            };
            style.normal.textColor = style.hover.textColor = ColorOf(rgb);
            styles[key] = style;
        }
        GUI.Label(R(x, y, w, h), text, style);
    }
}
