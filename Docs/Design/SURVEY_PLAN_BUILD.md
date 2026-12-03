# Design change: Survey, Plan, Build

Status: **Accepted** — 2026-12-03
Replaces: [CITY_WORLD.md](CITY_WORLD.md) (the town as a level menu). Its technical notes on draw order and performance still apply and are repeated here where needed.
Affects: everything after Day 9. Kit Days 10, 11 and 13 are reshaped, and seven new "World" days (W1–W7) are added.
Does **not** affect: the rules core (`Scripts/Core`), `levels.json`, the 33 districts, the golden tests or any puzzle rule.

---

## 1. Why

Even with the city-world plan, every district still played as a square board floating on a dark background (see B10). It is the same feeling as my previous game, Little Helpers: Workshop Rescue. The city world only put many boards side by side.

What I want instead: **the player is in the town**. They travel through it, arrive at broken places, work out the fix, and then watch a crew actually build it, piece by piece, until the place comes back to life. It should feel slow and lived-in, like isometric farming, shop or town-building games, while staying a fair logic puzzle.

## 2. The tension, and how this design solves it

A puzzle needs **cheap experiments**: try, fail, undo, try again. A building game needs **real effort and time**: things take seconds to build and you watch them happen. If every road took ten seconds to build, every wrong guess would cost ten seconds and the puzzle would become a chore.

So the work is split in two:

| | Plan | Build |
|---|---|---|
| What it is | The puzzle. You lay out the fix as a blueprint. | The reward. A crew travels out and builds your blueprint for real. |
| Speed | Instant. Free undo, redo, reset, hints. | Takes time (about 30–90 s per district at 1×). Can be sped up or skipped. |
| Feedback | Demands panel is live, exactly as now. | You watch roads get laid, water flow, lights come on. |
| Mistakes | Free. | Impossible: you only build a plan that already works. |

Thinking stays fast; doing takes time and is satisfying to watch.

## 3. The experience in one paragraph

The game opens on a storm-hit town, full screen, with no board edges anywhere. You are the town's foreman in a small work van, parked at the depot. A radio line tells you the old centre has no road to the market. You drive there through grey, rain-soaked streets past fallen branches and dark windows. At the site, cones mark the damaged block. You step out and **survey**: the camera settles, the block turns into a blueprint, and the familiar demands panel and toolbar appear. You **plan** the fix: ramps, a bridge, a road. When every demand holds, the **Build** button lights up. You press it, and a truck rolls out of the depot with two workers. They drive to the site, unload, and build each piece in turn: digging, laying, hammering. The road appears one tile at a time. When the last piece is done, the rain over the block thins, windows light up, a car drives your new road, and the radio sends you to the next site.

## 4. Design pillars

1. **The puzzle is always perfectly readable.** In Plan mode the playable cells are the brightest thing on screen, and nothing may hide a playable cell, a height or a piece.
2. **Thinking is instant, doing takes time.** Planning never waits on animation. Building never punishes a mistake.
3. **The town is the progress bar.** No stars, medals, coins or streaks (adult tone from the GDD). Progress is a town you can see recovering.
4. **The rules do not change.** Same grids, budgets and demands. `levels.json` stays the single source of truth, and the 22 EditMode tests stay green.
5. **Calm, not busy.** Slow travel, soft rain, a few people. No pop-ups.
6. **The player controls the waiting.** Every wait (travel, build) can be sped up or skipped. *Reduce motion* makes building instant.

## 5. The game loop

```
  ┌──────────┐   drive to a site   ┌──────────┐  step out  ┌──────────┐
  │  TRAVEL  │ ──────────────────▶ │  ARRIVE  │ ─────────▶ │  SURVEY  │
  └──────────┘                     └──────────┘            └────┬─────┘
       ▲                                                        │ (instant)
       │ radio: next site                                       ▼
  ┌──────────┐   last piece built  ┌──────────┐  plan works ┌──────────┐
  │  ALIVE   │ ◀────────────────── │  BUILD   │ ◀────────── │   PLAN   │
  └──────────┘                     └──────────┘   press     └──────────┘
                                                  Build
```

