# Smart Stock v1.3.0 Beta

Choose a destination and Smart Stock turns the local sales history, current effects and books you own into a suggested shelf mix. The paper list shows how many copies to add or return for each genre. Stock by hand or click **Apply recommendation** once, then adjust any shelf before opening.

## Changes since 1.2

- Smart Stock saves any pending shelf observation, releases its panel resources and stops responding to input when the game quits.
- An optional Windows component addresses a crash that also occurred in unmodded Tiny Bookshop. Install it with `-WindowsFix` if you experience this issue. See the accessibility note in the README first.
- The new installation scripts verify the packaged DLLs and back up recognized copies when replacing or removing them. The uninstaller leaves the loader, settings and learning history in place.

## Compatibility and testing

The tested setup was Windows x64, Steam build 27258768, Tiny Bookshop 1.1.16, Unity 6000.3.18f1 and BepInEx IL2CPP build 793 with updated interop libraries. See the README for setup.

On this PC the game crashed during shutdown even with the mod loader disabled. The Windows component uses the standard provider for the game window’s UI Automation root. Its activation is limited to the tested engine and game binaries. Unity describes a matching shutdown issue as UUM-146676 in the [6000.3.21f1 release notes](https://unity.com/releases/editor/whats-new/6000.3.21f1).

Three consecutive launches with the final component closed cleanly from the main menu, twice via **Quit** and once via **Alt+F4**. The beta tests also covered allocation, shelf placement, inventory limits, effects, history and installation. Active-day exits, assistive software, other mods and other game versions still need testing.

Revenue estimates cover book sales. Results vary with customer choices and events. The optimizer may recommend zero copies of a genre. Back up saves before trying the beta and check the shelves before opening.
