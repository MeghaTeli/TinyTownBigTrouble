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
