# Tiny Town Big Trouble — development log

Unity version: 6000.3.22f1 (Unity 6.3 LTS)
Started: 2026-12-02

## Day 0 — setup
- Works: Unity 6 project (Universal 2D, Input System only), private GitHub repo, `.gitignore` for Unity, Git LFS for images/audio/models/fonts.
- Unresolved: nothing.
- Tomorrow: import the kit and build the asset library.

## Day 1 — Unity project, import the kit, see your art
- Works: packages checked (Input System 1.20, URP 17.3, Test Framework 1.6, uGUI 2.0 with TextMeshPro). Copied `Assets/_TTBT` from the 2026-12-02 production kit. Reference copy of the kit kept at `D:\Game Development\TTBT_Kit` (outside the repo).
- Fixed before import: compiled all four assemblies (Core, Game, Editor, Tests) against the Unity 6000.3 reference DLLs with Unity's own Roslyn compiler. One compile error:
  - `TTBTEditorTools.cs` — `Manifest()` returned an unnamed tuple `(Vector2, string)`, so `m.pivot` / `m.family` did not exist (CS1061). Gave the return type named elements `(Vector2 pivot, string family)`.
- In the editor: TMP Essential Resources imported. TTBT → 1 printed "[TTBT] Art reimported with manifest pivots." TTBT → 2 printed "[TTBT] Asset library: 132 sprites, 28 clips, levels ok, fonts ok." and created `Assets/_TTBT/Resources/TTBTAssets.asset`.
- Tests: EditMode Run All — 22/22 passed (TTBT.Tests.CoreTests).
- Note: Unity's first compile happened before the fix landed and showed the CS1061 errors; the next refresh compiled cleanly.
- Unresolved: nothing.
- Tomorrow: Day 2 — the rules core: levels, grid and JSON.

## Day 2 — The rules core: levels, grid and JSON
- Works: TTBT → 4. Validate Levels → "All 33 districts: every baked layout is solved and inside budget."
- Broke it on purpose: T1 road budget 5 → 2 gave "T1: baked layout fails" and "1 baked layouts failed."; `git restore Assets/_TTBT/Levels/levels.json` brought it back and the validator passed again.
- Improved the validator message: an over-budget failure printed empty brackets "()" because it only listed unmet demands. It now also names each over-budget piece, e.g. "over budget: 4 road used, 2 allowed".
- T1 in my own words:
  - Demand: a road from a cell touching Home (1,1) to a cell touching Market (1,7). Budget: 5 road, 2 ramp, 1 bridge. Shortest layout is 7 pieces, so the tutorial has 1 spare road.
  - Why the bank at (1,5) matters: rock at (2,3), (2,4) and (3,5) makes (1,4) → (1,5) the only way east, and (1,5) is height 1. Roads join a neighbour one level up only if the lower cell is a ramp. So (1,4) needs a ramp to climb, and (2,5) needs one to come back down.
  - The shortcut onto a bridge at (1,6) fails: the bridge is height 0 and isn't a ramp. The road must come down at (2,5), bridge at (2,6), and reach Market via (2,7).
- Learned: a culvert is never stored (`HasCulvert` = road layer and utility layer both set). Remaining budget is always budget − Used(), so undo and reset can't desync the counts. Core uses MiniJson because it has no UnityEngine reference.
- Unresolved: nothing.
- Tomorrow: Day 3 — placement rules, upgrades and undo.

## Design change — the city world (2026-12-03)
- Decision: instead of a small board floating in an empty background with a card-grid level menu, the game becomes **one full-screen isometric town**. Districts are neighbourhoods you pan and zoom to, enter, solve, and watch come back to life.
- Why: the reference build feels like a puzzle list, not a place, and looks too much like my previous game (Little Helpers).
- Scope: presentation only. Rules core, levels.json and the golden tests are untouched.
- Plan: small prep on Day 4, Town v1 on Day 11, new days C1–C3 (plus optional C4), solve sequence and ambience on Day 13. New Gate GC, with the card-grid map kept as a fallback.
- Key technical risk found: `Iso.Order` overflows Unity's 16-bit sorting order past row + col ≈ 49, so each district needs its own SortingGroup.
- Full write-up: [Docs/Design/CITY_WORLD.md](Design/CITY_WORLD.md).

