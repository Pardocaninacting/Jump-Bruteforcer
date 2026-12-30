# Changelog

[Download](https://github.com/Pardocaninacting/Jump-Bruteforcer/releases/latest) · [Quick start](README.md) · [简体中文](README.zh-CN.md) · [Search reference](docs/search.md)

## v4.1.0 · 2026-12-30

[Release notes · 中英双语](docs/releases/v4.1.0.md) · [Changes since v4.0.0](https://github.com/Pardocaninacting/Jump-Bruteforcer/compare/v4.0.0...v4.1.0)

### Search a full room

- **Auto is the new default.** It tries Double first and can fall back to Float32. The default search shares up to 97 million states across eligible attempts. Unused states can fund a finer or coarser grid, a retry from an earlier position, or a search in sections. The result shows which attempts ran and which precisions passed replay.
- Launch alignment can start before the difficult jump. The solver can reach a platform, set up the launch Y and continue with the actual landing state. The setup-only A/D option limits when one-pixel nudges are allowed.
- On long jumps, Auto can preserve different landings by platform and horizontal alignment (XA). This helps when a wall contact several jumps earlier determines whether a later opening is reachable.
- After a solve, Auto can reduce key changes and frames, revisit complicated sections and shorten detours that return to the same floor and XA. It replays the remaining inputs after an edit to catch small changes in Y. You can keep the frame count fixed or disable extra refinement.

### Control the search

- Select **Standard** for an uncapped baseline search, **Precision** for Float32 launch setups, or **XA maze** on suitable vine maps. Manual parameters include state limits, separate Y and vertical speed scales, heuristic weights and candidates per key. Multi-state retry can keep several paths that would otherwise share one rounded state.
- The optional **Jtool GMS physics** setting models the tested YoYoYo vine, gravity and platform rules. Select numeric precision separately. Green lines and arrows show vines and boost directions on the map and in playback.
- Open **Tools** when you want a waypoint or an XA check. A waypoint can require a region, a particular XA, a landing or an available double jump. Inspect likely wall contacts and try a suggested waypoint when a search stalls. Suggestions are based on local trials.

### Inspect and reuse a result

- Moving a start or goal keeps the previous solution available for inspection and export. Use **Restore points** or **Ctrl+Z** outside a text field to return to those coordinates. Canceling a search keeps the previous result.
- Step through XA changes and jump directly to the first arrival or the first settled frame. On supported maps, **Edit segment** tries a different return to the same floor. Compare the two replays and copy the edited macro without losing the original.
- The main window, frame inspector, alignment tool and guide now support English and Simplified Chinese. **F1** opens contextual help. **Ctrl+,** opens settings and **F5** starts a search directly from them.

### Moving from 4.0

To reproduce a previous search, start with **Standard**, then restore your physics, precision, A/D and retry choices. Auto allows setup nudges by default. Disable them for a game without d-trick. Check the reported precision and apple timing before using a macro. [Three full-room examples](README.md#three-full-room-examples) include the exact coordinates and replay results.

## v4.0.0 · 2026-12-25

[Release notes](docs/releases/v4.0.0.md) · [Versioned guide](https://github.com/Pardocaninacting/Jump-Bruteforcer/blob/v4.0.0/README.md)

- Separated input simplification from frame minimization. Added frame-by-frame inspection, route comparison, map zoom, endpoint snapping and search cancellation.
- Added Float32 vertical motion, fine retry, experimental launch alignment and the fixed-position Y solver.
- Modeled the two changing apple collision masks and reported valid start ticks. Batch exports gained separate folders and numbered output pairs.
