using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using Gameplay.StockingScreen;
using Il2CppInterop.Runtime.Attributes;
using Object = UnityEngine.Object;

namespace SmartStock;

[BepInPlugin("local.tinybookshop.smartstock", "Smart Stock", "1.3.0-beta.1")]
[BepInProcess("Tiny Bookshop.exe")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static bool Learn, Diagnostics, InitiallyVisible;
    public override void Load()
    {
        Logger = Log;
        Learn = Config.Bind("Advisor", "Learn", true, "Use a separate local JSON file for starting stock and completed sales.").Value;
        Diagnostics = Config.Bind("Advisor", "Diagnostics", false, "Log live inputs and recommendations for troubleshooting.").Value;
        InitiallyVisible = Config.Bind("Panel", "ShowOnLaunch", true, "Show on stocking screens. F8 toggles it during play.").Value;
        AddComponent<StockDisplay>();
        Log.LogInfo("Smart Stock loaded. F8 show/hide, F7 switch sides, F6 collapse.");
    }
}

public sealed class StockDisplay : MonoBehaviour
{
    public StockDisplay(IntPtr handle) : base(handle) { }
    private readonly Notebook panel = new();
    private readonly ShopReader reader = new();
    private bool visible = Plugin.InitiallyVisible;
    private PanelData view;
    private Advisor advisor;
    private StockingScreen screen;
    private string lastError, previous;
    private StockFrame pending;
    private float checkAt, persistAt;
    private bool drew, stopping;

    public void OnApplicationQuit()
    {
        if (stopping) return;
        stopping = true;
        try { Flush(); }
        catch (Exception e) { Report(e); }
        try { panel.Release(); }
        catch (Exception e) { Report(e); }
        view = null; pending = null; advisor = null; screen = null;
        Plugin.Logger.LogInfo("Smart Stock shutdown complete.");
    }

    public void Update()
    {
        if (stopping) return;
        try
        {
            float now = Time.realtimeSinceStartup;
            var request = panel.TakeRequest();
            if (screen && screen.isActiveAndEnabled)
            {
                if (Input.GetKeyDown(KeyCode.F8))
                {
                    visible = !visible;
                    panel.ResetInput();
                    if (Plugin.Diagnostics) Plugin.Logger.LogInfo("F8 visible = " + visible);
                }
                if (Input.GetKeyDown(KeyCode.F7)) panel.SwapSide();
                if (Input.GetKeyDown(KeyCode.F6)) panel.ToggleCompact();
                if (request != null && visible && request == view && Application.isFocused)
                {
                    var live = reader.Read(screen, out _, out _);
                    if (live == null || live != previous) panel.Notify("Stock changed. Check the new target.");
                    else
                    {
                        var warning = AutoFill.Apply(screen, request);
                        if (warning != null) panel.Notify(warning);
                    }
                    previous = null;
                    checkAt = 0;
                    pending = null;
                }
                if (pending != null && now >= persistAt) Flush();
            }
            if (now < checkAt) return;
            checkAt = now + .3f;
            if (!screen || !screen.isActiveAndEnabled)
            {
                if (view != null)
                {
                    Flush();
                    panel.ResetInput();
                    view = null; previous = null; advisor = null;
                    reader.Reset(); drew = false;
                }
                var found = Object.FindObjectsByType<StockingScreen>(FindObjectsSortMode.None);
                screen = found.Length > 0 ? found[0] : null;
                if (!screen || !screen.isActiveAndEnabled) { checkAt = now + .6f; return; }
            }
            if (view == null) view = new PanelData {Status = "Reading your shelves..."};
            var change = reader.Read(screen, out StockFrame frame, out var details);
            if (change == null)
            {
                if (previous != null)
                {
                    previous = null;
                    view = new PanelData { Status = "Reading your shelves..." };
                }
                return;
            }
            if (change == previous) return;
            if (advisor == null)
            {
                string save = reader.SavePath();
                string history = Plugin.Learn ? Path.Combine(Paths.ConfigPath,"SmartStock","visits.json") : "";
                advisor = new Advisor(save,history);
            }
            var result = advisor.Suggest(frame);
            details.Average = result.Averages; details.Visits = result.Visits;
            details.Confidence = result.Confidence;
            details.Target = result.Target;
            details.CurrentRevenue = result.CurrentRevenue;
            details.TargetRevenue = result.TargetRevenue;
            if (!string.IsNullOrEmpty(result.Warning)) details.Note = result.Warning;
            view = details;
            if (Plugin.Diagnostics) Plugin.Logger.LogInfo($"Plan {frame.Location} x{result.Visits}, cap {frame.Capacity}: {string.Join(",",frame.Current)} -> {string.Join(",",result.Target)}, coins {result.CurrentRevenue:0.00} -> {result.TargetRevenue:0.00}");
            previous = change; lastError = null;
            if (Plugin.Learn) { pending = frame; persistAt = now + .45f; }
        }
        catch (Exception e)
        {
            previous = null;
            if (view != null) view = new PanelData {Status="Waiting for shop information. See BepInEx log if this persists."};
            checkAt = Time.realtimeSinceStartup + 1;
            Report(e);
        }
    }
    [HideFromIl2Cpp] private void Report(Exception e)
    {
        if (e.Message == lastError) return;
        Plugin.Logger.LogWarning(e.ToString()); lastError = e.Message;
    }
    private void Flush()
    {
        if (pending == null || advisor == null) return;
        var frame = pending; pending = null;
        advisor.Remember(frame);
    }
    public void OnGUI()
    {
        if (stopping) return;
        if (!visible || view == null || !screen || !screen.isActiveAndEnabled)
        {
            panel.Hide();
            return;
        }
        try
        {
            panel.Draw(view);
            if (!drew && Event.current.type == EventType.Repaint)
            {
                drew = true;
                if (Plugin.Diagnostics) Plugin.Logger.LogInfo("Stock panel rendered.");
            }
        }
        catch (Exception e) { Report(e); }
    }
}
