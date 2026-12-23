# Jump-Bruteforcer
A fun tool for automatically TASing Needle screens. It searches for the fastest input sequence to get from a user-chosen starting point to a user-chosen goal point
and outputs the complete set of inputs, as well as visualizations of the player's trajectory and the parts of the map that were explored. It can also export a macro that can be used with 
[this fork of gm8emulator with macro support](https://github.com/TheBiob/OpenGMK) to create a TAS.
## Usage

https://github.com/namelessiw/Jump-Bruteforcer/assets/33900090/5dec5ee6-e012-4caa-915c-b99553e772f1

This is an example of using the bruteforcer on [Decession](https://delicious-fruit.com/ratings/game_details.php?id=19802). The map is not an exact reproduction of the normal game visuals. 
Instead, it is a transformation of the original visuals, the way it would look to a player shrunk from the normal size of 11X21 pixels down to 1 pixel.
Click 'Import Map' and select a jmap, cmap, or gm82 instances.txt file to start. You can left click to set the start and right click to set the goal.
Or you can type the coordinates into the textboxes.
Then you can click 'Start search' and get up and grab a cup of coffee. Hopefully it will be done when you get back.
You can right click the inputs list to copy it to the clipboard.
Tick 'Disable cactus' before starting a search to forbid strats that release the jump key more than once per press.
Tick 'Allow A/D (d-trick)' to let the search nudge the kid one pixel sideways with A or D while it stands on a block or platform. Only some engines have that mechanic; the dropdown beside it decides how much the search has to gain from an A/D frame.
Tick 'Optimal mode' to guarantee the shortest input sequence: the search first finds a solution as fast as it can, then sweeps the state space layer by layer inside that bound. It is roughly twice as slow as the default search, which is very fast but can be a couple of frames off on large screens.
Tick 'Prefer concise notation' to have Optimal mode return the shortest sequence written in the fewest input changes. It costs no frames and drops gratuitous cactus releases and back and forth walking.
Tick 'Another equal solution' to shuffle which of the equally good parents claims each state. Pressing 'Start Search' again then returns a different solution of the same length, which is how you collect several equally fast routes and pick the one that is easiest to play.

The bruteforcer supports solids, playerkillers, water (1, 2, & 3), platforms, vines, and gravity flippers.
Notable unsupported objects include anything dynamic (jump refreshers, apple animations, etc.).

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
initial speed. The main search retains its existing physics and settings.
**Copy timings** includes the exact end height of each segment. **Copy Macro** uses
the main emulator format. Replay precision depends on the game's physics.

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
- It is precise up to a 0.2 range of v-aligns, but cannot guarantee finding strats for jumps more precise than that
- The targeted fangame engine is Yuuutu.
- The mapsize is fixed at 801X609.
- The default search closes a state when it is first discovered and deduplicates on a quantised key, so it is not guaranteed to return the shortest path; use 'Optimal mode' when that matters

## How it works
An A* search is performed over the state transition graph, starting from the start node and ending at the goal node, using the distance from the goal as a heuristic.
This distance weights vertical movement less than horizontal movement because jumping/falling is faster than walking.
'Optimal mode' reuses that solution as a frame bound and then runs a layered breadth first sweep, which is exhaustive inside the bound and therefore returns the true optimum.

