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
