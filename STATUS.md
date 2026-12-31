# Status - WinArcherPet
- **Last updated:** 2026-12-31

## Current State
- Fixed audio going silent after sleep/hibernation in [SoundEffects.cs](Audio/SoundEffects.cs) and [App.xaml.cs](App.xaml.cs) by resetting `MediaPlayer` pools on `Enabled` toggles, `MediaFailed` (throttled), `DisplaySettingsChanged`, and `PowerModeChanged` (suspend, resume, and 4s post-resume retry).
- Fixed the display-wake re-entrancy crash in [ArrowEngine.cs](Simulation/ArrowEngine.cs) (committed as `c44ff1e`).
- Implemented Tier 1 Windows object interaction:
  - Landing-time window anchoring, window move tracking, cross-DPI offset scaling, and Z-order occlusion hide/reappear in [WindowTracker.cs](Simulation/WindowTracker.cs) and [NativeMethods.cs](Interop/NativeMethods.cs).
  - Spring-damper inertia wobble, violent shake-to-dislodge, and pop-loose-and-fall physics (for close/minimize/resize-past, shake-out, max-stuck eviction, timed expiry, and `Clear Arrows`) in [ArrowEngine.cs](Simulation/ArrowEngine.cs).
  - Synthesized `ArrowPop` sound (`arrow_pop.wav`) in [SoundEffects.cs](Audio/SoundEffects.cs).
  - Persisted settings (`StickToWindows` default `true`, `ArrowLifetimeSeconds` `10`/`30`/`60`/`0` default `30`, `MaxStuckArrows` `10`/`20`/`30` default `20`) in [AppSettings.cs](Settings/AppSettings.cs).
  - Grouped `Arrows` submenu in both [ArcherWindow.xaml.cs](Windows/ArcherWindow.xaml.cs) and [TrayIconManager.cs](TrayIconManager.cs).
- Verified Release and Debug builds (0 warnings, 0 errors) and `--verify` (exit code `0`).

## Known Bugs / Open Issues
- **Tray menu closes when an arrow is shot or falls:** Opening the WinForms `NotifyIcon` `ContextMenuStrip` closes whenever an arrow is shot or falls. Only affects WinArcherPet's own tray menu; other apps' menus are unaffected.
  - **Already tried (still reproduces):** `SWP_NOZORDER` on `ArrowWindow` moves (`MoveWindowNoZOrderPx`), toggling `RootCanvas.Visibility` instead of `Window.Visibility`, and `IsAnyOwnMenuOpen` guards in [App.xaml.cs](App.xaml.cs).
  - **Next debug idea:** Log `ContextMenuStrip.Closing` (`e.CloseReason`, active/foreground HWND, stack/trigger) or test replacing the WinForms `ContextMenuStrip` with a WPF `ContextMenu` opened from `NotifyIcon.MouseUp`.

## Active Decisions & Gotchas
- Tier 1 (HWND window tracking) is live; Tier 2 (Windows UI Automation scrolling and inside-window controls) is planned for Phase 2.
- `dotnet build` requires running outside the sandbox on this machine due to MSBuild Windows SDK registry lookup.

## Next Steps
- [ ] Diagnose and fix tray menu closing when an arrow is shot or falls.
- [ ] Plan and implement Tier 2 (Windows UI Automation scrolling and inside-window control tracking).
