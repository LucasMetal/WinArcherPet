# Status - WinArcherPet
- **Last updated:** 2027-01-02

## Current State
- Added bored waypoint walking (commit `b77e5f7`): hip-pivoted procedural walk cycle in [IndianArcherVisual.cs](WinArcherPet/Characters/IndianArcherVisual.cs), 3-zone monitor-clamped waypoint roaming with crisp stops and hover-pause in [App.xaml.cs](WinArcherPet/App.xaml.cs), `MonitorFromPoint`/`GetMonitorInfo` helper in [NativeMethods.cs](WinArcherPet/Interop/NativeMethods.cs), and the `Walk When Bored` toggle (default on) in [AppSettings.cs](WinArcherPet/Settings/AppSettings.cs) and [PetContextMenu.cs](WinArcherPet/Windows/PetContextMenu.cs). Generated `bored-walking.gif`, updated `archer-animations.gif` and `context-menu.png` in `docs/media/`, and refreshed [README.md](README.md) and About descriptions.
- Drag inertia wobble is now clearly visible (stronger `ComputeWobbleImpulseDegPerSec` in [ArrowEngine.cs](Simulation/ArrowEngine.cs)), and `window-physics.gif` was regenerated with diagonal drags (commit `8039ea9`).
- Fixed audio going silent after sleep/hibernation in [SoundEffects.cs](Audio/SoundEffects.cs) and [App.xaml.cs](App.xaml.cs) by resetting `MediaPlayer` pools on `Enabled` toggles, `MediaFailed` (throttled), `DisplaySettingsChanged`, and `PowerModeChanged` (suspend, resume, and 4s post-resume retry).
- Fixed the display-wake re-entrancy crash in [ArrowEngine.cs](Simulation/ArrowEngine.cs) (committed as `c44ff1e`).
- Implemented Tier 1 Windows object interaction:
  - Landing-time window anchoring, window move tracking, cross-DPI offset scaling, and Z-order occlusion hide/reappear in [WindowTracker.cs](Simulation/WindowTracker.cs) and [NativeMethods.cs](Interop/NativeMethods.cs).
  - Spring-damper inertia wobble, violent shake-to-dislodge, and pop-loose-and-fall physics (for close/minimize/resize-past, shake-out, max-stuck eviction, timed expiry, and `Clear Arrows`) in [ArrowEngine.cs](Simulation/ArrowEngine.cs).
  - Synthesized `ArrowPop` sound (`arrow_pop.wav`) in [SoundEffects.cs](Audio/SoundEffects.cs).
  - Persisted settings (`StickToWindows` default `true`, `ArrowLifetimeSeconds` `10`/`30`/`60`/`0` default `30`, `MaxStuckArrows` `10`/`20`/`30` default `20`) in [AppSettings.cs](Settings/AppSettings.cs).
  - Grouped `Arrows` submenu in both [ArcherWindow.xaml.cs](Windows/ArcherWindow.xaml.cs) and [TrayIconManager.cs](TrayIconManager.cs).
- Fixed tray menu closing when falling arrows cross a monitor/DPI boundary: `ArrowWindow.WndProc` now swallows `WM_DPICHANGED` (`handled = true`) while `ArrowWindow.SuppressDpiChange` is true (keeping the `WM_MOUSEACTIVATE` -> `MA_NOACTIVATE` guard), and [ArrowEngine.cs](Simulation/ArrowEngine.cs) retires any stale-DPI pooled `ArrowWindow` on the next non-menu spawn.
- Replaced WinForms `ContextMenuStrip` with shared WPF [PetContextMenu.cs](Windows/PetContextMenu.cs) (reused by [ArcherWindow.xaml.cs](Windows/ArcherWindow.xaml.cs) and [TrayIconManager.cs](TrayIconManager.cs)), and kept opt-in `--debug-menu` logging in [MenuDebugLog.cs](Interop/MenuDebugLog.cs) (for `App`, `PetContextMenu`, `ArcherWindow`, and `ArrowWindow` `WM_DPICHANGED`). Tray menu opens via `OpenAtCursor()`; archer menu calls `SetForegroundWindow(archerHwnd)` strictly before `OpenForTarget(this)` so it opens cleanly and dismisses on outside clicks.
- Prevented self-shooting when hovering, clicking, or dragging on the archer: `ShouldSuppressClick(x, y)` drops clicks inside `_archerWindow` or while dragging synchronously in [GlobalMouseHook.cs](Interop/GlobalMouseHook.cs), and [App.xaml.cs](App.xaml.cs) blocks random shots, cancels random draws, and blocks `FireArrowAtScreenPoint` whenever the target is inside `_archerWindow`.
- Guaranteed no arrows are shot while either menu is open: cancelled in-progress draws on menu open, checked `ShouldSuppressClick` synchronously in [GlobalMouseHook.cs](Interop/GlobalMouseHook.cs) (with a 200 ms post-close grace window), and blocked all spawns in `FireArrowAtScreenPoint` while a menu is open.
- Reorganized the repository into a flat 2-project .NET 9 solution ([WinArcherPet.sln](WinArcherPet.sln)) with `WinArcherPet/` (app moved via `git mv`) and `WinArcher.DocGen/` (deterministic offscreen WPF media generator referencing `WinArcherPet`, zero external NuGet packages).
- Generated all 6 showcase visuals (`hero-demo.gif`, `window-physics.gif`, `archer-animations.gif`, `impact-closeup.png`, `context-menu.png`, `size-presets.png`) into `docs/media/`, added the regeneration recipe in [WinArcher.DocGen/README.md](WinArcher.DocGen/README.md), and embedded them in [README.md](README.md).
- Verified Release and Debug builds of `WinArcherPet.sln` (0 warnings, 0 errors) and `--verify` (exit code `0`).

## Known Bugs / Open Issues
- None currently open.

## Active Decisions & Gotchas
- Shooting stays paused while either menu is open (possible future change: allow random shooting while open since ArrowWindow now suppresses `WM_DPICHANGED` focus-stealing).
- Tier 1 (HWND window tracking) is live; Tier 2 (Windows UI Automation scrolling and inside-window controls) is planned for Phase 2.
- Sandboxed agent builds use the MSBuild flags documented in [AGENTS.md](AGENTS.md) (`--no-restore -p:TargetPlatformMoniker=Windows%2CVersion=7.0 -p:TargetPlatformDisplayName="Windows 7.0" -p:GitRepositoryConfigurationScope=local -p:UseSharedCompilation=false`) so `WinArcherPet.csproj` stays standard.

## Next Steps
- [ ] Plan and implement Tier 2 (Windows UI Automation scrolling and inside-window control tracking).
