using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SmartStock;

// Optional workaround for the Windows shutdown problem seen in 6000.3.18f1
// (see Unity UUM-146676). This build of the game has no custom hierarchy.
// Leave the choice to players, especially those using accessibility mods.
[BepInEx.Preloader.Core.Patching.PatcherPluginInfo("local.tinybookshop.smartstock.windows", "Smart Stock Windows", "1.3.0-beta.1")]
public sealed class WindowsShutdown : BepInEx.Preloader.Core.Patching.BasePatcher
{
    [DllImport("user32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetClassNameW(IntPtr window, [Out] char[] name, int max);

    [DllImport("user32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    private const int UiaRootObjectId = -25;
    private const uint GetObjectMessage = 0x003D, FinalDestroy = 0x0082;
    private static readonly UIntPtr ListId = new(0x53424B31u);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr WindowCallback(IntPtr window, uint message, UIntPtr wp, IntPtr lp, UIntPtr id, UIntPtr data);
    private static readonly WindowCallback Handler = GameWindow;

    [DllImport("comctl32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetWindowSubclass(IntPtr window, WindowCallback callback, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool RemoveWindowSubclass(IntPtr window, WindowCallback callback, UIntPtr id);
    [DllImport("comctl32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr DefSubclassProc(IntPtr window, uint message, UIntPtr wp, IntPtr lp);
    [DllImport("user32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr DefWindowProcW(IntPtr window, uint message, UIntPtr wp, IntPtr lp);

    private static IntPtr GameWindow(IntPtr window, uint message, UIntPtr wp, IntPtr lp, UIntPtr id, UIntPtr data)
    {
        if (message == GetObjectMessage && unchecked((int)lp.ToInt64()) == UiaRootObjectId)
        {
            return DefWindowProcW(window, message, wp, lp);
        }
        if (message == FinalDestroy)
        {
            RemoveWindowSubclass(window, Handler, id);
        }
        return DefSubclassProc(window, message, wp, lp);
    }

    [DllImport("kernel32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetCurrentThreadId();

    private const int WhCbt = 5, HcbtCreateWnd = 3;
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr Created(int code, IntPtr hwnd, IntPtr info);
    private static Created onCreated;
    private static IntPtr registration;

    [DllImport("user32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SetWindowsHookExW(int kind, Created callback, IntPtr module, uint thread);
    [DllImport("user32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool UnhookWindowsHookEx(IntPtr registration);
    [DllImport("user32.dll", ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CallNextHookEx(IntPtr registration, int code, IntPtr hwnd, IntPtr info);

    private static bool Matches(string name, string digest)
    {
        using var file = File.OpenRead(Path.Combine(BepInEx.Paths.GameRootPath, name));
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(file)) == digest;
    }

    public override void Initialize()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess ||
            !string.Equals(Path.GetFileName(Environment.ProcessPath), "Tiny Bookshop.exe", StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            if (!Matches("UnityPlayer.dll", "E702F4B9763E3B1E095EF1C4FC2DA6625DD6340475398838BE4357648CAD2544") ||
                !Matches("GameAssembly.dll", "68BB74B1AFA4D35A0262C806C83A30864F5650AF486804306D03FB6EA47A98AF"))
            {
                Log.LogInfo("Skipping the optional Windows workaround on a different game or engine build.");
                return;
            }
            // A queued window-created event arrives too late for the first
            // WM_GETOBJECT. Subscribe synchronously on the game thread only.
            onCreated = OnCreated;
            registration = SetWindowsHookExW(WhCbt, onCreated, IntPtr.Zero, GetCurrentThreadId());
            if (registration == IntPtr.Zero)
                Log.LogWarning("Unable to subscribe to game window creation.");
        }
        catch (Exception e) { Log.LogWarning(e.Message); }
    }

    private IntPtr OnCreated(int code, IntPtr hwnd, IntPtr info)
    {
        if (code == HcbtCreateWnd && registration != IntPtr.Zero && hwnd != IntPtr.Zero)
        {
            try { CheckWindow(hwnd); }
            catch (Exception e) { Log.LogWarning(e.Message); }
        }
        return CallNextHookEx(IntPtr.Zero, code, hwnd, info);
    }

    private void CheckWindow(IntPtr hwnd)
    {
        if (GetWindowThreadProcessId(hwnd, out var pid) != GetCurrentThreadId() || pid != Environment.ProcessId) return;
        var name = new char[64];
        int n = GetClassNameW(hwnd, name, name.Length);
        if (new string(name, 0, n) != "UnityWndClass") return;
        var current = registration;
        registration = IntPtr.Zero;
        try
        {
            if (SetWindowSubclass(hwnd, Handler, ListId, UIntPtr.Zero))
                Log.LogInfo("Using the standard Windows UI Automation provider for the Tiny Bookshop window.");
            else Log.LogWarning("Could not register the window callback.");
        }
        finally
        {
            if (!UnhookWindowsHookEx(current)) Log.LogWarning("Could not remove the window creation callback.");
        }
    }
}
