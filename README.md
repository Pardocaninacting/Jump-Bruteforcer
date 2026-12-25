# Jump-Bruteforcer

Find a route through a Needle screen, inspect each frame and export the inputs for a tool-assisted speedrun (TAS). The solver can look for fewer frames or simpler inputs. You can play exported macros with [TheBiob’s OpenGMK fork](https://github.com/TheBiob/OpenGMK).

**[Download the latest Windows x64 release](https://github.com/Pardocaninacting/Jump-Bruteforcer/releases/latest)** · [Frame inspector](#frame-inspector) · [Precise Y alignment](#precise-y-alignment) · [Build and test](#build-and-test)

Install the [Microsoft .NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0), extract the entire `win-x64.zip` archive and run **Jump Bruteforcer.exe**. To check the download, compare the result of `Get-FileHash .\Jump-Bruteforcer-v4.0.0-win-x64.zip` in PowerShell with the release’s `.sha256` file.

![The 603-frame route through ex_hades, with start and goal markers, search settings and macro output](docs/images/route.png)

The map shows where the player's center can move. Obstacles are expanded by the player’s 11 × 21 pixel hitbox so the player can be drawn as a point. The green line above follows a route through [ex_hades.jmap](TestBrute/jmaps/ex_hades.jmap).

## Usage

1. Choose **Import map** and open a JMAP, CMAP or GM82 `instances.txt` file.
2. Left-click the map to place the start (circle) and right-click to place the goal (diamond). Use **Route** to enter exact coordinates and initial vertical speed.
3. Choose **Start search**. The status bar shows the current phase, nodes visited in that pass and elapsed time. **Cancel** stops the current job. After completion, **Visits**, **Heuristic** and the node count describe the primary search. Elapsed time includes collecting and checking alternatives.
4. Select text in **Solution** to copy individual inputs, or choose **Copy macro** to export the selected route to the clipboard. Editing a route or changing maps clears the previous result.

### Try a simple route

Open [45.jmap](TestBrute/jmaps/45.jmap), enter start **(401, 407)** and goal **(434, 263)**, then select **Disable cactus**. Leave **Simplify inputs** on and **Collect alternative routes** off. The solution takes 43 frames. Hold Right throughout (`43R`) and press Jump on frames 1 and 21. The squares in the 4× view show how the player slides along the wall.

![The 43-frame wall climb with one continuous Right input and two jump presses](docs/images/wall.png)

### Search options

Changing a setting clears any incompatible **Align launch Y** or **Retry** selection. Re-enable it manually when it becomes available again. Hover over a disabled option to see which settings to change. The **A/D cost** menu remembers its value while disabled.

- **Float32 (Y, VY)** uses single precision for initial Y and vertical speed, speed after jump release, gravity addition and Y integration. Collision probes during rollback still use double precision. The switch leaves movement and collision rules unchanged. It does not select a Jtool base engine. Search, replay and inspection use the same precision setting. Leave it off for double precision. Typed coordinates retain their original precision.
- **Align launch Y · β** tries to infer a precise launch height for a straight jump toward the goal. Enable **Float32 (Y, VY)**, use zero initial speed and request one ordinary A* route. The estimate requires a solid floor and a unique height for the furthest landing in the probe. It covers flights within Y = 256 to below 512, up to one air jump and three releases. It does not scan other launch columns or model turns in the air. A successful result includes the waits and alignment from your original start. The status bar shows the hand-off frame and height. If the probe cannot supply a verified prefix, ordinary A* starts as usual.
- **Retry at 0.02 · 1M states** enables a budget for the primary A* search. If the 0.1 search runs out of states, it retries from the original start with finer Y and speed keys. The launch attempt, initial search and retry share one million accepted A* states. The alignment solver and optional alternative routes have separate work costs. Hitting the limit leaves the result inconclusive. Leave retry off to keep the original uncapped A* search on large maps.
- **Minimize frames** runs a layered search after A* to look for a shorter route. Launch alignment and precision retry are disabled in this mode. The result is limited by the states retained during deduplication.
- **Simplify inputs** is on by default. For a single easy-to-play route, leave this on and **Collect alternative routes** off. The solver looks for fewer key actions at the same frame count. It can hold an arrow through wall contact, replace rapid reversals with a pause, and drop redundant jump releases. This works with either search mode.
- **Disable cactus** allows at most one jump release per press.
- **Allow A/D (d-trick)** permits a one-pixel nudge on a block or platform in engines that support it. The cost setting applies to the default search. **Minimize frames** ignores the nudge cost in the layered search.
- **Collect alternative routes** lists distinct jump patterns. Choose a route to update the path, notation and macro together. A positive frame delta shows the cost over the shortest route found. The action count includes arrow presses and releases, jump presses and releases, and A/D taps. Holding an arrow costs one press, reversing direction costs a release and a press. All candidates replay against the original goal (X within one pixel, rounded Y equal) or a warp. The goal fields keep the requested coordinates.

### Batch exports

Use **Batch solve…** to select GM82 room folders. Rooms with both a start and a warp are eligible. Each batch with a solved room gets a new folder under `%LOCALAPPDATA%\Jump Bruteforcer macros`. Hover over the status message to see the full path. Rooms with the same name get matching numbered files, such as `Room01 (2).txt` and `Room01 (2).png`. Canceling keeps completed exports.

The latest diagnostic trace is saved separately in `%LOCALAPPDATA%\Jump Bruteforcer\Diagnostics\states.txt`. Set `JUMP_STATE_OUTPUT_DIRECTORY` to redirect it. If the file is locked or the folder is read-only, the solution and macro remain available.

### Apple timing

On maps with apples, **Route → Apple start tick** selects the room counter modulo 30 on the first input. The default is 0. All apples share the Jtool clock. Sprite A is active at ticks 0–14 and B at ticks 15–29. With the default setting, F015 uses A and F016 uses B. **Fixed A** and **Fixed B** match the two stationary settings. The main map previews the initial mask. **Inspect frames** shows the mask and tick used by each input, including in the magnifier.

Start snapping uses the selected mask. Goal snapping accepts a pixel that opens later in the cycle. Each move uses the current mask, including after landing against a solid. A* first keeps one arrival per spatial state. If this pass exhausts its states after a phase-dependent collision, it retries with separate arrival ticks so it can wait for an opening. This can cost more memory and time. The precision retry budget also covers this pass. **Minimize frames** tracks arrival ticks from the outset. Standalone **Precise Y alignment** only accepts movements safe in both phases.

For animated apples, **Valid start ticks** lists every initial counter value for which the final inputs replay successfully. The macro cannot set the room counter. For example, on `delphi1.jmap` select the goal (790, 530) manually because the map has no warp. From (433, 215) with default options and tick 0, the 804-frame route accepts ticks 0–6. A different route can have a different window.

### Map navigation

Scroll over the map to zoom around the pointer, or use **−** and **+** to zoom around the center. Middle-drag or Shift + left-drag to pan. **Fit** restores the entire map. Hover to see the exact Y, the rounded start row and the integer goal row.

Left-drag the start or right-drag the goal. The dashed marker previews the position that will be saved on release. Press **Esc** or release outside the map to cancel. Under **Route → Snap**, both switches are on by default and work independently.

- **Start** preserves the exact Y of a free point. When snapping out of a blocked cell, it also checks for a stable resting height on a solid floor.
- **Goal** drops the fractional part of Y. It accepts free pixels and warps unless a solid or killer blocks them.
- Snapping uses the nearest eligible point within 32 map pixels. If no point qualifies, the previous coordinates and search results stay intact. Disable the relevant switch for unrestricted map selection. Typed coordinates always bypass snapping.

At 4× or higher, squares mark individual frame positions along the route. Ctrl + left-click on the map to inspect the nearest frame. If a route revisits a pixel, the inspector prefers the visit closest to its current frame.

The bruteforcer supports solids, playerkillers, water (1, 2, & 3), platforms, vines, and gravity flippers.
The solver supports synchronized two-frame Jtool apples. Jump refreshers, custom animation speeds and independently moving hazards remain unsupported.

## Precise Y alignment

Import a map, choose a position on a block and click **Precise Y alignment…**.
Enter the fixed X, the full starting Y and the target Y. A fractional target such as
`0.49` uses the integer part of the starting Y. Check the displayed float32 values
before searching. A rounded in-game readout may represent several different starts.

![The fixed-position solver on tomo.jmap, reaching Y 407.489990234375 at rest after 124 frames](docs/images/alignment.png)

**Find fewest jumps** minimizes presses first, then frames. The player must start and
finish at rest on the same solid floor. Each jump has one press and one release, including
same-frame taps. The default allows double jumps and jumping as soon as the floor is
within reach. **Single jumps only** waits for a stable landing before every press.
For example, with free rows 268–343, X=385, start Y=343.4 and target Y=343.489990234375,
press on frames 1 and 6, release on 2 and 10, and wait through frame 33.

The dialog uses a separate normal-gravity, float32 vertical simulation. It reads the
map's column, treats killers and warps as route-ending, and excludes water, platforms,
vines and gravity switches in the jump area. It assumes static geometry and zero
initial speed. Using this dialog leaves the main search settings unchanged.
**Copy timings** includes the exact end height of each segment. **Copy macro** uses
the main emulator format. Replay precision depends on the game's physics.

## Frame inspector

After either search, choose **Inspect frames**. Press **?** to show shortcuts. F000 is the initial state. Each later frame shows the position after applying the inputs in that column. J and R mark jump press and release, including both on one frame. A/D lanes appear when a route uses nudges.

![Frame 236 on ex_hades with the full route, a 4× view of the jump and the input timeline](docs/images/frames.png)

- Drag the trajectory, input strip or overview to seek. Use **← / →** for one frame, **Home / End** for the endpoints and **Space** to play or pause. **Shift + ← / →** moves between events matching the selected filter.
- Click the frame display or press **Ctrl + G**. Enter a frame (`90`, `F090`) or offset (`+5`, `-5`) and press **Enter**. **Esc** cancels. Use **Page Up / Page Down** to switch routes. The event counter shows matches through the current frame out of all matches.
- For a map route, compare the complete path with the 4× view around the current position. The readout and trajectory use the simulated Y at the selected precision, labelled double or float32. Collision checks use its rounded row. Switching routes keeps each route’s frame and filter. Closing the inspector selects the last viewed route for macro export.
- For precise alignment, inspect the float32 Y and vertical speed. The ruler counts representable float values to the target in ULPs. The stable range shows where the player can stand on this floor. Reaching the target while moving and coming to rest can occur on different frames.

### Compare routes

With multiple results, choose **Compare** and select a reference route. Blue lines show the reference path, the blue circle marks its current position and thin blue bars below the active inputs show its keys. **Same frame** matches frame numbers. **Jump N** aligns the Nth jump press on each route, including same-frame taps.

Click **Keys** or **XY** to jump to the first different input or position in the overlapping interval. **XY** detects different Y values even within a single collision row. A dash means there is no such difference in that interval. Outside it, the reference cursor disappears. **End compare** restores the previous frame and filter of each route. The primary route picker controls macro export.

## Build and test

Use a Windows x64 desktop with the .NET 8 SDK. Run these PowerShell commands from the repository root.

```powershell
dotnet build "Jump Bruteforcer.csproj" -c Release
dotnet test TestBrute/TestBrute.csproj -c Release --filter "Category!=Bench&FullyQualifiedName!~TestParsers"
dotnet test TestBrute/TestBrute.csproj -c Release --filter "FullyQualifiedName~TestParsers"
./.github/scripts/package.ps1
```

The first test command covers the solver, macro replay and WPF windows. The second runs all 67 map cases and can take considerably longer. A passing map case means the solver found a route in its simulation. Verify playback in the target game separately. The packaging script writes a ZIP and SHA-256 checksum to `obj/release`.

[Windows build and release](.github/workflows/dotnet-desktop.yml) runs the regular suite on pushes and pull requests to `master`. Use **Run workflow** with the full map option to include the map suite. A pushed stable tag such as `v4.0.0` must match the project version and have a corresponding file in `docs/releases`. The workflow tests and packages that tag before publishing the release.

### Historical benchmarks

These timings compare two earlier revisions of the solver on maps in `TestBrute/jmaps`. They predate the current input simplifier and apple timing model.

| screen | before | after | states visited |
|---|---|---|---|
| `i_wanna_x` (1103 frames) | 49.4 s | **12.7 s** | 166.0M → 85.0M |
| `nameless` (575 frames) | 28.2 s | **6.8 s** | 94.1M → 47.6M |
| `decession` (230 frames) | 28.5 s | **17.5 s** | 87.8M → 87.8M (has vines) |

The full 67-screen regression suite went from 47 minutes to 14 in that comparison. To benchmark the current build, run
`dotnet test TestBrute\TestBrute.csproj -c Release --filter FullyQualifiedName~TestBench --logger "console;verbosity=detailed"`.
The main changes were omitting `FacingRight` from state keys on maps without vines, replacing the binary heap with an integer bucket queue and sharing one `Player.Update` between the three horizontal inputs of a frame.

## Limitations

- The solver targets Yuuutu movement on an 801 × 609 map. Other engines may produce different results.
- Large screens can take substantial memory and time, especially with alternative routes or animated apples.
- **Simplify inputs** can still leave one-frame taps or advanced techniques. Try **Disable cactus** to restrict repeated releases.
- The default search closes a state when first discovered. Two states with the same rounded key can have different outcomes near half-pixel boundaries. Even the finer retry can miss a valid route. A failed search does not prove a jump impossible, and a found route may have a shorter alternative.

## How it works
An A* search is performed over the state transition graph, starting from the start node and ending at the goal node, using the distance from the goal as a heuristic.
This distance weights vertical movement less than horizontal movement because jumping/falling is faster than walking.
**Minimize frames** reuses that solution as a frame bound and then runs a layered breadth first sweep, which seeks a shortest route within the retained state space.

**Simplify inputs** keeps the alignment prefix and A/D taps fixed. It first tries left, right and idle on each frame while matching the exact vertical motion. It tracks the last arrow at each position so holding a key at a wall remains an option. Long routes reconnect every 128 frames to bound memory.

The solver then checks whether it can remove a release or drop unnecessary jumps at the destination. For a warp, it can also delay the final press. Replay must first enter the same warp on the same frame. If multiple warps overlap at the point of contact, the exact pixel must match. Each edit preserves the original route’s valid apple start ticks. A final replay checks the result.

For an earlier version of the interface, see the [original demo](https://github.com/namelessiw/Jump-Bruteforcer/assets/33900090/5dec5ee6-e012-4caa-915c-b99553e772f1) on [Decession](https://delicious-fruit.com/ratings/game_details.php?id=19802).