Leaving a site before building is allowed: the plan is kept, and you can come back.

### 5.1 Travel

- **The van** is the player. Click a street to drive there (click-to-move with pathfinding). WASD or the arrow keys also work. The camera follows the van softly. You can still drag to look around, and the camera eases back when you let go.
- Vans drive **only on streets**: the town's existing streets plus every road you have built. Built roads use the same height rule as the puzzle (a ramp is needed between levels), so a district you've fixed literally opens a new route.
- **Sites** are broken districts, marked with cones and a soft pulse. Locked chapters sit behind a barrier and heavy storm cloud.
- **The radio** (one line at the bottom of the screen) gives the next goal: "Clinic on Hill Street has no water." A small arrow at the screen edge points to it.
- **Fast travel:** once you've visited a site, the town map (`M`) lets you jump there. Travel should be pleasant the first time and never a chore after that.
- Travel speed is slow enough to see the town (about 3–6 s between neighbouring sites) and can be doubled with Shift.

### 5.2 Survey and Plan (the puzzle)

- Stepping out at a site starts **Survey**: the camera eases to frame the district (existing `CameraRig.FitTo`), the surroundings dim to about 60% brightness and 70% saturation, and the district's cells show a fine blueprint grid with height chips.
- **Plan** is today's game, with two changes:
  - placed pieces draw as **blueprint pieces**: the same sprites, tinted pale blue, slightly transparent, with a dashed outline;
  - the toolbar gains a **Build** button, enabled only when every demand holds, including "every pump is powered".
- Everything else stays: demands panel, report (Space), hints (H), undo/redo/reset, overlays (Q/W/E/T) and the solved checks.
- `Esc` or "Back to van" returns to Travel and keeps the plan.

### 5.3 Build

- Pressing **Build** locks the plan (no edits, but you can cancel before the crew arrives).
- A truck with a crew of two leaves the **depot**, drives to the site along the streets, parks at the site's nearest street cell, and the workers walk to each piece.
- **Build order follows the networks**, so it looks right and tells the story:
  1. **Roads, ramps and bridges**, starting from the end nearest the truck. The truck can then drive onto finished road.
  2. **Pipes and pumps**, in the order water reaches them from the reservoir (`FlowFrom`). Water visibly follows the workers.
  3. **Cables**, in the order power reaches them from the generator (`LiveFrom`). Each pole lights as it is connected.
  4. **Culverts** are part of whichever piece completes the shared cell.
- **Build times at 1×** (tunable in one data file):

  | Piece | Time | Animation |
  |---|---|---|
  | Road | 2.0 s | dig, lay, tamp |
  | Ramp | 3.0 s | dig, pour, tamp |
  | Bridge | 5.0 s | posts, deck, rails |
  | Pipe | 1.5 s | lay, join |
  | Pump | 4.0 s | place, bolt |
  | Cable | 1.0 s | pole up, string wire |
  | Culvert | +1.0 s | added to the piece that shares the cell |

  A 25-piece district takes about 60 s at 1×. Speed controls: 1×, 2×, 4×, and **Skip** (finishes instantly). *Reduce motion* means Skip is automatic.
- During Build the HUD shows only a slim progress bar, the speed buttons and Skip.

### 5.4 Alive

When the last piece is done:

1. The blueprint grid fades out.
2. Rain over the district eases, and the storm-to-restored building fade from Day 13 plays.
3. One or two signs of life switch on: lit windows, water shimmer in the pipes, a car on the new road, people walking, smoke from the mill.
4. The solved card appears (pieces, time, undos, hints, one solver line), then the radio gives the next site.
5. The crew drives back to the depot.

The district now stays restored in the town, built from **the player's own layout**.

### 5.5 Day, night and weather (added 2026-12-03)

