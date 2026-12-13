using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SmartStock;

// A passive Unity canvas. Only the game's live font is shared. The paper and drawings
// are original and the page never registers itself with the game's selectable controls.
internal sealed class Stationery
{
    private GameObject root;
    private RectTransform page;
    private TMP_FontAsset font;
    private readonly List<TextMeshProUGUI> labels = new();
    private readonly List<RawImage> prints = new();
    private readonly Dictionary<string, Texture2D> textures = new();
    private int labelCount, printCount;
    private static readonly Vector2 Corner = new(0,1);

    internal bool Ready => root && page && font;
    internal void Hide()
    {
        if (root && root.activeSelf) root.SetActive(false);
    }
    internal void Dispose()
    {
        if (root) Object.Destroy(root);
        root = null;
        page = null;
        font = null;
        labels.Clear(); prints.Clear();
        foreach (var tex in textures.Values) if (tex) Object.Destroy(tex);
        textures.Clear();
    }

    private TMP_FontAsset FindLettering()
    {
        // Prefer the typeface used for stock, even if other screens have other styles.
        TMP_FontAsset choice = null;
        int best = -1;
        var captions = Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None);
        foreach (var caption in captions)
        {
            if (!caption || !caption.isActiveAndEnabled || !caption.font) continue;
            string word = caption.text?.Trim();
            if (string.IsNullOrEmpty(word)) continue;
            int score = word switch {
                "In Storage" or "In Shop" or "Crime" or "Drama" or "Fantasy" or "Travel" or "Kids" => 5,
                _ when int.TryParse(word,out _) => 3,
                _ when word.Length < 28 => 1,
                _ => 0
            };
            if (score > best) { choice = caption.font; best = score; }
            if (score == 5) break;
        }
        if (!choice) choice = TMP_Settings.defaultFontAsset;
        if (!choice) throw new InvalidOperationException("Stocking screen font unavailable.");
        Plugin.Logger.LogInfo("Stock list lettering: " + choice.name);
        return choice;
    }

    internal void Open()
    {
        if (!Ready)
        {
            Dispose();
            font = FindLettering();
            root = new GameObject("Smart Stock - book list");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1020;
            Object.DontDestroyOnLoad(root);
            page = Rect("Note", root.transform);
            page.pivot = Corner;
            page.sizeDelta = new Vector2(406,520);
        }
        if (!root.activeSelf) root.SetActive(true);
    }

    internal void Position(float x, float y, float scale)
    {
        page.anchoredPosition = new Vector2(x,-y);
        page.localScale = new Vector3(scale,scale,1);
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name);
        var rect = go.AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = Corner;
        return rect;
    }

    // Pool all visuals, updating them only when the visible data or hover state changes.
    internal void Begin() { labelCount = printCount = 0; }
    internal void End()
    {
        for (int i = labelCount; i < labels.Count; i++)
            if (labels[i].gameObject.activeSelf) labels[i].gameObject.SetActive(false);
        for (int i = printCount; i < prints.Count; i++)
            if (prints[i].gameObject.activeSelf) prints[i].gameObject.SetActive(false);
    }

    private static void Place(RectTransform rect, float x, float y, float w, float h, float turn)
    {
        if (!rect.gameObject.activeSelf) rect.gameObject.SetActive(true);
        rect.anchoredPosition = new Vector2(x+w/2, -y-h/2);
        rect.sizeDelta = new Vector2(w,h);
        float a = turn * MathF.PI / 360;
        rect.localRotation = new Quaternion(0,0,MathF.Sin(a),MathF.Cos(a));
        rect.SetAsLastSibling();
    }

    private static Color Dye(int color, float opacity = 1) =>
        new Color(((color >> 16) & 255)/255f, ((color >> 8) & 255)/255f, (color & 255)/255f, opacity);

    private Texture2D Drawing(string key)
    {
        if (key == null) return Texture2D.whiteTexture;
        if (textures.TryGetValue(key, out var cached) && cached) return cached;
        var (w,h) = key switch {
            "sheet" => (406,520), "header" => (336,50), "tape" => (72,22),
            "button" => (294,43), "coin" => (21,21), _ => (24,30)
        };
        var ink = PaperArt.Paint(key,w*2,h*2);
        var tex = new Texture2D(w*2,h*2,TextureFormat.RGBA32,false);
        textures[key] = tex;
        tex.name = "Stock list - " + key;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(MemoryMarshal.Cast<byte, Color32>(ink.AsSpan()).ToArray());
        tex.Apply(false,true);
        return tex;
    }

    internal void Print(string art, float x, float y, float w, float h,
        float turn = 0, int tint = 0xffffff, float alpha = 1)
    {
        if (printCount == prints.Count)
        {
            var obj = Rect("Illustration",page).gameObject.AddComponent<RawImage>();
            obj.raycastTarget = false;
            prints.Add(obj);
        }
        var image = prints[printCount++];
        Place(image.rectTransform,x,y,w,h,turn);
        image.texture = Drawing(art);
        image.color = Dye(tint,alpha);
    }

    internal void Write(string text, float x, float y, float w, float h, float size, int ink,
        TextAlignmentOptions align = TextAlignmentOptions.Center, float turn = 0, bool wrap = false)
    {
        if (labelCount == labels.Count)
        {
            var obj = Rect("Lettering",page).gameObject.AddComponent<TextMeshProUGUI>();
            obj.raycastTarget = false;
            obj.font = font;
            obj.richText = false;
            obj.overflowMode = TextOverflowModes.Ellipsis;
            obj.enableAutoSizing = true;
            labels.Add(obj);
        }
        var label = labels[labelCount++];
        Place(label.rectTransform,x,y,w,h,turn);
        label.color = Dye(ink);
        label.fontSizeMin = Math.Min(size, 11);
        label.fontSizeMax = size;
        label.fontSize = size;
        label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        label.alignment = align;
        label.text = text ?? "";
    }
}
