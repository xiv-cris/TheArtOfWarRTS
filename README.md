# The Art of War: a strategy game that teaches Sun Tzu

A pausable real-time strategy game built in **Godot 4.7 (.NET / C#)** from the design document. You plan before battle, read an enemy who lies to you, keep your army fed, and break morale instead of killing every soldier. A bloodless win scores highest. Book passages appear only in the debrief and the field notebook, never during play.

This is the prototype "vertical slice":
- one map with mixed terrain and one river crossing
- you against one AI general who has a hidden fault (one of the five faults in chapter 8)
- supply lines, morale and routing
- deception and intelligence reports
- a debrief showing the turning points, each with a "replay from this moment" button

## How to play it

1. Open Godot 4.7.2 (.NET version).
2. In the Project Manager, choose **Import**, then pick this folder's `project.godot`.
3. Press **F5** (or the ▶ Play button, top right). Godot builds the C# code and starts the game.

Click **How to play** in the game for the full rules.

### Controls

- **Left-click / drag a box**: select regiments. Hold Shift to add to the selection.
- **Right-click**: move, or attack the enemy under the cursor.
- **Shift + order**: add the order as a waypoint after the current one, to send troops the long way round.
- **Order keys**, then click the target (right-click cancels):
  - M move
  - A attack
  - H hold
  - P probe
  - F feigned retreat
  - B ambush
  - R raid
- **Q**: draft orders for several regiments, then **Enter** sends them all at once. Press Q again to discard the draft.
- **V**: switch between the flat map and the 3D view. In 3D, hold **Shift** and middle-drag to turn and tilt the camera.
- **Home**: reset the view.
- **F11**: switch between fullscreen and a window.
- **Space**: pause.
- **1 / 2 / 3**: game speed.
- **Mouse wheel**: zoom. **Arrow keys** or **middle-drag**: pan.
- **Esc**: clear the selection.

## Making a stand-alone .exe

The finished game is `build/TheArtOfWar.exe`. It is one file that needs neither Godot nor .NET on the other PC.

To rebuild it after changes, in Godot:
1. Choose **Project → Export…** and select **Windows**.
2. Click **Export Project** and turn **Export With Debug** off.

This uses the Windows template in `_export_template/`, so the full 1.2 GB template download is not needed. Keep `TheArtOfWarRTS.sln`: without it the export contains no game code.

## Project layout

| File | What it does |
|---|---|
| `src/Data.cs` | Terrain, unit types, captain traits, orders, objectives, the five faults, the 18 principles with their quotes |
| `src/GameMap.cs` | The hand-built map, A* pathfinding, supply distance fields |
| `src/GameState.cs` | All match state, the opening deployment and reports, and snapshots for replay |
| `src/Sim.cs`, `src/SimWorld.cs` | The rules: riders, movement, combat, morale and routing, supply, fog and intelligence, depots, siege, the daily cost of war, scoring |
| `src/AI.cs` | The enemy general and his hidden fault |
| `src/MapView.cs`, `src/WorldLayer.cs` | Map drawing, fog, camera and mouse input |
| `src/View3D.cs` | The optional 3D view: landscape, scenery, soldiers, camera |
| `src/Hud.cs`, `src/UiKit.cs`, `src/G.cs` | Top bar, side panel, planning, debrief, field notebook (saved to `user://notebook.json`) |
| `src/Main.cs` | Main loop and the test modes |
| `src/SimTest.cs` | Scripted balance test wars |

## Test modes (for development)

Run these from this folder:

```powershell
& "path/to/Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . -- --simtest
```

This plays 20 scripted wars (4 strategies × 5 faults) and prints the results.

```powershell
& "path/to/Godot_v4.7.2-stable_mono_win64_console.exe" --path . -- --shot play shot.png
```

This saves a screenshot of a scripted moment. The other names are `menu`, `plan`, `draft` and `debrief`. Add `--3d` for the 3D view. Use `input` to send real mouse and keyboard events and check that the controls work.

`_web_prototype/` holds the earlier browser version, kept only for reference. Godot ignores it, and it can be deleted.
