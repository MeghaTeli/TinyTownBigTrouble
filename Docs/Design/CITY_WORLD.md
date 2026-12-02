# Design change: the city world

Status: **Superseded** on 2026-12-03 by [SURVEY_PLAN_BUILD.md](SURVEY_PLAN_BUILD.md). Kept for its draw-order and performance notes.
Affects: Day 4 (small prep), Day 11, Day 13, plus 3–4 new "City" days.
Does **not** affect: the rules core (`Scripts/Core`), `levels.json`, the golden tests, any puzzle rule.

---

## 1. Why

The kit's reference build presents each district as a small square board floating in an empty dark background, with a grid of cards as the level menu. It is clean, but:

- It feels like a puzzle *list*, not a *place*. Nothing connects district 4 to district 5.
- About 40% of every gameplay screen is empty backdrop.
- It is the same look as my previous game (Little Helpers: everything on one square board). I want this one to feel different.

**Goal:** the player should feel they are **moving around a town** and bringing it back to life one neighbourhood at a time, the way isometric farming and shop-management games feel. The puzzles stay exactly as they are; only how they are presented changes.

## 2. The experience in one paragraph

You open the game and see the whole town, full screen, under a storm: grey, dark and raining. You drag to look around and scroll to zoom. Neighbourhoods you can fix glow faintly. Click one and the camera glides down into it: the street grid fades in over the houses, the budget bar slides up, and you are solving. The rest of the town stays visible around you. When every demand holds, the grid fades away, the rain over that neighbourhood stops, windows light up, and the camera eases back out to show your district glowing among the dark ones. Thirty-three districts later, the whole town is lit.

## 3. Design pillars (what must stay true)

1. **The puzzle is always perfectly readable.** In a district, the playable cells are the brightest thing on screen. Scenery outside the puzzle is calmer (dimmed and slightly desaturated) and may never hide a playable cell, a height, or a piece.
2. **The town is the progress bar.** No stars, medals or streaks (adult-tone pillar from the GDD). Progress is a town you can see recovering.
3. **The rules do not change.** Every district is still the same grid, budget and demands. `levels.json` stays the single source of truth, and the 22 EditMode tests stay green.
4. **Calm, not busy.** Ambient life is small and slow: a few lights, a car, smoke. Never pop-ups, never coins.

## 4. How it works

### 4.1 The town (replaces the card-grid district map)

