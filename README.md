# Smart Stock v1.3.0 Beta for Tiny Bookshop

Smart Stock suggests a shelf mix for the destination you choose. It weighs your available books, shelf space, local sales history and current effects to estimate which mix will earn the most coins from books. You can stock by hand or apply the suggestion in one click.

![Tiny Bookshop shelf beside the Smart Stock panel, showing current and recommended quantities by genre at the University](docs/smart-stock-university-preview.jpg)

*Smart Stock in action at the University. Coin figures are estimates, not actual sales.*

## Download

[Get Smart Stock v1.3.0 Beta](https://github.com/ltchomik/smart-stock-tiny-bookshop/releases/tag/v1.3.0-beta). Under **Assets**, choose **SmartStock-v1.3.0-Beta-Win64.zip** to install. The release also includes a separate source ZIP and SHA-256 checksums. GitHub's automatically generated "Source code" archives are not the Windows package.

For developers: [build instructions](BUILD.md) · [stocking model](model/MODEL.md) · [release notes](release-tools/RELEASE-NOTES.md).

## Install on Windows

This beta targets the **Windows x64 Steam edition of Tiny Bookshop 1.1.16** with **BepInEx 6 for IL2CPP**. Close the game and back up your saves before installing. Extract the ZIP into a separate folder. In Steam, select **Tiny Bookshop → Manage → Browse local files** to find the game folder containing `Tiny Bookshop.exe`.

### If you already use BepInEx

Skip the loader setup if you have a compatible installation. The reference setup uses BepInEx build 793 with Il2CppInterop Runtime and Common 1.5.3-ci.1181. The plugin installer checks for loader files but cannot confirm version compatibility. Avoid merging loaders or replacing files used by other mods.

### If this is your first mod

1. Open **PowerShell 7** in the extracted ZIP folder and run `.\loader\Stage-Loader.ps1`. It downloads BepInEx and the Unity compatibility updates, checks their SHA-256 hashes and prepares a separate folder.
2. Once the script finishes successfully, copy the **contents** of `loader\loader-files\stage` into the game folder beside `Tiny Bookshop.exe`. If Windows asks to replace an existing loader file, stop and check your installation.
3. Install Smart Stock before starting the game. The installer creates the plugin folders it needs. The first Steam launch needs an internet connection and may take several minutes to prepare game references.

## Install or update the plugin

Open PowerShell in the extracted ZIP folder and run `.\Install-SmartStock.ps1`. Confirm the game folder or paste its path. Keep the three plugin scripts together with `SmartStock.dll`. Add `-WhatIf` to preview changes.

For manual installation, copy `SmartStock.dll` into the game's `BepInEx\plugins` folder. Back up any existing copy first and keep only one active version.

### Optional Windows shutdown workaround

If Tiny Bookshop crashes while quitting, install the companion alongside Smart Stock with `.\Install-SmartStock.ps1 -WindowsFix`. You can also copy `optional\SmartStock.Windows.dll` to `BepInEx\patchers` by hand. This component loads earlier than the stock advisor. Leave it out if the game already closes normally.

On the tested Windows build, Unity can crash when it handles a UI Automation request during shutdown. The companion routes requests for the game window’s accessibility root to the standard Windows provider. It changes no Windows settings. It checks both the game and Unity files and skips other builds. The log line `Using the standard Windows UI Automation provider` confirms activation.

**Accessibility** — The standard provider may expose less game information to assistive software. This workaround has not been tested with screen readers. Skip it if you rely on a custom Unity accessibility provider. To turn it off without removing the advisor, close the game and move `SmartStock.Windows.dll` outside `BepInEx`.

## Use the stock list

Launch from Steam and choose a destination. Look for a paper list beside your shelves.

- **Target** shows how many copies of each genre to display across all shelves. Some targets may be zero.
- **Move** shows how many to add or remove. For manual changes, return extra books first. A check mark means the count matches.
- **Apply recommendation** stocks the shelves once using only books you own. It returns excess copies to storage and leaves the shop closed. You can still adjust the shelves. Normal autosaves can keep your changes. If a transfer fails, check your counts before opening.
- **Effect** shows the genre bonus. Hover over a row to see individual effects, copies owned and average sales per completed visit here. Move the pointer away to see the coin estimates.

The estimates compare gross book revenue before and after stocking. They exclude travel, tips and other income. Customer choices and effects that activate after opening can change the result.

| Control | Action |
| --- | --- |
| F6 or the minus/plus button | Collapse or expand |
| F7 | Switch sides |
| F8 | Hide or show the list |
| Drag the blue label | Move the list clear of books and game controls |

## Settings and removal

With the game closed, edit `BepInEx\config\local.tinybookshop.smartstock.cfg`. Set `ShowOnLaunch = false` to start hidden. Set `Learn = false` to rely on the game's sales history without recording new shelf snapshots. Smart Stock stores its own learning data locally in `BepInEx\config\SmartStock\visits.json`.

If the list is missing, press F8 on the stocking screen and check `BepInEx\LogOutput.log` for Smart Stock. When reporting a problem, include the game and mod versions, what you clicked and the relevant error lines. Remove personal paths before sharing.

To remove Smart Stock and its optional companion, close the game and run `.\Uninstall-SmartStock.ps1` from the extracted folder. The scripts archive recognized previous copies in `BepInEx\SmartStock-backups` and leave unknown copies untouched. The loader, other mods, settings, learning data and saves stay in place.

This is an unofficial fan mod. The archive contains no game files. The optional loader setup downloads third-party components from their respective distribution sites.
