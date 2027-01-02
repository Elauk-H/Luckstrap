# Luckstrap v1.1.1

## Windows x64

**Recommended: `Luckstrap-Desktop-win-x64.zip`**. Extract the entire archive to a new folder and run `Luckstrap.exe` from there. This package includes the .NET desktop runtime. Keep its DLLs and `Luckstrap.payload` together. It does not rely on single-file extraction at startup.

`Luckstrap.exe` remains available for the single-file installer and older updaters. The Lite folder package requires the .NET 10 Desktop Runtime. Checksums are in `SHA256SUMS.txt`.

## Changes

- Refresh Studio status after installation without restarting the launcher. Home and Studio now check completed managed installs and standard Roblox Studio folders instead of relying on cached version records.
- Apply the launcher theme to advanced settings, embedded tools and shared option rows. Use the breadcrumb to return to the settings overview.
- Keep friend names during partial refreshes. Missing display names fall back to usernames and then to a visible user ID. Long Join labels no longer take over the row.
- Detect the x64 .NET 10 Desktop runtime and verify the cached Lite application before launch. Switching from Desktop to a single file moves matching components to a recovery folder instead of mixing runtimes. Desktop updates use the verified folder package.
- Drag the floating button to reposition it. With the game in front, press Shift + ~ (the key below Esc on US keyboards) or click the button to expand the overlay. Use the Music & time tab for a local playlist, clock and stopwatch. Only files you explicitly select are added. The playlist is cleared when the overlay closes.
- Save the latest edited profile values, reject duplicate keys and preserve unrelated overrides when switching performance presets. Applying a full profile still requires confirmation. Failed writes no longer count as successful saves.
- Launch up to four recent games directly and customize glass and colors. The home page keeps Roblox and Studio side by side.
- Enable activity tracking and the server overlay before starting Roblox. Use Ctrl+Shift+L to toggle the overlay. It shows estimated DXGI submission FPS when Windows provides the events, ICMP round-trip latency when available, and optional server location. Missing readings are not replaced with simulated values. Preview mode uses labelled examples only.
- Pick a FastFlag profile or frame cap, save, and relaunch through Luckstrap to load the settings. The overlay does not modify a running game. Rejoin asks for confirmation; games may refuse re-entry or reuse an existing process. Volume and overlay opacity change immediately.

## Upgrade notes

Back up custom profiles before upgrading. Users on the legacy 3.x line may need to download this release manually. Roblox Studio installation, friend availability, game joining and server data depend on your local installation, network and account permissions. Roblox may ignore unsupported settings.