## Day 3 — Placement rules, upgrades and undo
- Works: PL01–PL13 (8 test methods; PL07_08_09 and PL11_12 cover several QA cases each) and UR07_InvalidSaveStartsFresh pass.
- Failed a test on purpose: moved the `NotPlaceable` check (rock / fixed building) below the road `WrongTerrain` check in `PlacementValidator.Check`. Two tests went red:
  - `PL01_RoadOnRock` — Expected: NotPlaceable, But was: WrongTerrain
  - `PL10_AnyPieceOnFixedObject` — Expected: NotPlaceable, But was: WrongTerrain

  Why: rock is not land, so the road branch refused it with the wrong reason before reaching the rock check. The order of the checks *is* the behaviour: the player must see the most basic reason first. Restored with `git restore`; all 22 EditMode tests pass again (run outside the editor with Unity's bundled .NET 6 runtime and a small reflection runner).
- Answer to "How do you know your tests test anything?": I broke the rule order and the tests caught it, with a message naming the exact difference.
- Learned:
  - The validator is a pure function that returns the first failing rule in a fixed order.
  - Upgrades (road → ramp, pipe → pump) are one command, so one undo reverts them.
  - Undo and redo replay stored before/after states and never re-run the validator, so an undo can never be refused.
  - The budget is never decremented; it is always computed from the cells.
- Unresolved: nothing.
- Tomorrow: Day 4 — the board on screen: scene, sorting, picking, ghost (Gate G1). Includes the small city-world prep: BoardView under a parent transform.

## Day 4 — The board on screen: scene, sorting, picking, ghost (Gate G1)
- Works: TTBT → 3 builds `Assets/_TTBT/Scenes/Game.unity`. T1 plays: pieces place and remove, toolbar counts go down and up, and the ghost sits on the cell the click places on (corners and height-3 cells too).
- **Gate G1 passed.** Every refusal on T1 shows the red hatched ghost and the right sentence:
  - road on rock (2,3): "Rock or a fixed building. Nothing can go here."
  - road on river (1,6): "Roads go on land. Use a bridge on the river."
  - bridge on land (1,2): "Bridges go on the river."
  - second bridge: "No bridges left."
- Bug found and fixed (commit `fae8cb0`): pressing Play threw `NullReferenceException` in `MenuView.ShowTitle` (line 80) and `ShowSelect` (line 85). The log also said "The referenced script (Unknown) on this Behaviour is missing!"
  - Cause: `CameraRig` and `RainFX` were declared inside `PlacementController.cs`. Unity can only serialize a MonoBehaviour in a scene when its class lives in a file with the same name. So the components worked while the scene was built, but reloaded as missing scripts on Play, and `MenuView.Rig` was null.
  - Fix: moved each class into `CameraRig.cs` and `RainFX.cs`, unchanged, then rebuilt the scene.
- Setting changed: Enter Play Mode → *Reload Domain and Scene*. The Unity 6 template had domain reload off, which keeps static state (e.g. `GameSession.I`) between Play sessions; the kit's code assumes it is reset.
- City-world prep (after G1): `BoardView` lays out tiles, the ghost and pipe/cable lines relative to its `Board` root, and `Pick` converts the mouse point into root space first. The root still sits at (0,0), so nothing on screen changes. Later a district can be placed anywhere in the town by moving its root.
- The flow of one click:

  ```
  mouse click
    → PlacementController.Update      (screen → world → BoardView.Pick → cell)
    → GameSession.PlaceAt(cell)
        → PlacementValidator.Check    (rules, first failing reason)
        → CommandHistory.Do           (store before/after, clear redo)
        → Simulation.Run              (roads, water, power → SimResult)
        → event Simulated
            → BoardView.Refresh       (sprites, pipes, wires, building fade)
            → HudView.Refresh         (demand panel, toolbar counts)
  ```

  GameSession owns state and draws nothing; BoardView draws and decides nothing; PlacementController reads input and owns no rules.
- Projection: x = (col − row)·0.5, y = −(col + row)·0.25 + height·0.125. Sorting: `Iso.Order = ((row + col)·32 + row)·20 + layer`, so nearer cells draw later. Picking tests each cell's top diamond at its own height, and the largest row + col wins.
- Unresolved: nothing.
- Tomorrow: Day 5 — road network and the golden tests.

## Day 5 — Road network and the golden tests
- Works: `SM01_to_06_RoadHeights` and `Golden_AllCasesMatchPythonReference` pass. All 22 EditMode tests are green: 9,939 layouts match the independent Python solver for verdicts, solved flag, wet cells and live cells.
- Seen in the game on T1:
  - roads (1,2)–(1,5) only → "no road touches the Market."
  - full route but no ramp on (1,4) → "road at (1,4) and (1,5) differ by 1 level; the lower cell (1,4) needs a ramp."
  - ramp placed on (1,4) (an upgrade, no extra road) → solved: 7/8 pieces, 0:22, 0 undos, 0 hints. Buildings fade to colour and the rain eases.
- Learned: `Explain` checks in order: road touches A? → road touches B? → first frontier entry next to A's network → "not joined". That's why the ramp message only appears once both ends have road.
- Union-find, in my own words:
  - Every road cell starts as its own set. Each cell looks only east and south, so every pair is checked once.
  - Neighbours join if same height, or 1 apart with a ramp on the lower cell; otherwise a frontier entry (NoRamp / HeightGap) is recorded for the explanation.
  - A road demand holds if any cell touching B has the same root as a cell touching A.
  - `Find` uses path halving; the keys are copied with `ToList()` first because `Find` rewrites `RoadParent`.
- Bug found and fixed: the Report showed an empty box "□" instead of the cross. Unity warned: "The character with Unicode value ✗ was not found in the [AtkinsonHyperlegible-Regular SDF] font asset".
  - Checked all three game fonts with fontTools: none has U+2713 (✓) or U+2717 (✗).
  - Fix: the Report now builds one row per demand with the same `btn_check` / `btn_cross` icons as the Demands panel. The solved card title shows the district name in green instead of a tick. No missing glyphs remain in the code.
- Confirmed: the solved card's timer works (0:22). The kit screenshot showing 0:00 was just how it was captured.
- Unresolved: nothing.
- Tomorrow: Day 6 — water: the downhill rule.

## Day 6 — Water: the downhill rule
- Works: on T2 the pipe route (1,2) → (1,3) → (2,3) → (3,3) → (3,4) → (3,5) → (2,5) → (1,5) → (1,6) goes around the ridge and delivers water. The water overlay (E) shows wet cells with arrows pointing the way the water flows.
- Broke it on purpose: removed (2,3) and put a pipe on the ridge at (1,4) → "wet cells stop at (1,3); next cell (1,4) is 1 higher and has no powered pump."
- How water works, in my own words:
  - Seeds: every pipe or pump touching the reservoir that is no higher than the reservoir. A touching pipe that sits higher is recorded as `AboveReservoir`.
  - A BFS spreads from the seeds to neighbouring pipes and pumps. Water may rise by at most the cell's lift: 1 from a powered pump, 0 from anything else. So it flows flat or downhill freely and climbs one level only at a powered pump.
  - Every refused step becomes a frontier entry (`TooHigh`, or `PumpUnpowered` when an unpowered pump would have lifted it), and `Explain` turns the first one into the sentence the player sees.
  - `FlowFrom` remembers which cell wetted each cell, which is what the overlay arrows draw.
  - Power is computed before water, because a pump's lift depends on it.
- Checked: the old "\u2717 not found in font" warnings in Editor.log all came from play sessions before the Day 5 icon fix was compiled. The Day 6 sessions have no warnings or exceptions, and no ✓/✗ is left in any script, level, scene or asset.
- Unresolved: nothing.
- Tomorrow: Day 7 — power: cables, pumps and "every pump is powered".

## Day 7 — Power, pumps and the "every pump is powered" rule
- Works: T3 solved by hand: pipe (1,2), pump (1,3), pipe (1,4), cables (3,3) and (2,3) from the generator. The powered pump lifts water from (1,3) up to (1,4) and the clinic lights up.
- Broke it on purpose: removed the cable at (2,3) → two red lines, "the pump at (1,3) has no power" and "Pump at (1,3) has no live cable beside it. Every pump must be powered." The pump lamp turns into a hollow ring. The power overlay (T) shows live cables amber and dead ones grey.
- Tests: all 22 EditMode tests pass, including `SM13_14_PowerAndIsolation` and the golden test (roads, water and power all match the Python solver).
- How power works, in my own words:
  - A second BFS that ignores height. Seeds are cable cells touching the generator G. It spreads through cable cells only, and `LiveFrom` records each cell's parent (like `FlowFrom` for water).
  - A pump (placed, or a fixed P) is powered if any of its four neighbours is live.
  - Power runs before water, so water is a simple function of the powered set: lift = 1 at a powered pump, 0 everywhere else.
  - Implicit demand: every pump must be powered, even though no level lists it. `UnpoweredPumps` adds one report line per dead pump, and `Solved` needs all verdicts true *and* that list empty. Without it, a pump would be a free lift.
  - Isolation: a cable never carries water and a pipe never carries power.
- M3 "Lift and Haul": one cable must feed both my pump and the fixed pump P, crossing the river on the only bridge. Attempt skipped for now; the greedy-trap note is still to write.
- Unresolved: nothing.
- Tomorrow: Day 8 — bridges, ramps and culverts on screen (Gate G2).

## Day 8 — Bridges, ramps, culverts on screen (Gate G2)
- Works:
  - Road autotiling on T1: a T of roads around (2,2) shows a T-junction with dead-end arms; removing (2,1) turns the centre into a straight N–S road. (T1 has no room for a full crossroads: rock sits east of every open spot.)
  - T1, T2 and T3 solved by hand (on Days 4–7). M1's hand replay was skipped; its baked layout is covered by SV01/SV02 and the golden test.
  - M1 "Shared Corridor" (from its layout): three bridges with pipes on them at (1,2), (2,2), (3,2), so three culverts, spent automatically (toolbar counter "auto" goes 3 → 0). The road climbs (3,3) → (3,4) → (3,5) with two ramps.
- **Gate G2 passed.** Test Runner → EditMode → Run All: 22/22 green in 0.71 s. Unity console clean. Tagged `gate-g2` (the M1 hand replay was skipped, see above).
- How the pictures are chosen, in my own words:
  - `RoadMask` adds N, E, S, W for each neighbour that has a road layer and is within one level; the string ("", "NS", "NESW", …) names one of 16 road sprites.
  - `RampDir` points the ramp at a neighbour one level higher, preferring one that already has road, so the chevrons always point uphill. Slope and chevrons are two signals for the same thing.
  - Bridge deck NS / EW / X comes from the same mask; rails go on the sides with no road. Back rails draw before the pipe and front rails after it, so a pipe passes through the bridge.
  - Culverts are never placed, only shown on cells with both a road layer and a utility layer. The toolbar only counts them down, which teaches that sharing a cell costs something.
- Unresolved: nothing.
- Tomorrow: Day 9 — report, undo/redo, reset and hints (Gate G3).

## Day 9 — Report, undo/redo, reset and hints (Gate G3)
- Tests: Run All at 01:47 → 22/22 green in 0.72 s, including `UR06_RandomMovesMatchReplay` (200 random place/remove/undo/redo moves per district, compared with a replay on a fresh grid) and `Hints_Step3PieceIsAlwaysPlaceableAndFromABakedLayout` (step-3 hints from empty solve all 33 districts).
- Settings → "Open every district" switched on (needed for E1; everyday districts otherwise open only after M3).
- Skipped: the hand run of the Gate G3 sequence on E1 (build, report, undo ×3, redo ×2, reset, hint to solved, undo the last hint). The automated tests above cover the same sync guarantees, so Gate G3 is not tagged yet; tag `gate-g3` after the E1 run.
- How it works, in my own words:
  - Every report sentence comes from `Explain`: a frontier entry or a plain fact. Nothing is guessed.
  - Reset builds a new empty grid and clears both undo stacks; it does nothing on an empty board. Undos and resets are only counted for the solved card, never punished.
  - Hints: steps 1 and 2 are the rule and clue text from levels.json. Step 3 scores every baked layout by how many of its pieces I already have, picks the best, and places one missing piece that `PlacementValidator` accepts right now, as a normal command labelled "hint", so Ctrl+Z removes it. A hint can never be wrong because it always comes from a verified layout.
- Unresolved: E1 hand run for Gate G3.
- Tomorrow: Day 10 — tutorials T1–T3 playable end to end, HUD complete.

## Design change — Survey, Plan, Build (2026-12-03)
- Decision: the player is in the town. A foreman drives a van through one continuous storm-hit town, arrives at a broken site, plans the fix as a blueprint (the existing puzzle, instant, free undo), then watches a crew build it piece by piece before the place comes alive.
- Why: even with the city world, every district still played as a floating square board (B10 shows it). It felt like my previous game, Little Helpers: Workshop Rescue. I want travelling and building to feel slow and lived-in, without making puzzle mistakes expensive.
- Key idea: thinking is instant, doing takes time. Build only runs on a plan that already works, can be sped up or skipped, and builds in network order (roads, then pipes in `FlowFrom` order, then cables in `LiveFrom` order).
- Scope: rules core, levels.json and the tests are untouched. New pure-C# `TownData`, `Pathfinder` and `BuildPlanner` (with tests); new town rendering, actors, crew and a mode state machine.
- Art gap: the packs have no characters or vehicles. I'm collecting packs (worker, van, truck, construction props, storm damage, town fill); the code is built with placeholders first.
- Plan: seven new World days W1–W7 and Gate GW replace kit Days 10–11 and the city-world days. Kit Days 12–15 follow.
- Full write-up: [Docs/Design/SURVEY_PLAN_BUILD.md](Design/SURVEY_PLAN_BUILD.md). It supersedes [CITY_WORLD.md](Design/CITY_WORLD.md).

## W1 — The town, day/night and weather (2026-12-03)
- Built:
  - `TownData` (pure C#) reads `Levels/town.json` (24 × 34, made by `Tools/town/make_town.py`) and places T1–T3 in it. Its validator checks the town's shape, the depot, every district fitting, park spots on streets, no tall houses hiding playable cells, no overlaps, and that every park can be reached by street from the depot.
  - `TownView` draws the town around the active district (streets, houses, shops, crates, debris, and the other districts as they are). `BoardView` draws the district at its town origin.
  - Depth sorting now uses z instead of sorting order (`Iso.Depth`), so a town this big no longer runs out of sorting numbers.
  - Camera: arrow keys or middle-drag to pan, wheel to zoom towards the pointer, F to frame the district again.
  - `EnvironmentDirector`: a 12-minute day (N skips to the next part of the day), weather Clear / Overcast / Rain / Storm / Fog that changes by itself (J skips), and it clears when the district is solved. URP 2D lights for the sun, a work light, windows and streetlights. Lamps near a district come on once it is repaired.
  - `ReactionFX`: dust when a piece goes down, splashes when water arrives, sparks when power arrives, and a glow on buildings that are restored.
  - Tool **TTBT → 7. Render Actor Sprites…** films a Mixamo character in 8 directions at the town's angle (for the foreman and crew).
- Checks: all four assemblies compile (Unity console clean after restart); 27/27 tests in the offline runner, including 5 new town tests.
- Not yet checked in Play: how the town, sorting, lights and weather look. The Mixamo files have not been downloaded yet, so no actor sprites have been rendered.
- Next: W2 — the foreman walks to each piece as it is placed.

## W2 (part one) — The foreman builds in front of you (2026-12-03)
- Built:
  - `Pathfinder` (pure C#): A* over town cells. The caller decides which steps are allowed, so walkers now and vans later use the same search.
  - `TownWalk`: where people on foot can go. That is grass, streets and debris, land inside districts, and a river cell only where a bridge has been placed. Houses, shops, the depot, crates, rock and district buildings block, and one step can climb or drop only one level.
  - `Foreman`: every piece you place or remove (hints too) becomes a job. He walks there from the district's park spot and does a short build action next to the piece. The rules have already changed, so the puzzle never waits. Up to 3 jobs queue; past that the oldest is dropped, and he hurries when several are waiting.
  - Art: he uses the Mixamo frames from TTBT → 7 (`Actors/Foreman/walking|idle|hammering_<dir>_<ff>`) as soon as they exist. Until then he is a stand-in figure drawn in code (hard hat, hi-vis vest, hammer). Scenes built before today get him added automatically when Play starts.
  - `GameSession.Worked` event (cell, removed); `TTBTAssets.TrySprite` (no warning for missing optional art); `Layer.Actor`.
- Checks: all four assemblies compile; 35/35 tests in the offline runner, with 8 new: shortest route against a BFS on 200 random maps, the one-level climb rule, no route, the foreman reaching every land cell of T1 from its park, river only with a bridge, and stepping off an undone bridge.
- Not yet checked in Play.
- Next: W2 part two — the van. Click-to-move by street, camera follow, site markers, and arriving at a site.

## W2 (part two) — The van (2026-12-03)
- Built:
  - `TownDrive` (pure C#): vans drive on town streets, the depot, and any road, ramp or bridge built in the active district. Built road uses the puzzle's height rule: the same level, or one level with a ramp on the lower cell. So a repaired district can open a new route.
  - `Van`: drives a Pathfinder route cell by cell, with Shift for double speed. A new click while driving turns it from where it is, without a jump. It starts each district parked at its park cell. For now it is a stand-in box van drawn in code (white, orange stripe, amber roof light) in the four street directions.
  - `ModeController` with two modes, Plan and Travel (W3 adds Survey, blueprints and the per-mode HUD):
    - Plan is the puzzle as before. **Esc** gets back into the van.
    - In Travel, the foreman rides in the van and puzzle input is off. Click a street to drive there, or click a district to drive to its park. **Enter** at a park starts planning there. **Esc** opens the district list.
    - Arriving at another district's park loads it and starts planning; locked districts say so.
  - Site markers show in Travel: a cone and a pulsing ring at each park. Orange is to fix, green is repaired, grey is locked.
  - Camera: follows the van in Travel. Looking around (arrow keys, middle-drag) pauses that for 1.5 s, and F brings it back to the van.
  - Scenes built before today get the van and modes added automatically when Play starts. TTBT → 3 builds them in.
- Checks: all four assemblies compile, and Unity compiled part one with no errors. 38/38 tests in the offline runner, with 3 new: every park can be reached from the depot on streets, a built road opens a route, and climbing needs a ramp on the lower cell.
- Not yet checked in Play.
- Next: W3 — Survey and Plan in place (blueprint style, dimmed surroundings, per-mode HUD, a "Back to van" button).

## W3 — Survey and Plan in place (2026-12-03)
- Built:
  - **Survey.** Arriving at a district (by van, or from the district list) starts a short survey. The camera settles on the district, the town around it dims to about 60%, and a fine blueprint grid fades in over its cells. It lasts about 1.4 s; any key or click skips it, and with Reduce motion it is instant. Then Plan.
  - **Blueprints.** In the town, planned pieces draw pale blue and slightly see-through: roads, rails, culverts, pumps and poles, and pipes and wires mixed towards blue (wet and dry still differ). The district's own fixed pump stays normal.
  - **Build.** A working plan no longer counts as a repair in the town. The toolbar's new **Build** button lights up only when every demand holds and every pump is powered. Pressing it builds the plan at once (W4 brings the crew and the build timers). Only then do the pieces turn solid, the dimming and grid fade away, buildings light up, the sky clears, progress is saved and the solved card shows. A built plan is locked; loading the district again starts a fresh plan. Districts outside the town keep the old instant flow.
  - **Per-mode HUD.** In the van only the top bar shows, with a **Plan here** button that works when parked at a district. In Survey only the top bar shows. In Plan you get everything, plus **‹ Van** in the top bar and **Build** in the toolbar. The solved card has a "Back to the van" button.
- Kit Day 10 HUD tour: read; no extra work done for it. The optional first-time coach marks are not done.
- Not done yet: the dashed outline on blueprint pieces (§5.2).
- Checks: all four assemblies compile; 38/38 tests (no rules changed).
- Not yet checked in Play.
- Next: W4 — Build with the crew. That means `BuildPlanner` (with tests), the truck and workers, build timers, speed and skip, and the networks coming alive in order.

## W4 — Build with the crew (2026-12-03)
- Built:
  - `BuildPlanner` and `BuildTimes` (pure C#). This turns a plan into the crew's job list, one job per layer of each cell:
    - roads first, spreading out from the end nearest the truck;
    - then pipes and pumps in the order water reaches them;
    - then cables in the order power reaches them.
    - A culvert goes with the pipe or cable that completes its cell (+1 s).
    - Times are road 2, ramp 3, bridge 5, pipe 1.5, pump 4 and cable 1 seconds. They are tuned in `BuildTimes`, the one place to change them.
  - `GameSession`: Build now starts a crew build. `BuiltGrid` and `BuiltSim` hold only the finished pieces. `BuildPiece` makes one job real, and `FinishBuild` repairs the district (save, solved card, clear sky). The plan is locked while building.
  - `CrewDirector`:
    - An orange truck drives from the depot along the streets, with the camera following, and stops beside the van.
    - Two workers (yellow and green vests) take the jobs in order, walk to each piece and work for its build time.
    - Each finished piece turns from blueprint to solid. Water and power spread only through finished pieces, and a building lights when its finished network reaches it. Dust, splashes and sparks follow the crew, not the plan.
    - After the last piece, the workers climb back in and the truck drives home.
  - HUD while building: a slim progress bar ("Building: 12 of 25 pieces"), **1x / 2x / 4x** and **Skip**, in place of the toolbar and demands. Reduce motion skips at once. You can't drive off while the crew works.
  - The worker is the foreman's code with a job queue, a speed setting and its own vest colour; the truck is the van drawing, bigger and orange.
- Checks: all four assemblies compile; 44/44 tests in the offline runner. The 6 new tests run on every district's verified solution:
  - one job per layer, and the finished build equals the plan and solves;
  - roads, then water, then power;
  - every pipe and cable is built after the piece that feeds it;
  - roads spread from the truck without jumping;
  - culverts go with utilities, and the times add up;
  - the same plan always gives the same order.
- Not yet checked in Play.
- Not done from §5.3: cancelling a build before the crew arrives.
- Next: W5 — Alive and progress: restoration per site from your own layout, local rain, the radio and next-goal arrow, chapter unlocks, the town map with fast travel, save version 2.
