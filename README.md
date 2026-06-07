# 3D Wellbore Flythrough — WinForms

ProEssentials v10 **WinForms .NET 8** — a complete 3D subsurface visualization
with an animated roller-coaster style camera flythrough down multiple wellbore
trajectories, using a single `Pe3do` Direct3D chart object.

![ProEssentials 3D Wellbore Flythrough WinForms](docs/winforms-wpf-wellbore-oil-gas-gis-charting.png)

➡️ [gigasoft.com/examples/403](https://gigasoft.com/examples/403)

---

## What This Demonstrates

A full implementation of **Example 403 — 3D Surface with Custom Polygon Colors**
from the ProEssentials library, extended into a standalone wellbore
visualization application.

---

## The Flythrough Animation

Press keys **0–9** to fly down any of the wellbore trajectories. The camera moves
point-by-point along the selected well path while simultaneously rotating 1° per
frame — producing a roller-coaster style descent through the subsurface. Press the
same key again to return to the normal overhead view.

```
Key 0  — fly down well 0 (press again to exit)
Key 1  — fly down well 1
...
Key 9  — fly down well 9
```

This is implemented using `SetViewingAt()` — a ProEssentials `Pe3do` function that
repositions the Direct3D camera to look at any 3D coordinate in the scene:

```csharp
// Each timer tick (25ms) advances one step along the well path
Pe3do1.PeFunction.SetViewingAt(x, y, z);
Pe3do1.PeAnnotation.Graph.HighLightAnnotationIndex = currentIndex;
Pe3do1.PeUserInterface.Scrollbar.DegreeOfRotation += 1; // spiral rotation
Pe3do1.Invalidate();
```

The animation timer pauses automatically while the mouse is being dragged so the
timer and drag-rotation logic don't fight over the camera.

---

## Scene Contents

### Terrain Surface
- 200×200 grid extracted from a 1500×1500 real elevation dataset (`terrain2.bin`)
- A random region is selected each run — the terrain is different every launch
- Shaded surface with contour color scale (BlueCyanGreenYellowBrownWhite)
- Contour projection lines on the floor plane

### Drill Target
- Concentric custom-colored rings painted using `PointColors[s,p]`
- `SurfaceNullDataGaps` + `NullDataValue=80` creates a visible borehole void
- Cyan polygon annotation marks the target zone boundary at surface
- Red ellipse annotations mark the target zone at depth (250 ft, 500 ft intervals)

### Wellbore Trajectories
- Multiple well paths loaded from `DirData1.txt` (tab-delimited survey data)
- Rendered as 3D tubes using `LinesOrTubes.AllTubes`
- White color markers indicate formation boundaries at depth intervals
- Each well labeled "Well 0", "Well 1"... at its terminal depth

---

## Controls

| Input | Action |
|-------|--------|
| Keys 0–9 | Fly down well 0–9 (press same key again to exit) |
| Left drag | Rotate the 3D scene |
| Shift + drag | Translate / pan the scene |
| Middle drag | Rotate the light source |
| Mouse wheel | Zoom in / out |
| Double-click | Start / stop auto-rotation |
| Right-click | Context menu (incl. "Zoom Rotate on Center" toggle) |
| Hover | Title bar + tooltip show surface elevation or well XYZ |

---

## WinForms vs WPF

This is the WinForms sibling of the WPF 3D Wellbore Flythrough demo. The
ProEssentials chart configuration — the entire `Pe3do1.Pe*` block: terrain load,
ring `PointColors`, contour scale, annotation/polygon/ellipse construction, tube
rendering, and the flythrough math — is **identical** between the two. Only the
host shell differs:

- WPF `Window` + `Grid` → WinForms `Form` with the chart docked `Fill`
- WPF `DispatcherTimer(DispatcherPriority.Input)` → `System.Windows.Forms.Timer`
- The chart control's `Loaded` event → `MainForm_Load`; `Window.Closing` →
  `MainForm_FormClosing`
- `this.Title` (window title readout on hover) → `this.Text`
- **Key remapping** — the keyboard handler is the one piece of genuinely
  framework-specific logic. WPF reads the WPF `Key` enum (where D0–D9 are 34–43);
  WinForms reads `KeyEventArgs.KeyCode` against the `Keys` enum (where D0–D9 are
  48–57). The well-index offset changes accordingly (`nKey - 48`).
- **Drag detection** — WPF checks `Mouse.Captured != null` to pause the animation
  during a drag; the WinForms equivalent is
  `Control.MouseButtons != MouseButtons.None`.

➡️ WPF version: [wpf-3d-surface-wellbore-flythrough-proessentials](https://github.com/GigasoftInc/wpf-3d-surface-wellbore-flythrough-proessentials)

---

## Data files

| File | Size | Bundled? |
|------|------|----------|
| `DirData1.txt` | ~100 KB | ✅ committed to the repo |
| `terrain2.bin` | 9 MB | ❌ **not committed** — see below |

`terrain2.bin` is a 9 MB binary elevation grid (2,250,000 `Int32` values). Because
of its size it is **not committed**. Place `terrain2.bin` in the project root before
building; the `.csproj` copies it next to the executable, and the app resolves both
data files at run time via `AppContext.BaseDirectory`. If either file is missing the
app shows an error dialog and exits.

---

## Prerequisites

- Visual Studio 2022
- .NET 8 SDK (Windows)
- Internet connection for NuGet restore
- x64
- A GPU with Direct3D support (the chart uses `RenderEngine.Direct3D`)

---

## How to Run

1. Clone this repository
2. Place `terrain2.bin` in the project root (see **Data files** above)
3. Open `WellBoreChart.sln` in Visual Studio 2022
4. Build → Rebuild Solution (restores the NuGet package automatically)
5. Press F5
6. Press keys 0–9 to fly down each wellbore

> **Designer note:** This project has no `.Designer.cs` file by design — the UI
> is built in code in `MainForm.cs`. There is nothing for the WinForms designer
> to open, which avoids the native-control designer issues entirely.

---

## NuGet Package

References [`ProEssentials.Chart.Net80.x64.Winforms`](https://www.nuget.org/packages/ProEssentials.Chart.Net80.x64.Winforms)
from nuget.org. Package restore happens automatically on build.

---

## License

Example code is MIT licensed. ProEssentials requires a commercial license for
continued use.
