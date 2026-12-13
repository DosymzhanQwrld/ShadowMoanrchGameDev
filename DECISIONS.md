# DECISIONS.md — AI tools: what we asked, what went wrong, what we changed

The exam allows any AI tool. The condition is that we understand the result.

Each member writes **their own** lines in their own section, in their own words. For each line give:
- what you asked;
- what the agent got wrong;
- how you noticed;
- what you changed.

Do not write lines for somebody else.

Tools used by the team: Claude Code (Opus) with the Unity MCP bridge, and ChatGPT for questions.

---

## Dosymzhan — Player + controls, Levels + balance, Saves + settings, Ads + performance

| Date | What I asked | What the AI got wrong | How I noticed | What I changed |
|---|---|---|---|---|
| 12.12 | Add touch controls and fireball input to `PlayerController`, `HUD`, `ThirdPersonCamera` | The agent used a `perl` one-liner with `\|\|` inside an `s\|..\|..\|` regex. It inserted code at **line 1** of three files → compile errors CS1525 / CS1529 | Unity console was red after the edit | `git checkout --` of the three files, then redid the edit with another delimiter. Lesson: check `git diff` after every automated edit |
| 13.12 | Make the game fast on phones | The first version created a `new GameObject` + `Destroy` for every hit effect, about 100 KB of garbage per frame in a big fight | Profiler → GC Alloc column during a fight | `Pool.cs` (`ComponentPool`, `DelayedReleases`) and pooling in `FX`. GC went **102 → 54 KB/frame** ([Docs/PERFORMANCE.md](Docs/PERFORMANCE.md)) |
| 13.12 | Take the Profiler "before/after" screenshots | The stress frames were gone when the screenshot was taken: the Profiler keeps only the last ~2000 frames, and opening the window started recording again | The selected frame showed 5 ms and no FX | `PerfStress` now **pauses the Profiler itself** at the end of the test, so the frames stay |
| 13.12 | Buttons were not visible on my iPhone through **Unity Remote 5** | `TouchControls` turned on mouse `TouchSimulation` in the editor. The simulated touchscreen became `Touchscreen.current` and **hid the phone's real touches**. The "auto" mode also only checked `Touchscreen.current` | Tested with the iPhone: no buttons, no touch input | Detect `EditorApplication.isRemoteConnected`. Never simulate while a real or remote touchscreen exists. Read the real touchscreen first. More opaque buttons |
| 13.12 | The buttons were still missing on the iPhone after that fix | The project used **Input System only**, but Unity Remote 5 sends phone touches only to the old `Input` class, so no touch ever reached the game. The agent's bridge sat inside `#if ENABLE_LEGACY_INPUT_MANAGER`, so it was never even compiled | Still no buttons on the phone; a bridge from my older 2D project worked because that project had both input systems on | Active Input Handling = **Both**. Wrote `RemoteTouchBridge` based on my 2D project: it copies `Input.touches` into a virtual Input System touchscreen. Buttons also stay visible while Remote is connected, and the WASD hint is hidden on touch |
| 13.12 | Make the text on the phone sharp (it was blurry) | The agent switched Unity Remote to **PNG** compression. PNG-encoding every frame dropped the game to **5–10 FPS** | FPS counter on the phone | JPEG compression with **Normal** resolution (`Editor/UnityRemoteSetup.cs`). Sharper than the default half resolution and fast again |
| 13.12 | The buttons were visible but did not react | Input System devices survive a script reload, but the bridge's static reference did not, so every Play added another `RemoteTouch1, 2…`. `TouchControls` read only the **first** touchscreen, which was a dead one. Also, at low FPS a tap's start and end came in one frame and were missed | Inspected `InputSystem.devices` during Play: three RemoteTouch devices | The bridge removes old devices at start. `TouchControls` reads every touchscreen and counts a one-frame tap as one press. Tested by sending fake touches: one tap = exactly one press |
| 13.12 | Menu buttons lit up when I tapped them, but nothing opened | When Unity Remote lost a finger without an "ended" event, the bridge closed it as **Canceled at (0,0)**. uGUI never sends `onClick` for a cancelled touch | Reproduced it with fake touches: release → Settings opened; cancel → button pressed, nothing opened | The bridge always ends a touch as **Ended at the finger's last position** (lost finger, cancel, or zero position) |
| 13.12 | At the start of a level the player walked forward by himself | Unity Remote always reports finger 0, so every touch got id 1. Copies of touch 1 stayed in the touchscreen in the "Began" phase forever, and `TouchControls` read them as a finger holding the joystick | Looked at the touchscreen while I was playing: two stuck touches with id 1 at different positions | Every new touch gets a **new id**, the device is reset when no finger is down but a touch is still active, and each touch id is counted once. Tested: stuck touches cleared, `Move` stayed 0 |
| 13.12 | Commit the changed materials and settings | Unity had silently removed the `_EMISSION` keyword from 8 materials (runes, gate void). Committing them would turn off the glow on the phone | Read `git diff` before committing: `m_ValidKeywords: [ _EMISSION ]` → `[]` | Did **not** commit the materials (restored them). Committed only the URP prefilter settings |
| 13.12 | The dungeons are too dark on the phone | The first lighting was tuned on a PC monitor; on a phone screen it was almost black | Looked at it through Unity Remote | Ambient ×1.45, sun ×1.3, fog ×0.8, post exposure 0.15 → 0.45, softer vignette (`ShadowMonarchBuilder` constants) |
| 13.12 | Saves must not crash on a broken file | Before this, `Loc` cast `SM_Lang` straight to the enum. A broken value (e.g. 7) would give an index outside the 3 languages | Code review of every `PlayerPrefs.Get…` call | `SaveSystem.Validate()` clamps every key before the first scene. Tested with lang 7, volume NaN, unlocked 99 → 4 values repaired |
| 13.12 | Store screenshots | The old screenshots were 981×419 (aspect 2.3:1), but Google Play allows at most 2:1. The first new capture was also narrow and without UI, because the Game view was minimized | Checked the image sizes against the Play Console rules | Set the Game view to a fixed 1920×1080 and captured with `ScreenCapture` (UI included) |
| 13.12 | Rewarded revive | — (design decision) | — | The reward is given **only** in the `ad.Show(reward => …)` callback. "Ad closed" only ends the wait. Closing early must not revive, as AdMob policy requires |