The town has a full day (default 12 real minutes) and changing weather, so it never looks the same twice.

- **Time of day:** dawn, day, dusk and night tint the whole town through one global 2D light; the sky colour follows. Every world sprite uses the lit sprite material, so nothing needs repainting.
- **Weather:** Clear, Overcast, Rain, Storm and Fog, blending over about 6 s. A broken district pulls the sky towards rain and storm; solving it clears the sky at once, then the weather wanders (mostly fair) every 70–140 s.
- **Night lights:** windows in restored buildings and streetlights near repaired districts glow at dusk and night. Areas still broken stay dark: the storm took their power. Lights flicker as they catch.
- **Readability rule:** a warm work light over the active district rises with darkness, so the puzzle is always readable, even at midnight in a storm.
- **Rain:** slants with the wind, crosses the view at any zoom, splashes on the ground. Lightning only in storms.
- *Reduce motion* removes rain, splashes, flicker and lightning.
- Debug keys while testing: **N** jumps to the next part of the day, **J** to the next weather.

### 5.6 The town reacts while you plan (added 2026-12-03)

Planning stays instant, but the town answers every move:

- a dust puff where road, ramp or bridge goes down (and a smaller one for pipes, cables and removals);
- a splash on each cell water newly reaches;
- sparks on each cable newly live and each pump newly powered;
- a warm glow and a flicker when a building's demand is met.

These compare each simulation with the one before, so place, remove, undo, redo and hints all react the same way.

**The foreman builds in front of you (W2).** When you place a piece, the foreman walks to that cell and does a short build action. The piece is placed at once in the rules, so the puzzle never waits; the foreman catches up visually. Pressing Build later still sends the full crew for the real construction (§5.3).

## 6. The town

### 6.1 Layout

- One continuous isometric town, roughly 70 × 70 cells, with no visible edges: the ground runs past the screen and the camera is clamped inside it.
- One river runs through the middle (many districts have river cells), with hills to the north-east for the height-heavy chapters.
- The 33 districts are placed into the town as blocks. Their puzzle cells **are** town cells; there is no separate board.
- Chapter areas, unlocked in the existing order:

  | Chapter | Districts | Town area | Unlocks after |
  |---|---|---|---|
  | 1 — After the Storm | T1–T3 | Old centre, by the depot | start |
  | 2 — Shared Crossings | M1–M9 | Riverside and the bridges | T3 |
  | 3 — One Bottleneck | E1–E11 | The hills and the mill | M3 |
  | 4 — Blackout | B1–B10 | The dark industrial east | E3 |

- **Between districts**: streets, sidewalks, houses, trees, fences and storm debris (filler). Filler never affects a puzzle.
- **Occlusion rule:** no filler object taller than one height level may stand directly south, east or south-east of a playable cell, because those positions draw in front of it.

### 6.2 Data

A new file, `Levels/town.json`, read with `MiniJson` like `levels.json`:

```jsonc
{
  "version": 1,
  "size": [70, 70],
  "rows": [ "...", "..." ],          // filler: s = street, g = grass, w = river, h1–h3 = hill, b = building, t = tree, ...
  "depot": [34, 30],
  "sites": [
    { "id": "T1", "origin": [30, 36], "park": [33, 35], "chapter": 1 },
    { "id": "T2", "origin": [24, 40], "park": [27, 39], "chapter": 1 }
  ]
}
```

`origin` places the district's own grid (row 0, col 0) at that town cell. `park` is the street cell where the van and truck stop. The district's terrain always comes from `levels.json`, so the town can never disagree with a puzzle.

## 7. Technical plan

### 7.1 What changes

