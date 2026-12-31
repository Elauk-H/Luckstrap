# Luckstrap 1.1 Beta

## What's new in 1.1 Beta (beta.1)

### New launcher interface
- **Direct-to-launcher startup**: double-clicking the desktop shortcut now opens the main Luckstrap window straight away instead of a small intermediate menu dialog.
- **Clean primary navigation**: Home, Appearance Workshop, Performance & Graphics, Games, Accounts, Friends and All Settings. All previous settings pages remain intact inside **All Settings**, global search and deep-link highlighting.
- **Home**: one-click **Launch Roblox** button, current graphics profile summary, instant theme and glass-material switcher, and quick shortcuts for account switching, friends, importing Bloxstrap/Corestrap settings and network diagnostics.
- **Performance & Graphics**: the 6 built-in profiles (Balanced, Low-end friendly, Competitive, Power saver, Clean visuals and High quality) are now presented as native cards with Fluent icons and radio selection instead of raw FastFlag tables, with fine-tuning pages tucked behind a collapsible section.
- **Appearance Workshop**: color themes, glass material, mouse cursor, classic sounds and game font combined in one page.

### Glass materials and expanded theme library
- **Four window materials**, independent of color theme: **Liquid Glass** (acrylic blur + themed tint + edge specular highlight), **Mica** (system blur), **Acrylic** (stronger blur) and **Solid color**.
- **Expanded color themes**: Midnight, Forest, Violet, Amber, Paper, Glacier, Rose Noir, Sakura, Aurora, Mint, Sunset, OLED Black and Deep Ocean (plus classic Dark / Light / System).
- **Live theme refresh across all windows**: switching themes or materials updates the launcher, installer and about windows immediately without restarting.
- **Redesigned installer wizard**: glass-themed left brand step rail, card-based Welcome / Install location / Completion steps, Fluent icons and matching glass materials.

### Versioning and update compatibility
- Display version is **1.1 Beta** (release tag v1.1.0-beta.1, build version 1.1.0.0). Legacy v3.0.1 - v3.7.1 tags are archived under 1.0.0 - 1.0.2.
- Auto-update version comparison maps legacy 2.x / 3.x versions below the new 1.x line so existing v3.7.1 installs update cleanly to 1.1 Beta and between beta builds (beta.1 -> beta.2). Installer migration checks remap legacy installed versions accordingly to avoid re-running ancient migrations.

---

## Previous releases

# Luckstrap v3.7.1

## What's new in v3.7.1

- **"Enable anyway" button inside the FastFlag preset allowlist warning bar**: presets that rely on flags outside Roblox's official allowlist (such as FPS cap, shadows and post-processing) are disabled by default, and can now be unlocked directly via **Enable anyway** placed on the right side inside the yellow warning bar (with reserved padding so the button never overlaps the notice text).
- Unlocked presets can be toggled and saved to `ClientAppSettings.json` normally. The warning bar keeps an explicit notice that Roblox's official client still ignores non-allowlisted flags (so they are not guaranteed to take effect), and the button switches to **Restore allowlist limits** so you can re-lock them anytime.
- The choice is persisted in `Settings.json` (`FFlagAllowlistOverride`, default `false`).
- **Network diagnostics local checks display fix**: Fleasion residue and hosts-file Roblox entries checks now also show up as rows in the on-screen result list (previously they were computed and written to the copied report but not rendered due to list rebinding), and a clean Fleasion status row is shown when no residue is found.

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
