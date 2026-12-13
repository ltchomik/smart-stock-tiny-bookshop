# Building Smart Stock v1.3.0 Beta

Use the .NET 6 SDK and a compatible Windows x64 IL2CPP BepInEx setup. The plugin needs the game's generated references. Launch the game with the loader at least once so that `BepInEx\interop` exists. The player README in `release-tools` describes the tested loader. The companion uses only loader and framework references.

Run the following in PowerShell from the extracted source directory. Adjust the path for your library.

```powershell
$loader = 'C:\Program Files (x86)\Steam\steamapps\common\Tiny Bookshop\BepInEx'
dotnet build src/SmartStock.csproj -c Release "-p:BepInEx=$loader"
dotnet build compat/SmartStock.Windows.csproj -c Release "-p:BepInEx=$loader"
dotnet build model/Tests/Checks.csproj -c Release --configfile model/Tests/NuGet.Config
dotnet model/Tests/bin/Release/net6.0/Checks.dll
& ./release-tools/tests/Smoke.ps1
python package.py
```

Each DLL is in its project's `bin/Release/net6.0`. The optional Python 3 packaging step writes both ZIPs and SHA-256 checksums to `dist`. Put SmartStock.dll in `BepInEx/plugins`. The optional SmartStock.Windows.dll goes in `BepInEx/patchers`. Do not distribute generated game references, loader files, private saves or local learning data.

The install scripts in `release-tools` check the exact beta DLL hashes. For a different build, test the new binaries and set the two release hashes in SmartStock-Tools.ps1 before packaging. Place SmartStock.dll beside the scripts and SmartStock.Windows.dll in the optional subdirectory. Include the player README, release notes and loader/Stage-Loader.ps1.

## Windows compatibility component

BepInEx runs the companion before the main window exists. It checks the process name and SHA-256 digests of UnityPlayer.dll and GameAssembly.dll. On this build, an accessibility client can obtain a Unity provider before normal plugins load. That provider can access the window after Unity releases its display state. Delayed responses to window creation proved too late in testing.

The companion registers a creation callback only for the current game thread and removes it when the main Unity window is created. A window subclass delegates just the UI Automation root request to the default Windows procedure. Other messages go through the normal subclass chain. The subclass removes itself on final window destruction. This leaves other windows and Windows configuration alone. The code does not write to the engine or game binaries.

Recheck the game’s accessibility support and reproduce the shutdown problem before changing either version guard. See Microsoft's documentation for [WM_GETOBJECT](https://learn.microsoft.com/en-us/windows/win32/winauto/wm-getobject) and [window subclassing](https://learn.microsoft.com/en-us/windows/win32/api/commctrl/nf-commctrl-setwindowsubclass). The model assumptions and independent tests are in [MODEL.md](model/MODEL.md).