| Area | Change |
|---|---|
| `Scripts/Core/*` (existing) | **None.** |
| `levels.json`, golden tests | **None.** |
| New `Core/TownData.cs` | Parses `town.json`, gives the street graph and site positions. Pure C#, no Unity. |
| New `Core/Pathfinder.cs` | A* over town cells. Vans: streets plus built road (same height rule as `Simulation`). Workers: any walkable land. Pure C#, tested. |
| New `Core/BuildPlanner.cs` | Turns a solved grid and its `SimResult` into an ordered list of build jobs (§5.3). Pure C#, tested. |
| New `Game/TownView.cs` | Draws the filler town in chunks; only chunks near the camera are active. |
| New `Game/Actors/*` | `Van`, `Truck`, `Worker`, `Pedestrian`, `Car`: move along paths, pick an animation by direction. |
| New `Game/CrewDirector.cs` | Runs a build: truck trip, worker jobs, timers, speed and skip; tells `BoardView` when each piece becomes real. |
| New `Game/ModeController.cs` | The state machine: Travel → Survey → Plan → Build → Alive. Each mode switches HUD panels, input and camera. |
| `BoardView` | Built at the site's town origin (already prepared on Day 4). Adds blueprint style and a "built" set of cells. |
| `PlacementController` | Active only in Plan mode. Picking only considers the active site's cells. |
| `CameraRig` | Follow (with look-ahead), pan, zoom, clamp, `FlyTo` / `FitTo`. |
| `HudView`, `MenuView` | Per-mode HUD; radio line; town map with fast travel. The card-grid district select is kept behind a setting as the fallback. |
| `ProgressSave` | Version 2: van position, visited sites, saved plans, the built layout per solved site. Version 1 saves upgrade automatically; invalid saves still start fresh (UR07). |

### 7.2 Draw order (decide on W1)

`Iso.Order = ((row + col)·32 + row)·20 + layer` overflows Unity's 16-bit `sortingOrder` past row + col ≈ 49, and the town is 70 × 70. Moving actors also need to sort correctly between cells.

- **Plan A: sort by depth, not by order.** Every town sprite shares one sorting layer and order; its depth is written into position z from the same formula (a small step per order value). With the 2D renderer's transparency sort set to orthographic, Unity draws further-away sprites first. Actors compute z from their continuous position, so a van between two cells sorts correctly. One spike on W1 proves or kills this.
- **Plan B: one SortingGroup per 16 × 16 chunk**, ordered by chunk diagonal, with actors re-parented to the chunk they stand in.

### 7.3 Performance

About 4,900 cells × 2–4 sprites, plus props and up to ~30 actors.

- Only chunks near the camera are active, and only the active site has a full interactive `BoardView`.
- Restored sites far away use their static sprites with no line renderers.
- Target: 60 fps at 1440p on a mid-range PC, measured on W7.

## 8. Art

### 8.1 What we have

Terrain, roads, ramps, bridges, pipes, cables, pumps, the 6 building types (storm and restored), crates and debris. The SBS packs in `D:\Game Info` add more buildings, roofs, stairs and crates. **There are no characters or vehicles.**

### 8.2 What we need (the user is collecting packs)

Must match: true 2:1 isometric, 256 px tile width (128 px packs scale ×2), a flat toon style close to SBS, and a commercial-use licence.

| Priority | Item | Directions / frames |
|---|---|---|
| Must | Foreman or worker: walk, work (dig/hammer/carry), idle | 4 (ideally 8) directions |
| Must | Nature as separate sprites: trees, bushes, grass tufts, flowers (for wind sway) | static; the sway is a shader |
| Must | Van and truck | 4 directions |
| Must | Construction props: cones, barriers, scaffolding, pipe stack, cable reel, depot yard | static |
| Should | Storm damage: fallen trees, debris, puddles, broken poles | static, plus a "cleared" state |
| Should | Town fill: sidewalks, fences, hedges, more trees, benches, streetlights (off/on) | static |
| Nice | Pedestrians and cars for the Alive phase | 4 directions |

### 8.3 Until the art arrives

Everything is built first with **placeholders** (coloured iso boxes with a direction notch for actors, the existing crates for props). The code never waits for art, and the art pass on W6 only swaps sprites through the asset library.