- One large isometric scene. All 33 districts are placed into it as **neighbourhoods**, each at a fixed town position.
- Chapters are **areas of town**, in the order you unlock them:

  | Chapter | Districts | Town area (proposal) | Unlocks after |
  |---|---|---|---|
  | 1 — After the Storm | T1–T3 | The old centre, by the river | start |
  | 2 — Shared Crossings | M1–M9 | Riverside and the bridges | T3 |
  | 3 — One Bottleneck | E1–E11 | The hills and the mill | M3 |
  | 4 — Blackout | B1–B10 | The dark east side / industrial edge | E3 |

  (Gates are the same as Day 11's.)
- **Locked areas** sit under heavy storm cloud and can't be clicked. Unlocking a chapter clears the cloud over that area with a short camera move.
- **Between districts** is non-playable filler town: streets, houses, trees, the river. It is built from the SBS Town, Roads, Pathways and Object packs (CC0, already in `TTBT_Kit/SourcePacks`, mostly unused so far).

### 4.2 Camera

| Input | Action |
|---|---|
| Drag (left or middle mouse) / arrow keys / WASD | Pan the town |
| Mouse wheel / pinch / `+` `-` | Zoom, clamped between "whole town" and "one district" |
| Click a district | Glide in (≈0.8 s ease) and enter it |
| `Esc` / "Town" button | Glide back out to where you were |

- The camera is clamped to the town's bounds, so you can never pan into emptiness.
- The first launch skips free roam and glides straight into T1. The town opens up after T1 is solved, so new players learn the rules before exploring.

### 4.3 Inside a district (replaces the floating board)

- The camera frames the puzzle using the existing `CameraRig.FitTo` logic, which already leaves room for the HUD.
- The **grid overlay and height chips appear only on playable cells**, and only while you are inside a district.
- The surrounding town stays on screen, dimmed to roughly 60% brightness and 70% saturation, so the eye goes to the puzzle.
- **Occlusion rule:** no filler object taller than one height level may stand directly south, east or south-east of a playable cell (those positions draw in front of it). This is enforced in the town layout, and checked by a validator (see §6).
- Picking (`BoardView.Pick`) only considers cells of the active district.

### 4.4 Solving (extends Day 13's restoration)

Everything Day 13 already does (rain eases with `StormLevel`, buildings fade from storm to restored, the town-restored chord) stays. On solve, add:

1. Grid overlay fades out (0.4 s).
2. Local rain over the district stops; neighbouring areas keep theirs.
3. Restored ambience switches on in that district: lit windows, a car on solved roads, flowing water in solved pipes, smoke from a solved mill or generator.
4. Camera eases out to a medium zoom so you see the district glowing among dark ones. The solved card appears.

### 4.5 Ambient life (cuttable, in this order)

Each solved district gets **one or two** small loops, never more:

| Item | Where | Cost |
|---|---|---|
| Lit windows (sprite swap / glow) | restored buildings | tiny — Day 13 already has restored sprites |
| Water shimmer in solved pipes | pipe network | small — flow arrows exist |
| Chimney smoke | mill, generator | small — particle system |
| One car driving solved roads | road network | medium — path follow on the road graph |
| Birds or people | anywhere | cut unless time is left |

## 5. Technical plan

### 5.1 What changes, what doesn't

| Area | Change |
|---|---|
| `Scripts/Core/*` | **None.** |
| `levels.json`, golden tests | **None.** |
| New `Levels/town.json` | Town layout: size, filler tiles, and for each district its town origin `(row, col)` and chapter area. Read with `MiniJson`, like `levels.json`. |
| `BoardView` | Takes a **district origin**: it builds under a parent transform placed at the district's town position, so all existing `Iso.CellToWorld` maths stays local and unchanged. `Pick` converts world → district-local first. |
| New `TownView` | Draws the filler town, plus one *static* (non-interactive) view of every district: storm or restored sprites, and solved pieces drawn from the player's saved layout or the baked solution. |
| `CameraRig` | Adds pan, zoom and clamping, `FlyTo(bounds)` and `FlyOut()`. `FitTo` stays and is used for the in-district frame. |
| `MenuView` | The district-select card grid is replaced by the town. Keep the old card grid behind a setting until the town passes Gate GC (fallback). |
| `GameSession.PreviewScreen` | `DistrictMap` becomes `Town`. |
| `ProgressSave` | No change to the format; the town reads the existing solved list. |

### 5.2 Draw order (important)

`Iso.Order(row, col, layer) = ((row + col) * 32 + row) * 20 + layer`. Unity's `sortingOrder` is a 16-bit value (max 32767), so a **single town-wide grid overflows past row + col ≈ 49**. A town holding 33 districts is far bigger than that.

**Solution:** each district, and each filler block, is its own **`SortingGroup`**. `Iso.Order` stays local inside the group (unchanged). The groups are ordered against each other by their town position, using the same "further down the screen draws later" rule. Districts never overlap each other on screen, by layout, so sorting between groups is simple. This needs to be decided before Day 11 and tested on Day C1 with two adjacent districts.

### 5.3 Performance

33 districts × ~60–100 cells × several sprites, plus filler, comes to roughly 15–25k sprites.

- Districts and filler far from the camera use their **static view** (a few sprites per cell, no line renderers).
- Only the active district builds the full interactive `BoardView`.
- If it's still heavy: render each locked or unvisited district once to a texture (an "impostor") and show that.
- Target: 60 fps at 1440p with the whole town in view on a mid-range PC. Measure on Day C2.

### 5.4 Art

- Filler uses the same SBS packs as the buildings, so the town looks like one place.
- **Style consistency:** the kit's flat vector props (generator, water tower, pump, poles) clash with the photo-textured SBS buildings. Pick one direction on Day C3: either repaint the props with SBS-like texture and shading, or swap to SBS equivalents where they exist.
- Storm and restored tinting applies to filler too: town-wide grey that warms as more chapters are solved.

## 6. Schedule

The Days 3–10 order stays: the city needs a working board, rules and HUD first. Changes:

| Day | Original | Now |
|---|---|---|
| 4 | Board on screen, Gate G1 | **+ small prep:** build `BoardView` under a parent transform (origin `(0,0)` for now). No visible change. |
| 11 | Mastery chapter, **card-grid district map**, saving | Mastery chapter and saving as planned. **The district map becomes Town v1:** `town.json` for chapter 1 and 2 areas, `TownView` with static districts, camera pan/zoom/clamp, click → `FlyTo` → enter, `Esc` → out. |
| C1 | — (new) | **SortingGroups and two adjacent districts.** Prove the sorting between groups, picking in the active district only, the occlusion validator (menu: *TTBT → Validate Town*). |
| C2 | — (new) | **Full town layout:** all 33 districts and filler, chapter areas, storm-cloud locks and unlock reveal. Performance pass and measurement. |
| C3 | — (new) | **Art consistency:** filler variety, prop restyle decision, dim/desaturate outside the active district. |
| 12 | Expert and Blackout, solver parity, Gate G4 | As planned; the districts simply live in their town areas. |
| 13 | Feel: storm, restoration, audio, title | **+** solve sequence from §4.4, local rain, ambience items from §4.5 in cut order. The title screen becomes a slow pan over the stormy town. |
| C4 | — (new, optional) | Buffer and polish. Cut first if time is short. |
| 14–15 | QA, release | As planned. The QA plan adds town checks (§7). |

**New gate — GC (end of C2):** the whole town loads; every unlocked district can be entered from the town, solved and exited; the 22 EditMode tests and Validate Levels still pass; 60 fps target met or a plan exists. **Fallback:** if GC fails, ship with the card-grid map (kept behind a setting) and the in-district surroundings only. The game still gains most of the feel.

**Cut order for city work (first to go):** birds/people → car → C4 buffer → filler variety → storm-cloud unlock animation → local per-district rain (use global `StormLevel` only). **Never cut:** puzzle readability rules (§3.1, §4.3) and the fallback.

## 7. Testing

- Existing: 22 EditMode tests, Validate Levels. Both must stay green every day.
- New editor validator, *TTBT → Validate Town*:
  - every district in `levels.json` has exactly one town position;
  - no two districts' bounds overlap;
  - the occlusion rule holds (no filler taller than one level directly S, E or SE of a playable cell);
  - every chapter gate area matches Day 11's gates.
- New QA cases (add to the QA Test Plan on Day 14): enter and exit each chapter's first district; pan and zoom clamp at all edges; a locked district can't be entered; solving updates the town without a reload; quit and relaunch keeps the town's lit state.
- Blind playtest question (Day 14): *"Show me where you'd go next"*, to check whether the town makes the next goal obvious.

## 8. Open questions

1. **Town shape:** one river through the middle (fits the many river districts) or several islands? Proposal: one river, two banks, hills to the north-east.
2. **Do districts show the player's own solution** in the town, or the baked one? Proposal: the player's own. It's more personal, and `ProgressSave` would need to store it (small format addition, decide on Day 11).
3. **Mobile / touch** later? Camera input should be designed for both from day one; costs little.
