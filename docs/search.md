# Search and replay reference

[Quick start](../README.md) · [简体中文](../README.zh-CN.md) · [Changes](../CHANGELOG.md)

- [Automatic search](#automatic-search) · [Waypoints and XA](#waypoints-and-xa) · [Edit a segment](#edit-a-segment)
- [Manual options](#search-options) · [Parameters](#search-parameters) · [Launch alignment](#starting-before-a-narrow-passage) · [Batch exports](#batch-exports)
- [Jtool GMS physics](#jtool-gms-physics) · [XA maze retry](#advanced-retry-for-xa-mazes) · [Apple timing](#apple-timing)
- [Map navigation](#map-navigation) · [Precise Y alignment](#precise-y-alignment) · [Frame inspector](#frame-inspector) · [Limitations](#limitations)

## Choose a strategy

### In-app guide

Choose **Guide** or focus a control and press **F1**. The guide takes the place of the map while you read. Use the **?** buttons beside section headings to jump to a topic. You can edit settings beside the guide and start a search directly. Press **Esc** to return to the map with your edits and previous view intact.

Guide search accepts terms in either language. Try `multi-state`, `判重`, `贴墙`, `JC` or `.5ya BH`. For frame playback, open **?** → **Frame guide…** in the inspector. The separate alignment window also has a guide.

### Search presets

The sidebar shows the current physics, numeric precision, retry strategy and state limit. Select a preset to replace the search options in one step.

| Preset | Physics | A* search |
| --- | --- | --- |
| **Auto** (default) | Legacy, Double with a Float32 fallback | Try several strategies with one budget. Stop at the first route and simplify it. |
| **Standard** | Legacy, double precision | No state limit or extra precision retry. Cycling apples may require a long timing search. |
| **Precision** | Legacy, Float32 | Check launch heights where supported. Allow A/D only for setup. Use A* weight 3 with a shared budget of 4M states and a 0.02 retry on exhaustion. |
| **XA maze** (maps with vines) | Jtool GMS, Float32 | Multi-state retry after 12M states or an exhausted first pass, up to 150M total. |

The three manual presets request one route with simplified inputs, allow cactus and leave frame minimization off. They preserve the start, goal, speed, apple tick, snap choices and stored A/D cost. **Standard** and **XA maze** turn off A/D and launch alignment. A map identifies vine locations. The game determines how they work. If boosting requires jump and a fresh press away from a vine, try **XA maze**. Importing a map leaves Jtool physics off unless you already enabled it.

For a narrow jump in a Float32 game, import the map, keep its start and warp, select **Precision** and press **F5**. The sidebar shows which assists are active. If the game does not support one-pixel nudges, turn off **Allow A/D** in **Options** first. An aligned solution shows the last preparation frame, exact Y, X and XA. With **Setup only**, it also shows the frame and XA change for a nudge, or confirms no nudge was used. The route can be longer than one found at weight 1.

### Automatic search

**Auto** → **Options** lets you lock the numeric precision, allow setup nudges in games with d-trick, edit pass limits and choose what happens after solving. **Reset** restores the Auto defaults. The five editable limits add up to 97M states by default. The later passes use states left over from previous attempts. Auto checks the combined route from the original start. Step numbers match the settings even when Auto skips a step.

| Step | When it runs | What changes |
| --- | --- | --- |
| 01 | First | Standard grid and weight 1, with a 1M state limit |
| 02–03 | When 01 hits its limit | Y and VY scales of 3/4 (32M states) and 4/3 (48M states), both with weight 2 |
| 04 | If still unsolved | Weight 3 with up to 4M states. The default precision fallback uses Float32 here and tries launch alignment when possible |
| 05 | If still unsolved | A finer 0.02 grid with weight 3 and up to 12M states. Returns to Double unless Float32 is locked |
| 06 · Standard+ | If 01 hit its limit and more than that limit remains | Restart 01 with the remaining budget |
| 07 · Sections | If budget remains and Auto detects a suitable static room | Try to connect precise landings in Double, carrying the actual state between segments. Start on solid ground at zero vertical speed and target a warp |
| 08 · Adaptive retry | If budget remains in a supported static room | Try a different grid or roll back to an earlier state. After long jumps, keep landings by platform and XA, including when the goal is a coordinate. Replay the route from the original start. |

**After solving** defaults to reducing key changes and trying to save frames. Adaptive passes revisit dense inputs and recently edited sections. Select fixed length to keep the frame count, or disable extra refinement to keep the initial solution with ordinary input simplification. Replanning can replace long detours and has a separate state allowance. Screening skips turns that appear necessary given the next landing, jump or horizontal alignment. Disabling it can find more shortcuts at a higher cost.

Auto can shorten a detour that returns to the same floor and horizontal alignment. It replays the remaining inputs to catch even small differences in landing Y. To experiment with another way back, open **Inspect frames**, select a frame on the floor and choose **Edit segment** on supported static maps.

**A/D for setup only** allows a nudge while approaching a launch point in the Precision pass, including after an earlier landing. Adaptive retry may try a single tap on solid ground before the first jump. Turn off A/D if the target game lacks d-trick support.

Check **Solution** before exporting. **Verified in Double only** means the solver reached the goal in Double and the same inputs failed in Float32. Verify the precision and engine rules for your game. The pass log and refinement timings follow the inputs. The state counter covers work across Auto passes. **Visits** shows the final pass, and for Sections it covers queued positions. A limit or an exhausted grid can still leave valid routes undiscovered.

### Waypoints and XA

In Auto, open **Tools** above the map and choose **Waypoint** to require a visit to a floor or area. Click a floor to select its span or drag a box. Set an XA, require a landing with **Stand**, or require an available double jump on entry. The route must reach both the waypoint and the final goal in one continuous replay. Closing **Tools** keeps your waypoint visible and active until you choose **Clear**.

Choose **Tools** → **XA** to view possible wall contacts or step through changes on a replayed route. A partial route confirms only the approach to a waypoint. Open **Tools** to see any suggestions from Auto. Trying a suggestion is optional and uses the existing search budget.

**Waypoint advice** can suggest a platform and XA when coarse retries stall. The samples show which approaches worked locally. They do not prove that every route must go through that platform. **Try suggestions automatically** spends up to 20M unused coarse states testing a suggestion. A manual waypoint takes precedence.

A manual waypoint replaces the ordinary Auto sequence with a search through that area using the combined budget. Use this on a static map without apples, vines, one-way platforms or Jtool GMS physics. The waypoint search skips A/D and the separate launch alignment pass. If the current route already satisfies the constraint, you can keep it.

In [32px_precision.jmap](../TestBrute/jmaps/32px_precision.jmap), try Auto from `(49, 567.4)` to `(702, 279)` with no waypoint. Step through **XA** to see why the player goes right. On F307, a wall at X506 shortens a horizontal step and changes XA from 0 to 2. The return trip now reaches the narrow opening on a different alignment.

![The XA tool selects the wall at X506 on frame 307 of 32px_precision](images/xa.png)

### Edit a segment

Use **Inspect frames** → **Edit segment** to test a shortcut between two visits to the same floor. Start with a route that reaches the goal on its last frame in both precisions. The editor supports ordinary static maps with zero initial vertical speed, no waypoint or A/D, and no apples, vines, one-way platforms or Jtool GMS physics.

1. Choose a settled frame on a solid block after any launch setup. All inputs through this frame stay fixed.
2. Set **Rejoin XA** for the next jump from this floor. The rejoin point uses the original takeoff X. Adjust **Y range ±px**, **Extra frames** and **State limit** to bound the search.
3. Leave **Keep every input after rejoining** checked to preserve the rest of the route. Clear it to let the solver add or remove one later jump release to correct a small difference in landing Y.
4. Choose **Try edit**. A preview must replay in both precisions without increasing the action count. Use **Compare** to inspect it and **Copy new macro** to export it. The original route stays available.

## Manual search

### Search options

For manual control, choose **Standard**, **Precision** or **XA maze**. Use **Options** to edit physics, search strategy, retry strategy and inputs. Switch to **Parameters** to adjust state limits, grid scales and weights. Both pages have a fixed **Start search** button. Valid changes apply immediately. **Custom** appears when no preset matches. **Reset** on the Options page applies **Standard**. Selecting a preset replaces any custom parameters with the settings for that preset.

| Shortcut | Action in the main window |
| --- | --- |
| F1 | Open help for the focused control. Press F1 again in the guide to close it |
| Ctrl+F | Focus search in the open guide |
| F5 or Ctrl+Enter | Start from the route, settings, the guide or the expanded solution |
| Ctrl+, | Toggle the settings panel. Returning to Parameters selects your last active numeric field when available |
| Shift+F5 | Cancel a running search or batch |
| Esc | Close the guide, leave settings or the expanded solution, or cancel a map selection |

A search opens the results automatically. To repeat an experiment, use **Ctrl+,** to reopen the panel, edit the value and press F5. Use **Route** or Esc to leave settings without running a search. An invalid numeric edit blocks starting a search and is discarded on leaving the panel.

Changing a setting clears any incompatible **Align launch Y** or **Retry** selection. Re-enable it manually when it becomes available again. Hover over a disabled option to see which settings to change. Switching off an option required by **Setup only** also turns off A/D. The cost choices keep their previous value.

- **Float32 (Y, VY)** uses single precision for initial Y and vertical speed, speed after jump release, gravity addition and Y integration. Collision probes during rollback still use double precision. The switch leaves movement and collision rules unchanged. It does not select a Jtool base engine. Search, replay and inspection use the same precision setting. Leave it off for double precision. Typed coordinates retain their original precision.
- **Align launch Y** looks for a precise straight jump toward the goal. It requires **Float32 (Y, VY)**, zero initial speed and one ordinary A* route on a map without vines. The probe needs a solid floor and a unique height for the furthest landing. It covers straight flights within Y = 256 to below 512, up to one air jump and three releases. The macro includes the full approach from the original start.
- **Fine retry** restarts from the original position with finer Y and speed keys when the initial search exhausts its queue and states remain. The launch attempt, initial search and retry share the total limit. The manual default is 1M accepted A* states. The **Precision** preset sets it to 4M. A failed search shows how many states each pass used and whether the retry started. Hitting the limit leaves the result inconclusive. Use **Single** with a total of 0 for uncapped A*.
- **Multi-state retry** is an advanced option for one A* route. By default, the first ordinary search runs for up to 12 million accepted states. If it exhausts its queue or reaches this limit, a second search starts at the original position. Both passes and any launch attempt share 150 million states. On easy maps the first successful pass finishes the job. The two retry options replace each other. Both are off by default.
- **Minimize frames** runs a layered search after A* to look for a shorter route. Launch alignment and both retries are disabled in this mode. The result is limited by the states retained during deduplication.
- **Simplify inputs** is on by default. For a single easy-to-play route, leave this on and **Collect alternative routes** off. The solver looks for fewer key actions at the same frame count. It can hold an arrow through wall contact, replace rapid reversals with a pause, and drop redundant jump releases. This works with either search mode.
- **Disable cactus** allows at most one jump release per press.
- **Allow A/D (d-trick)** permits a one-pixel nudge on a block or platform in engines that support it. **Setup only** restricts it to the final walk to a detected launch column after landing. It requires **Align launch Y**, cactus and a map without apples or vines. Ordinary movement, the jump itself and fallback searches use no A/D in this mode. **Fastest**, **Balanced** and **High cost** permit nudges throughout the route with increasing penalties. **Minimize frames** ignores these costs in the layered search.
- **Collect alternative routes** lists distinct jump patterns. Choose a route to update the path, notation and macro together. A positive frame delta shows the cost over the shortest route found. The action count includes arrow presses and releases, jump presses and releases, and A/D taps. Holding an arrow costs one press, reversing direction costs a release and a press. All candidates replay against the original goal (X within one pixel, rounded Y equal) or a warp. The goal fields keep the requested coordinates.

### Search parameters

Choose a manual preset, then **Options** → **Parameters**. **Single**, **Fine retry** and **Multi-state** change the retry strategy and leave physics unchanged. **Defaults** restores the numeric values for all strategies and keeps the current options. Each strategy keeps its state limits during the current session.

| Field | Meaning |
| --- | --- |
| Total states | Whole count up to 2,147,483,647. You can enter `500k` or `1.5M`. Single accepts 0 for unlimited. Fine retry defaults to 1M and Multi-state to 150M. The Precision preset sets Fine retry to 4M. |
| First pass limit | Must be smaller than the total. Fine retry accepts 0 to wait for the first pass to exhaust its queue. Multi-state defaults to 12M. A positive limit can trigger a retry even with work left in the first queue. |
| Y scale and VY scale | Independent integer scales from 1 to 1000 for each pass. A scale of 10 rounds the duplicate key in steps of 0.1, 50 in steps of 0.02, and 1000 in steps of 0.001. The queued state, collision checks and replay keep the chosen physics precision. |
| Weight | Multiplier from 1 to 100 on the A* distance estimate. First pass and Fine retry default to 1, Multi-state retry to 2. The Precision preset uses 3 for both passes. Larger values can favor progress toward the goal at the expense of route length. |
| Auto retry grid | Multi-state uses Y/VY scales 6/8 for vines under Jtool GMS physics or for cycling apples and 10/10 elsewhere. Clear this box to edit them. |
| States per key | In sensitive regions, Multi-state keeps 1, 2 or 4 representatives. Two splits by the parity of the projected row three frames ahead. Four also considers the row eight frames ahead. |
| Collect routes (target) | Aim for 2–64 routes. The default is 8. Grouping similar routes and trying other jump timings can produce fewer or more results. Requesting alternatives switches off Multi-state and launch alignment. |

Start with a modest state limit when increasing precision. A finer grid can use several GB. A limit covers accepted states in the primary A* search, including its launch attempts. Extra routes, the alignment solver and frame minimization have separate costs. Frame minimization uses its own search settings. The controls for A* passes are disabled in that mode.

### Starting before a narrow passage

Leave **Disable cactus** unchecked. If the starting column offers no alignment, **Align launch Y** can scan ahead for a platform facing a narrow opening between hazards. It tries to reach that platform, settle, walk to the launch column and adjust the height with up to three stationary jumps. Enable **Allow A/D** only if your engine supports one-pixel nudges. Some launch columns cannot be reached by walking three pixels at a time from the landing point.

This experimental pass tries one passage toward the goal, probes at most 32 columns and skips maps with apples or vines. The approach uses up to 500,000 A* states. A failed attempt falls back to the ordinary search if budget remains. With **Retry** enabled the approach and the following searches share its state limit. A failed search can still have a valid solution.

### Batch exports

Use **Batch solve…** to select GM82 room folders. Rooms with both a start and a warp are eligible. Each batch with a solved room gets a new folder under `%LOCALAPPDATA%\Jump Bruteforcer macros`. Hover over the status message to see the full path. Rooms with the same name get matching numbered files, such as `Room01 (2).txt` and `Room01 (2).png`. Canceling keeps completed exports.

The latest diagnostic trace is saved separately in `%LOCALAPPDATA%\Jump Bruteforcer\Diagnostics\states.txt`. Set `JUMP_STATE_OUTPUT_DIRECTORY` to redirect it. If the file is locked or the folder is read-only, the solution and macro remain available.

## Movement and collisions

### Jtool GMS physics

Green lines on the map and in **Inspect frames** mark vines. The arrows point in the boost direction. Where a vine overlaps a wall or hazard, the gray or red outline still marks the collision boundary.

On maps with vines, gravity arrows or platforms, **Options** → **Jtool GMS physics** selects the tested Jtool 6.1 YoYoYo rules with collision order `125643` and immediate gravity flips. It applies to the search and replay. Leave it off for the original rules. **Float32 (Y, VY)** is a separate setting.

- Jtool GMS uses a one-pixel vine contact distance independent of facing. Press away to move 3 px. To boost 15 px, hold jump and press away or press both on the same frame. Holding the direction across consecutive contacts preserves horizontal speed. Standing on a solid prevents a vine jump.
- A gravity arrow shifts the player origin by 4 px, resets vertical speed and restores the air jump on contact. Inverted collisions and warps check the mask 4 px below the origin. A manual goal still refers to the origin.
- Platforms resolve before hazards. The solver checks for a hazard again at the landing position. Inverted platform landings use the platform Y plus 24 px.

These settings vary across engines. The OpenGMK text macro uses taps for jump and release and may play differently in engines that read held keys.

### Advanced retry for XA mazes

For **I wanna ←**, load the map, keep PlayerStart and Warp, and select **XA maze**. Check that the initial vertical speed and apple tick are both 0. The sidebar should show **Jtool GMS**, **Float32**, **Multi-state retry** and **150M states**. Choose **Start search**. Both passes use the same physics, initial speed, apple clock and input restrictions.

With the XA maze preset, the second pass keeps X exact and uses a heuristic weight of 2. On maps with Jtool GMS vines or cycling apples, the duplicate key rounds Y and vertical speed at scales 6 and 8. Other maps retain the ordinary 0.1 resolution. Near vines, gravity arrows, warps and changing apple pixels it keeps up to four representatives per key, distinguished by the parity of projected rows after 3 and 8 frames. On maps without vines it also does this around hazards. These projections only choose which candidates to retain. Every movement uses the full simulated state.

For cycling apples the retry tracks possible arrival ticks along each path. It can insert real neutral inputs where waiting is safe on both sprites. The finished inputs must replay from the selected start. Fixed apple settings stay fixed. The retry can use several GB of memory. It trades search breadth for extra precision near obstacles and may miss a route that ordinary uncapped A* finds. Reaching the limit is inconclusive.

### Apple timing

On maps with apples, **Route → Apple start tick** selects the room counter modulo 30 on the first input. The default is 0. All apples share the Jtool clock. Sprite A is active at ticks 0–14 and B at ticks 15–29. With the default setting, F015 uses A and F016 uses B. **Fixed A** and **Fixed B** match the two stationary settings. The main map previews the initial mask. **Inspect frames** shows the mask and tick used by each input, including in the magnifier.

Start snapping uses the selected mask. Goal snapping accepts a pixel that opens later in the cycle. Each move uses the current mask, including after landing against a solid. A* first keeps one arrival per spatial state. If this pass exhausts its states after a phase-dependent collision, it retries with separate arrival ticks so it can wait for an opening. This can cost more memory and time. The precision retry budget also covers this pass. **Minimize frames** tracks arrival ticks from the outset. Standalone **Precise Y alignment** only accepts movements safe in both phases.

For animated apples, **Valid start ticks** lists every initial counter value for which the final inputs replay successfully. The macro cannot set the room counter. In [delphi1.jmap](../TestBrute/jmaps/delphi1.jmap), enter the goal manually because there is no warp. With Auto, start `(441, 209)`, goal `(790, 530)` and tick 0, the 835-frame solution accepts ticks 0–3. A different route can have a different window.

### Map navigation

Scroll over the map to zoom around the pointer, or use **−** and **+** to zoom around the center. Middle-drag or Shift + left-drag to pan. **Fit** restores the entire map. Hover to see the exact Y, the rounded start row and the integer goal row.

Left-drag the start or right-drag the goal. The dashed marker previews the position that will be saved on release. Press **Esc** or release outside the map to cancel. Under **Route → Snap**, both switches are on by default and work independently.

- **Start** preserves the exact Y of a free point. When snapping out of a blocked cell, it also checks for a stable resting height on a solid floor.
- **Goal** drops the fractional part of Y. It accepts free pixels and warps unless a solid or killer blocks them.
- Snapping uses the nearest eligible point within 32 map pixels. If no point qualifies, the previous coordinates and search results stay intact. Disable the relevant switch for unrestricted map selection. Typed coordinates always bypass snapping.

At 4× or higher, squares mark individual frame positions along the route. Ctrl + left-click on the map to inspect the nearest frame. If a route revisits a pixel, the inspector prefers the visit closest to its current frame.

Moving a marker keeps the previous result visible with its original endpoints. **Restore points** or **Ctrl+Z** outside a text field restores those coordinates. Canceling a new search preserves the previous result. Finishing a search replaces it, including when no solution is found.

The solver supports solids, hazards, three types of water, platforms, vines, gravity arrows and synchronized two-frame Jtool apples. Jump refreshers, custom animation speeds and independently moving hazards remain unsupported.

## Precise Y alignment

Import a map, choose a position on a block and click **Precise Y alignment…**.
Enter the fixed X, the full starting Y and the target Y. A fractional target such as
`0.49` uses the integer part of the starting Y. Check the displayed float32 values
before searching. A rounded in-game readout may represent several different starts.

![The fixed-position solver on tomo.jmap, reaching Y 407.489990234375 at rest after 124 frames](images/alignment.png)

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

**XA** is the horizontal alignment (`X mod 3`). Normal 3 px steps preserve it. A wall can shorten a step, and A/D nudges can also change XA. The route fields and map cursor show the alignment at the indicated X. Goal XA describes the marker only. It does not impose a new condition on the finish.

In **Inspect frames**, select **XA change** and press **Shift+←** or **Shift+→** to step between changes. Each event shows the previous and new XA, calculated from the recorded positions.

After either search, choose **Inspect frames**. Press **?** to show shortcuts. F000 is the initial state. Each later frame shows the position after applying the inputs in that column. J and R mark jump press and release, including both on one frame. A/D lanes appear when a route uses nudges.

Click **Arrival** or **Settled** below the map to jump to the first frame that reaches the target or the first frame standing there with zero vertical speed and the double jump available. A single button appears when the two coincide. Warp entry ends the replay. The inspector never adds frames to wait for a landing.

![On ftfa-3, the player arrives on F831 and stands still on F832](images/frames.png)

- Drag the trajectory, input strip or overview to seek. Use **← / →** for one frame, **Home / End** for the endpoints and **Space** to play or pause. **Shift + ← / →** moves between events matching the selected filter.
- Click the frame display or press **Ctrl + G**. Enter a frame (`90`, `F090`) or offset (`+5`, `-5`) and press **Enter**. **Esc** cancels. Use **Page Up / Page Down** to switch routes. The event counter shows matches through the current frame out of all matches.
- For a map route, compare the complete path with the 4× view around the current position. The readout and trajectory use the simulated Y at the selected precision, labelled double or float32. Collision checks use its rounded row. Switching routes keeps each route’s frame and filter. Closing the inspector selects the last viewed route for macro export.
- For precise alignment, inspect the float32 Y and vertical speed. The ruler counts representable float values to the target in ULPs. The stable range shows where the player can stand on this floor. Reaching the target while moving and coming to rest can occur on different frames.

### Compare routes

With multiple results, choose **Compare** and select a reference route. Blue lines show the reference path, the blue circle marks its current position and thin blue bars below the active inputs show its keys. **Same frame** matches frame numbers. **Jump N** aligns the Nth jump press on each route, including same-frame taps.

Click **Keys** or **XY** to jump to the first different input or position in the overlapping interval. **XY** detects different Y values even within a single collision row. A dash means there is no such difference in that interval. Outside it, the reference cursor disappears. **End compare** restores the previous frame and filter of each route. The primary route picker controls macro export.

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
