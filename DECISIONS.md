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
| 13.12 | Commit the changed materials and settings | Unity had silently removed the `_EMISSION` keyword from 8 materials (runes, gate void). Committing them would turn off the glow on the phone | Read `git diff` before committing: `m_ValidKeywords: [ _EMISSION ]` → `[]` | Did **not** commit the materials (restored them). Committed only the URP prefilter settings |
| 13.12 | The dungeons are too dark on the phone | The first lighting was tuned on a PC monitor; on a phone screen it was almost black | Looked at it through Unity Remote | Ambient ×1.45, sun ×1.3, fog ×0.8, post exposure 0.15 → 0.45, softer vignette (`ShadowMonarchBuilder` constants) |
| 13.12 | Saves must not crash on a broken file | Before this, `Loc` cast `SM_Lang` straight to the enum. A broken value (e.g. 7) would give an index outside the 3 languages | Code review of every `PlayerPrefs.Get…` call | `SaveSystem.Validate()` clamps every key before the first scene. Tested with lang 7, volume NaN, unlocked 99 → 4 values repaired |
| 13.12 | Store screenshots | The old screenshots were 981×419 (aspect 2.3:1), but Google Play allows at most 2:1. The first new capture was also narrow and without UI, because the Game view was minimized | Checked the image sizes against the Play Console rules | Set the Game view to a fixed 1920×1080 and captured with `ScreenCapture` (UI included) |
| 13.12 | Rewarded revive | — (design decision) | — | The reward is given **only** in the `ad.Show(reward => …)` callback. "Ad closed" only ends the wait. Closing early must not revive, as AdMob policy requires |

---

## Serzhan — Enemies + AI
> Serzhan: write your own lines here, in your own branch, merged through a PR. Example questions to answer: what did you ask the AI for `UnitAI` states (idle / chase / attack / dead)? Did it get the attack range or the NavMesh avoidance wrong? How did you notice it in the game? What did you change?

| Date | What I asked | What the AI got wrong | How I noticed | What I changed |
|---|---|---|---|---|
| | | | | |

---

## Rasul — Sound + UI + languages
> Rasul: write your own lines here, in your own branch, merged through a PR. For example: wrong or too long Kazakh translations, text that overflows a button (the boss names in the shadow slots overlap), volume that was not saved, music that does not change between dungeons.

| Date | What I asked | What the AI got wrong | How I noticed | What I changed |
|---|---|---|---|---|
| | | | | |
