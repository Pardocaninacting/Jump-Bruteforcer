# Jump-Bruteforcer
A fun tool for automatically TASing Needle screens. It searches for the fastest input sequence to get from a user-chosen starting point to a user-chosen goal point
and outputs the complete set of inputs, as well as visualizations of the player's trajectory and the parts of the map that were explored. It can also export a macro that can be used with 
[this fork of gm8emulator with macro support](https://github.com/TheBiob/OpenGMK) to create a TAS.
## Usage

https://github.com/namelessiw/Jump-Bruteforcer/assets/33900090/5dec5ee6-e012-4caa-915c-b99553e772f1

This is an example of using the bruteforcer on [Decession](https://delicious-fruit.com/ratings/game_details.php?id=19802). The map is not an exact reproduction of the normal game visuals. 
Instead, it is a transformation of the original visuals, the way it would look to a player shrunk from the normal size of 11X21 pixels down to 1 pixel.

1. Choose **Import map** and open a JMAP, CMAP or GM82 `instances.txt` file.
2. Left-click the map to place the start (circle) and right-click to place the goal (diamond). Use **Route** to enter exact coordinates and initial vertical speed.
3. Choose **Start search**. The status bar shows the current phase, nodes visited in that pass and elapsed time. **Cancel** stops the current job. After completion, **Visits**, **Heuristic** and the node count describe the primary search. Elapsed time includes collecting and checking alternatives.
4. Select text in **Solution** to copy individual inputs, or choose **Copy macro** to export the selected route to the clipboard. Editing a route or changing maps clears the previous result.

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

Use **Batch solve…** to select GM82 room folders. Rooms with both a start and a warp are eligible. Each solved room produces a macro and a PNG in `%LOCALAPPDATA%\Jump Bruteforcer macros`. Canceling a batch keeps completed exports and stops the remaining rooms.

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

- Drag the trajectory, input strip or overview to seek. Use **← / →** for one frame, **Home / End** for the endpoints and **Space** to play or pause. **Shift + ← / →** moves between events matching the selected filter.
- Click the frame display or press **Ctrl + G**. Enter a frame (`90`, `F090`) or offset (`+5`, `-5`) and press **Enter**. **Esc** cancels. Use **Page Up / Page Down** to switch routes. The event counter shows matches through the current frame out of all matches.
- For a map route, compare the complete path with the 4× view around the current position. The readout and trajectory use the simulated Y at the selected precision, labelled double or float32. Collision checks use its rounded row. Switching routes keeps each route’s frame and filter. Closing the inspector selects the last viewed route for macro export.
- For precise alignment, inspect the float32 Y and vertical speed. The ruler counts representable float values to the target in ULPs. The stable range shows where the player can stand on this floor. Reaching the target while moving and coming to rest can occur on different frames.

### Compare routes

With multiple results, choose **Compare** and select a reference route. Blue lines show the reference path, the blue circle marks its current position and thin blue bars below the active inputs show its keys. **Same frame** matches frame numbers. **Jump N** aligns the Nth jump press on each route, including same-frame taps.

Click **Keys** or **XY** to jump to the first different input or position in the overlapping interval. **XY** detects different Y values even within a single collision row. A dash means there is no such difference in that interval. Outside it, the reference cursor disappears. **End compare** restores the previous frame and filter of each route. The primary route picker controls macro export.

## Performance
Measured on the maps in `TestBrute/jmaps`, against the state of the search before the optimisation pass:

| screen | before | after | states visited |
|---|---|---|---|
| `i_wanna_x` (1103 frames) | 49.4 s | **12.7 s** | 166.0M → 85.0M |
| `nameless` (575 frames) | 28.2 s | **6.8 s** | 94.1M → 47.6M |
| `decession` (230 frames) | 28.5 s | **17.5 s** | 87.8M → 87.8M (has vines) |

The full 67 screen regression suite went from 47 minutes to 14. `TestBrute/TestBench.cs` reproduces these numbers:
`dotnet test TestBrute\TestBrute.csproj -c Release --filter FullyQualifiedName~TestBench --logger "console;verbosity=detailed"`.
The gains come from three changes that do not alter which states the search visits: dropping `FacingRight` from the deduplication key on maps without vines (it is unobservable there), replacing the binary heap with an integer bucket queue, and sharing one `Player.Update` between the three horizontal inputs of a frame.

## Limitations
- Memory and time intensive for large-screens
- The strats will make liberal and sometimes gratuitous use of window-trick, cactusing, and one-frame stutters, and no attempt is made to make them human-friendly
- Two states that share a quantised key can still have different outcomes near half-pixel boundaries. Even the finer retry can miss a valid jump.
- The targeted fangame engine is Yuuutu.
- The mapsize is fixed at 801X609.
- The default search closes a state when it is first discovered. Quantisation can prevent it from finding a shortest path.

## How it works
An A* search is performed over the state transition graph, starting from the start node and ending at the goal node, using the distance from the goal as a heuristic.
This distance weights vertical movement less than horizontal movement because jumping/falling is faster than walking.
**Minimize frames** reuses that solution as a frame bound and then runs a layered breadth first sweep, which seeks a shortest route within the retained state space.

**Simplify inputs** keeps the alignment prefix and A/D taps fixed. It first tries left, right and idle on each frame while matching the exact vertical motion. It tracks the last arrow at each position so holding a key at a wall remains an option. Long routes reconnect every 128 frames to bound memory. The solver also tests dropping a release if replay rejoins the exact player state, or dropping trailing jump inputs if the player still finishes in the same state or lands on the target pixel. Each edit preserves the original route’s valid apple start ticks. A final replay checks the goal or warp. Other jump timings can still yield simpler solutions.

