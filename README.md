# Jump Bruteforcer

[简体中文](README.zh-CN.md) · [Download for Windows x64](https://github.com/Pardocaninacting/Jump-Bruteforcer/releases/latest) · [What changed in 4.1](CHANGELOG.md) · [Search reference](docs/search.md)

Find a route through a Needle map, see exactly when to press and release each key, and export a macro for [TheBiob’s OpenGMK fork](https://github.com/TheBiob/OpenGMK). Start with **Auto**. It tries several ways through a room, then looks for fewer inputs and a shorter replay.

![An Auto route across 32px_precision with the start, goal, path and input summary](docs/images/route.png)

In [32px_precision.jmap](TestBrute/jmaps/32px_precision.jmap), start at `(49, 567.4)` and aim for `(702, 279)`. With zero initial vertical speed and the default Auto settings, this run cut 97 frames and reduced 240 key actions to 196. The resulting 1,040-frame route replayed in both Double and Float32.

## Get started

1. Install the [Microsoft .NET 8 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Download the **win-x64 ZIP** from [Releases](https://github.com/Pardocaninacting/Jump-Bruteforcer/releases/latest), extract the entire archive and run `Jump Bruteforcer.exe`.
2. Drop a JMAP, CMAP or GM82 `instances.txt` onto the window, or press **Ctrl+O**. When available, the map supplies the player start and warp. Check the green circle and gold diamond before searching.
3. Left-click to set the start and right-click to set the goal. For a precise start, type the full Y value under **Route**. Typed coordinates bypass snapping. A coordinate goal accepts X within 1 px on the requested rounded Y row. Entering a warp also finishes a route.
4. Keep **Auto** selected and press **F5**. **Shift+F5** cancels a search. The percentage tracks the state budget, so elapsed time can vary between passes.
5. Choose **Inspect frames** to check the route, or **Copy macro** for the selected solution. Check the reported physics, precision and any valid apple ticks before playing the macro in the game.

To verify the download, run `Get-FileHash .\Jump-Bruteforcer-v4.1.0-win-x64.zip -Algorithm SHA256` in PowerShell and compare the hash with the release’s `.sha256` file.

Switch between **English** and **简体中文** in the toolbar. **F1** opens help for the focused control. Guide search accepts both languages, including `XA`, `贴墙` and `.5ya BH`.

## Choose a search

| Preset | When to use it | Default behavior |
| --- | --- | --- |
| **Auto** | A first attempt, especially on a full room | Shares up to 97M states across eligible passes. Starts in Double, can try Float32, then checks the final inputs in both precisions. |
| **Standard** | A baseline run or a custom experiment | Legacy movement, Double and one uncapped A* search. Timing searches can take a long time. |
| **Precision** | A tight launch in a Float32 game | Tries launch alignment where supported and a finer retry within 4M states. |
| **XA maze** | A vine map whose game uses the tested Jtool GMS rules | Float32 with multi-state retry. The first pass gets up to 12M states out of 150M total. |

Use **Options** or **Ctrl+,** to change settings. Press **F5** directly from the panel. Manual presets expose **Parameters** for state limits, Y and vertical speed scales, heuristic weights and candidates per key. Choosing a preset replaces custom search settings.

**Check the game’s movement rules.** Auto and Precision can use one-pixel A/D nudges during setup. Turn this off if the game lacks d-trick. If you know the precision, choose **Double only** or **Float32 only** in Auto. The map records vine locations, but the game determines how vine jumps work. Green lines mark vines and the arrows point in the boost direction.

### Three full-room examples

Use the linked files, default Auto settings, vertical speed 0 and the exact coordinates below. Leave **Tools** closed. The figures are example replays from v4.1.0. A different start, engine or search setting can change the route.

| Map | Start → goal | How Auto got through | Replay |
| --- | --- | --- | --- |
| [32px_precision](TestBrute/jmaps/32px_precision.jmap) | `(49, 567.4) → (702, 279)` | Kept separate landings by platform and XA | 1,040 frames · both precisions |
| [beat_the_tomodati](TestBrute/jmaps/beat_the_tomodati.jmap) | `(49, 87) → (688, 560)` | Retried with an adaptive grid | 946 frames · both precisions |
| [quadruple_vfpi](TestBrute/jmaps/quadruple_vfpi.jmap) | `(49, 87) → (752, 416)` | Connected precise landings in sections | 1,693 frames · Double only |

**Double only** means the same inputs failed in Float32. Always check the target game. An exhausted search or a state limit can still leave a valid solution undiscovered.

## Read and improve a route

**Try a 43-frame wall climb.** Open [45.jmap](TestBrute/jmaps/45.jmap), set `(401, 407) → (434, 263)` and select **Standard**. In **Options**, check **Disable cactus**, leave **Simplify inputs** on and press **F5**. Hold Right throughout (`43R`) and press Jump on frames 1 and 21. [View the climb at 4×](docs/images/wall.png).

**Try another start.** After solving, move either endpoint. Outlined markers and a faded route show the previous run, which you can still inspect or copy. **Restore points** or **Ctrl+Z** outside an input field brings back both coordinates. Canceling a new search keeps the previous result. A completed search replaces it, even on failure.

### Frame inspector

Ctrl+click the path to inspect the nearest frame. F000 is the start. Each later column shows the state after that input. **J** marks a jump press and **R** a release. Use **← / →** to step, **Space** to play, **Ctrl+G** to seek and **Shift+← / →** to move between filtered events.

![The frame inspector shows arrival at F831 and a settled landing at F832 on ftfa-3](docs/images/frames.png)

On [ftfa-3.jmap](TestBrute/jmaps/ftfa-3.jmap), Auto from `(573, 567.4)` to `(484, 87)` reaches the goal on **F831**. The player is still falling. **F832** is the first settled frame with zero vertical speed and a double jump available. Use **Arrival** and **Settled** below the map to see the difference.

### Waypoints and XA

**XA** is `X mod 3`. Normal steps move 3 px and keep the same XA. Contact with a wall can shorten a step and change it. The XA beside the goal describes the marker. To constrain the route, open **Tools** above the map.

- **XA** shows candidate walls or the actual alignment changes on a route. In the [32px_precision example](docs/images/xa.png), the wall at X506 changes XA from 0 to 2 on F307.
- **Waypoint** in Auto lets you click a floor or drag a rectangle and require an XA, a landing or an available double jump. The constraint stays visible when you close Tools. **Clear** removes it. A suggested waypoint is optional.
- **Edit segment** in the inspector lets you try a different return to the same floor on supported maps. Compare the replay and copy the edited macro separately. The original solution stays available.

### Precise Y alignment

For a fixed-position setup, open [tomo.jmap](TestBrute/jmaps/tomo.jmap) and choose **Precise Y alignment…**. Enter X `410`, start Y `407.4` and target `.49`. **Find fewest jumps** reaches Float32 Y `407.489990234375` at rest in eight presses and 124 frames. [See the timing table](docs/images/alignment.png). For a jump in the middle of a route, use [launch alignment](docs/search.md#starting-before-a-narrow-passage) instead.

## Reference and troubleshooting

- [Auto passes, budget and refinement](docs/search.md#automatic-search) · [Manual options](docs/search.md#search-options) · [Parameters](docs/search.md#search-parameters)
- [Vines and Jtool physics](docs/search.md#jtool-gms-physics) · [Apple timing](docs/search.md#apple-timing) · [Map navigation](docs/search.md#map-navigation)
- [Compare routes](docs/search.md#compare-routes) · [Batch exports](docs/search.md#batch-exports) · [Limitations](docs/search.md#limitations)

## Build and test

Use Windows x64 and the .NET 8 SDK. From the repository root, run the regular tests, then the slower 67-case map suite if needed.

```powershell
dotnet build "Jump Bruteforcer.csproj" -c Release
dotnet test TestBrute/TestBrute.csproj -c Release --filter "Category!=Bench&FullyQualifiedName!~TestParsers"
dotnet test TestBrute/TestBrute.csproj -c Release --no-build --filter "FullyQualifiedName~TestParsers"
./.github/scripts/package.ps1
```

The [packaging script](.github/scripts/package.ps1) writes the ZIP and its SHA-256 checksum to `obj/release`. The [Windows workflow](.github/workflows/dotnet-desktop.yml) tests pushes and pull requests to `master`. For a stable release, the version tag, project version and [release notes](docs/releases) must match.

