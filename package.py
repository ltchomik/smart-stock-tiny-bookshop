"""Package the tested .NET 6 builds using an explicit public file list."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
from sys import argv

root = Path(__file__).resolve().parent
out = Path(argv[1]) if len(argv) > 1 else root / "dist"
out.mkdir(parents=True, exist_ok=True)
base = "SmartStock-v1.3.0-Beta"
scripts = root / "release-tools"
common = {name: scripts / name for name in (
    "Install-SmartStock.ps1", "SmartStock-Tools.ps1", "Uninstall-SmartStock.ps1",
    "README.md", "RELEASE-NOTES.md")}
player = dict(common)
player["loader/Stage-Loader.ps1"] = root / "loader/Stage-Loader.ps1"
player["SmartStock.dll"] = root / "src/bin/Release/net6.0/SmartStock.dll"
player["optional/SmartStock.Windows.dll"] = root / "compat/bin/Release/net6.0/SmartStock.Windows.dll"
tools = common["SmartStock-Tools.ps1"].read_text(encoding="utf8")
for name, key in (("SmartStock.dll", "release"), ("optional/SmartStock.Windows.dll", "fixRelease")):
    digest = sha256(player[name].read_bytes()).hexdigest().upper()
    if f"${key} = '{digest}'" not in tools:
        raise ValueError(f"Installer hash mismatch for {name}")
sources = {f"release-tools/{k}": v for k, v in common.items()}
sources["BUILD.md"] = root / "BUILD.md" if (root / "BUILD.md").is_file() else scripts / "BUILD.md"
for name in (
    "src/Plugin.cs", "src/ShopReader.cs", "src/AutoFill.cs", "src/SmartStock.csproj",
    "panel/Notebook.cs", "panel/Panel.cs", "panel/PaperArt.cs", "panel/Stationery.cs",
    "model/Optimizer.cs", "model/DayEffects.cs", "model/History.cs", "model/ShelfPlan.cs",
    "model/Tests/Checks.cs", "model/Tests/Checks.csproj", "model/Tests/NuGet.Config", "model/MODEL.md",
    "compat/WindowsShutdown.cs", "compat/SmartStock.Windows.csproj",
    "loader/Stage-Loader.ps1", "release-tools/tests/Smoke.ps1", "package.py"):
    sources[name] = root / name

checksums = []
for label, files in (("Win64", player), ("Source", sources)):
    path = out / f"{base}-{label}.zip"
    content = {name: f.read_bytes() for name, f in files.items()}
    with ZipFile(path, "w") as archive:
        for name, data in sorted(content.items()):
            entry = ZipInfo(name, (2026, 12, 13, 0, 0, 0))
            entry.compress_type = ZIP_DEFLATED
            archive.writestr(entry, data)
    with ZipFile(path) as archive:
        if archive.testzip() or {k: archive.read(k) for k in archive.namelist()} != content:
            raise ValueError(f"Archive failed verification: {path.name}")
    checksums.append(f"{sha256(path.read_bytes()).hexdigest()}  {path.name}")
    print(path.name, len(content), "files,", path.stat().st_size, "bytes")
(out / "SHA256SUMS.txt").write_text("\n".join(checksums) + "\n", encoding="ascii")
