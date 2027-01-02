# Luckstrap v1.2.0

## Install on Windows x64

**Recommended: [Desktop ZIP](https://github.com/Elauk-H/Luckstrap/releases/download/v1.2.0/Luckstrap-Desktop-win-x64.zip).** Extract the entire archive to a new folder and run `Luckstrap.exe` there. Keep the DLLs and `Luckstrap.payload` together. This build includes the .NET desktop runtime. If a previous installation reports a missing runtime after you mixed packages, start the new Desktop build and confirm the repair prompt for the correct folder. Back up custom profiles before upgrading.

## A smaller toolbar with independent windows

- Press **Shift + ~** (the key below Esc on a US keyboard) with the game in front, or use **Game toolbar** on Home to preview it. Click the time to open a clock. Music, browser, game volume, performance and stopwatch each open separately.
- Drag a title to move a window. Lock it to keep it visible when you hide the toolbar. Unlocked windows return with the toolbar; tools you explicitly close stay closed. Preview and in-game layouts are saved separately.
- **Ctrl + Shift + L** toggles the performance ball. The shortcut is released when you switch away from the game and its tools. Preview readings are examples, not live performance data.

## Music and appearance

- Open **Music** from the launcher header for the full player or use the toolbar for the mini player. Switch views without losing the playback queue or volume.
- Import local MP3, WAV, FLAC or M4A files. Double-click a track or press Enter to play it. Seek, mute and restore volume, repeat one track, or shuffle. Previous now retraces shuffle history. Local playback depends on Windows codecs. The library and queue last until the player closes.
- Search the NetEase Music catalog. Results open on the official website, not in the local audio queue. Playback availability and sign-in are controlled by the service. The built-in browser uses the system WebView2 runtime.
- Automatic day and night mode uses a white background from 07:00 and a near-black background from 19:00, local time. Accent colors highlight controls without tinting the entire window. Select a manual preset in Appearance Workshop to override the schedule.

The overlay uses separate desktop windows. Use windowed or borderless mode if exclusive fullscreen hides them. `Luckstrap.exe` remains available for older updaters. The Lite folder variant requires the x64 .NET 10 Desktop Runtime. Verify downloads against `SHA256SUMS.txt`.
