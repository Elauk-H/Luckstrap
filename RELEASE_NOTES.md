# Luckstrap v3.7.2

## What's new in v3.7.2

- **"Enable anyway" button is now placed inside the yellow allowlist warning bar itself** (right-aligned inside the bar), instead of floating outside to its right.
- Reserved right-side padding inside the warning bar keeps the notice text clear of the button, and formatted the override notice onto short lines so it never gets clipped.

## What's new in v3.7.1

- **"Enable anyway" button on the FastFlag preset allowlist warning bar**: presets that rely on flags outside Roblox's official allowlist (such as FPS cap, shadows and post-processing) are disabled by default, and can now be unlocked directly from the warning bar via **Enable anyway**.
- Unlocked presets can be toggled and saved to `ClientAppSettings.json` normally. The warning bar keeps an explicit notice that Roblox's official client still ignores non-allowlisted flags (so they are not guaranteed to take effect), and the button switches to **Restore allowlist limits** so you can re-lock them anytime.
- The choice is persisted in `Settings.json` (`FFlagAllowlistOverride`, default `false`).

## v3.7.0 Highlights

- **One-click migration from Corestrap / Bloxstrap**: automatically detects existing Corestrap or Bloxstrap folders on first interactive launch (or via Settings -> Luckstrap -> Migrate from another launcher) and imports FastFlags and custom mod files. Account cookies are never read, `Settings.json` is never overwritten wholesale, and your existing custom mod files are never overwritten.
- **Lite build now installs .NET 10 for you**: `Luckstrap-lite.exe` now wraps the app in a tiny NativeAOT native bootstrapper. If the .NET 10 Desktop Runtime is missing on a PC, it offers to download and install it automatically (with a fallback download mirror) instead of failing to launch.
- **Official FastFlag allowlist integration**: the FastFlag editor syncs Roblox's official local FastFlag allowlist (`DFStringAllowedPublicFlags`, with local cache fallback), marks flags that Roblox ignores as **Disabled by Roblox**, and adds a one-click **Remove disallowed flags** cleanup button.
- **Presets reality check**: FastFlag presets that rely on flags outside Roblox's official allowlist (such as FPS cap override `DFIntTaskSchedulerTargetFps`, shadows, post-processing, terrain textures, lighting overrides and font padding) are clearly marked and disabled by default, with an optional **Enable anyway** override.

## Improvements and fixes

- **Network diagnostics**: local checks for common causes of join failures (error 529) — leftover **Fleasion** files/processes and Roblox-related overrides in the Windows `hosts` file — are included in the report.
- **Mod safety and clean restore**: added an official Terms of Use notice on the Mods page (replacing local assets such as cursors/fonts is grey-area) and a **Restore all** button that resets all mod presets and removes the custom font so Roblox restores original files on next launch.
- **FAQ wording**: updated README and in-app wording to avoid absolute ban-safety guarantees and accurately distinguish allowlisted FastFlags from local asset replacement mods.

## Verification

- All unit tests run via GitHub Actions on `windows-latest`, including new tests for allowlist parsing/caching/failure fallback, legacy FFlag merging and mod file conflict handling, and hosts file conflict parsing.
- The Lite native bootstrapper is built with NativeAOT and smoke-tested in CI via `--check-runtime` before packaging.
