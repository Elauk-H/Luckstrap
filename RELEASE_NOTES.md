# Luckstrap v1.1.0

## Windows x64

**Recommended: `Luckstrap-Desktop-win-x64.zip`**. Extract the entire archive to a new folder and run `Luckstrap.exe` from there. This package includes the .NET desktop runtime. Keep its DLLs and `Luckstrap.payload` together. It does not rely on single-file extraction at startup.

`Luckstrap.exe` remains available for the single-file installer and older updaters. The Lite folder package requires the .NET 10 Desktop Runtime. Checksums are in `SHA256SUMS.txt`.

## Changes

- Start Roblox Studio from Home. If the managed installation is missing, review the installation action in the Studio tab before downloading anything.
- Find settings by category, description or keyword. Quick controls and advanced pages are now separate. Turning off activity tracking no longer clears unrelated preferences.
- Open the friends panel without squeezing the launcher on smaller displays. Closing it or opening the full Friends page clears the old sidebar. Failed presence updates no longer leave stale join actions on screen.
- Save the latest edited profile values, reject duplicate keys and preserve unrelated overrides when switching performance presets. Applying a full profile still requires confirmation. Failed writes no longer count as successful saves.
- Launch up to four recent games directly, customize glass and colors, and preview the server overlay. To use the live overlay, enable activity tracking and the server overlay before starting Roblox.

## Upgrade notes

Back up custom profiles before upgrading. Users on the legacy 3.x line may need to download this release manually. Roblox Studio installation, friend availability, game joining and server data depend on your local installation, network and account permissions. Roblox may ignore unsupported settings.