---

## Serzhan — Enemies + AI

| Date | What I asked | What the AI got wrong | How it was noticed | What was changed |
|---|---|---|---|---|
| 13.12 | Add a patrol state around the spawn point | The first version used a variable `pos` that does not exist in `UnitAI.Setup` → compile error CS0103 | Unity compile check failed | Use `transform.position` as the patrol home |
| 13.12 | Let patrolling enemies look around | The agent used `GetInstanceID()`, which is an error in Unity 6.6 (CS0619) | Unity compile check failed | `GetHashCode()` for the phase of the head turn |
| 13.12 | An alerted enemy should wake its group | The ally was woken but stayed on patrol: its sight was still limited to 40 m | Play-mode test log showed `g1=Chase ally=Patrol` | Alerted units see 60 m |
| 13.12 | Add an alert mark and slam effects | The "!" was too thin and the rock spikes too bright | Screenshots from the game | Bigger mark, darker spikes (`EnemyFX`) |

---

## Rasul — Sound + UI + languages
> Rasul: write your own lines here, in your own branch, merged through a PR. For example: wrong or too long Kazakh translations, text that overflows a button (the boss names in the shadow slots overlap), volume that was not saved, music that does not change between dungeons.

| Date | What I asked | What the AI got wrong | How I noticed | What I changed |
|---|---|---|---|---|
| | | | | |