## 9. Schedule

Days 1–9 are done (Gate G3's hand run still to do). From here:

| Day | Content |
|---|---|
| **W1** | Town data and rendering: `town.json`, `TownView`, the depth-sorting spike (Plan A), Chapter 1 area hand-made with T1–T3 placed in it, camera pan/zoom/clamp. *TTBT → Validate Town*. **Plus** day/night, weather, night lights and town reactions (§5.5, §5.6). Chunked drawing moves to W7. |
| **W2** | The foreman: a character (placeholder until the art arrives) who walks to each piece you place and builds it (§5.6). Then the van: `Pathfinder` (with tests), click-to-move, camera follow, site markers, arriving at a site. |
| **W3** | Survey and Plan in place: `ModeController`, `BoardView` at the site origin, blueprint style, dimmed surroundings, per-mode HUD, back to the van. Also covers kit Day 10's HUD lessons. |
| **W4** | Build: `BuildPlanner` (with tests), `CrewDirector`, truck and workers, timers, speed and skip, networks coming alive in order. |
| **W5** | Alive and progress: restoration per site, local rain, radio and next-goal arrow, chapter unlocks, town map with fast travel, save version 2. |
| **W6** | Art pass: process the downloaded packs, swap the placeholders, animations by direction, filler variety, style consistency. |
| **W7** | Whole town: all 33 sites placed, performance pass. **Gate GW.** |
| 12 | Kit Day 12 as planned: Expert and Blackout, solver parity, Gate G4. |
| 13 | Kit Day 13 (feel, audio, title), with the Alive phase from §5.4. The title screen is a slow drive through the stormy town. |
| 14–15 | QA and release, with the town cases from §10 and the silent playtest from kit Day 10. |

Kit Day 11's saving work moves into W5; its card-grid map becomes the fallback.

**Gate GW (end of W7):** the whole town loads; you can drive to every unlocked site, plan, build and see it come alive; quit and relaunch keeps everything; the 22 EditMode tests, the new Core tests, *Validate Levels* and *Validate Town* pass; 60 fps target met or a plan exists.

**Fallback if GW fails:** keep the town with fly-to (no van), keep Plan → Build with the crew. If that also fails, ship with the card-grid map and in-place building only.

**Cut order (first to go):** pedestrians and cars → per-site rain → fast-travel map (keep the radio arrow) → worker animations beyond walk and work → truck (workers walk from the depot). **Never cut:** puzzle readability, instant planning, Skip.

## 10. Testing

- Existing: 22 EditMode tests and *Validate Levels*, green every day.
- New Core tests:
  - `Pathfinder`: shortest route on a small map; a van can't climb two levels or cross water without a bridge; a built road opens a route.
  - `BuildPlanner`: every piece of the plan appears exactly once; roads come before pipes and cables; pipes follow `FlowFrom` order; cables follow `LiveFrom` order.
  - Save v2: a v1 save upgrades; an invalid save starts fresh.
- *TTBT → Validate Town*: every district has exactly one site; sites don't overlap; each site's `park` cell is a street reachable from the depot; the occlusion rule holds; chapter areas match the unlock gates.
- New QA cases: drive to each chapter's first site; leave a site mid-plan and come back (plan kept); Skip and 4× give the same result as 1×; quit during a build and relaunch.
- Blind playtest question: *"Where would you go next?"*

## 11. Open questions

1. **Van or foreman on foot?** Proposal: van. It is faster, reads better at town zoom, and makes built roads matter.
2. **Build only when solved, or allow partial builds?** Proposal: only when solved for now. Partial builds would need demolition and change how undo works.
3. **Day and night?** Decided 2026-12-03: **yes** (§5.5), with the work-light rule so the puzzle stays readable.
4. **Ambient life in unsolved areas?** Proposal: none. The contrast is the point.
5. **Touch and mobile later?** Click-to-move and drag already work with touch, so it costs little to keep open.
