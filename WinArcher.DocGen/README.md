# WinArcher.DocGen - README Media Recipe

`WinArcher.DocGen` is a deterministic, headless WPF media generator that references `WinArcherPet` directly (with zero external NuGet packages) to produce crisp screenshots and animated GIFs for the repository [README.md](../README.md).

Because it renders the real C# visuals (`ICharacterVisual`, `ArrowWindow` cracks and spark bursts, `PetContextMenu` item trees) and drives the real solvers (`ArrowEngine`, `WindowTracker`) offscreen at `2x` supersampling (`192 DPI`), regenerating media never hijacks your mouse or screen and produces identical results on every machine.

## Quick Commands

Run from the repository root:

```powershell
# Regenerate all 7 assets into docs/media/
dotnet run -c Release --project WinArcher.DocGen

# List available scenes
dotnet run -c Release --project WinArcher.DocGen -- --list

# Regenerate a single asset while iterating
dotnet run -c Release --project WinArcher.DocGen -- --scene context-menu

# Preview a different character registered in CharacterRegistry
dotnet run -c Release --project WinArcher.DocGen -- --character indian_archer

# Write to a custom directory and generate 2x2 PNG contact sheets for each GIF
dotnet run -c Release --project WinArcher.DocGen -- --out .\out --preview-dir .\previews
```

You can also invoke the compiled executable directly after building `WinArcherPet.sln`:

```powershell
.\WinArcher.DocGen\bin\Release\net10.0-windows\WinArcher.DocGen.exe
```

## Generated Assets (`docs/media/`)

| File | Format | Logical Size | Description |
| :--- | :--- | :--- | :--- |
| `hero-demo.gif` | GIF89a | `680 x 380` (30 fps) | Click-to-shoot ballistic arcs hitting light and dark mock windows, spark burst, cracks, spring wobble, and quiver reload. |
| `window-physics.gif` | GIF89a | `680 x 380` (30 fps) | 3-beat Tier 1 window interaction showcase: drag inertia wobble, Z-order occlusion hide/reappear, and shake-to-dislodge falling arrows. |
| `bored-walking.gif` | GIF89a | `680 x 360` (30 fps) | 3-beat bored waypoint roaming showcase: strolling to a side spot with crisp stop, staying put to shoot and reload, crossing straight to the opposite side, and returning home. |
| `archer-animations.gif` | GIF89a | `660 x 260` (25 fps) | Zoomed 3-card character showcase: idle/bored/walking cycle, aim/draw/recoil, and 3-phase quiver reload. |
| `impact-closeup.png` | PNG (`@2x`) | `640 x 250` (`1280 x 500` px) | `3.2x` macro comparison of the impact spark burst/wobble frame vs. settled jagged puncture crack. |
| `context-menu.png` | PNG (`@2x`) | `640 x 450` (`1280 x 900` px) | Archer beside the shared WPF context menu with the `Arrows` and `Lifetime` submenus expanded. |
| `size-presets.png` | PNG (`@2x`) | `620 x 240` (`1240 x 480` px) | Exact 1:1 relative scale lineup of `Small` (75 DIP), `Medium` (96 DIP default), and `Large` (128 DIP). |

## How to Update When Adding Features

- **Added or renamed menu items in `PetContextMenu.cs`**:
  Just re-run `--scene context-menu`. The menu cards read items, checkmarks, separators, and submenus directly from the live `PetContextMenu` instance.
- **Tweaked archer art, arrows, cracks, or wobble physics**:
  Re-run all scenes (`dotnet run -c Release --project WinArcher.DocGen`). Every scene picks up the updated visuals and solvers automatically.
- **Added a new character to `CharacterRegistry`**:
  Pass `--character <id>` to render any existing scene with the new character, or add a dedicated storyboard in `Scenes.cs`.
- **Added a new desktop interaction or animation**:
  Add a new `SceneDefinition` entry to `Scenes.GetAll()` in [Scenes.cs](Scenes.cs), run with `--scene <name> --preview-dir <dir>` to verify it visually, and link the generated file in [README.md](../README.md).
