# Mixamo source files (foreman and crew)

Drop the Mixamo FBX files here. They import automatically as Generic rigs (`MixamoImportSettings` in
`Scripts/Editor/ActorSpriteRenderer.cs`). Walk, idle, dig, hammer and work clips loop.

Then **TTBT → 7. Render Actor Sprites…** films them from the game's isometric angle in 8 directions and writes
256 × 256 PNG frames to `Art/Sprites/Actors/<Name>/<clip>_<dir>_<frame>.png`. Run **TTBT → 2** afterwards.

## Files to download (all for the same character)

| File name to save as | Mixamo download | Settings |
|---|---|---|
| `Foreman.fbx` | the character itself | FBX Binary, **With Skin**, T-pose |
| `Idle.fbx` | an idle / standing animation | FBX Binary, **Without Skin**, 30 fps |
| `Walking.fbx` | a walking animation | FBX Binary, **Without Skin**, 30 fps, **In Place ticked** |
| `Hammering.fbx` (or `Digging.fbx`, `Working.fbx`) | a working animation | FBX Binary, **Without Skin**, 30 fps |

The file name becomes the animation's name in the game (`Walking.fbx` → `walking`).

Licence: Mixamo characters and animations are free for commercial use with an Adobe account
(check the terms shown at sign-up). These source files are only needed for re-rendering; the game uses the PNGs.
