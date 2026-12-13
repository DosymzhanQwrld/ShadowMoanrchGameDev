# Part: Saves + settings (Dosymzhan)

## What is saved
All data is kept in **PlayerPrefs**. Every key is listed in `Core/SaveSystem.cs`.

| Key | Type | Meaning | Written by |
|---|---|---|---|
| `SM_Unlocked` | int 0..2 | last unlocked dungeon | `DungeonDirector.Start` |
| `SM_Fireball` | int 0/1 | fireball skill unlocked | `PlayerController.UnlockFireball` (boss 1) |
| `SM_Shadows` | string `"GatekeeperKnight,OrcShaman"` | shadow army (max 3) | `ShadowArmy.Add` after ARISE |
| `SM_Best0..2` | float seconds | **record**: best clear time per dungeon | `SaveSystem.RecordClear` on boss kill |
| `SM_Clears0..2` | int | how many times each dungeon was cleared | `SaveSystem.RecordClear` |
| `SM_Lang` | int 0..2 | language RU / EN / KK | `Loc.Current` |
| `SM_Volume` | float 0..1 | master volume | settings slider |
| `SM_Sens` | float 0.2..3 | camera sensitivity | settings slider |
| `SM_Touch` | int 0..2 | touch controls auto / on / off | settings |
| `SM_ShowFPS` | int 0/1 | FPS counter | settings |
| `SM_Pool` | int 0/1 | effect pooling (Profiler demo) | settings |

## Where is the save file on the phone?
On Android, Unity PlayerPrefs is a private XML file in the app's own folder:

```
/data/data/com.dosymzhan.shadowmonarch/shared_prefs/com.dosymzhan.shadowmonarch.v2.playerprefs.xml
```

Other apps cannot read it. It is deleted when the game is uninstalled or when you use "Clear data" in Android settings.

To look at it on a test phone (debuggable build + USB debugging):
```
adb shell run-as com.dosymzhan.shadowmonarch cat shared_prefs/com.dosymzhan.shadowmonarch.v2.playerprefs.xml
```

In the Windows editor, the same keys are stored in the registry: `HKCU\Software\Unity\UnityEditor\Dosymzhan\Shadow Monarch` (a Windows build uses `HKCU\Software\Dosymzhan\Shadow Monarch`).

## What if it is missing or broken?
- **Missing file / first launch:**
  - every `GetInt`, `GetFloat` and `GetString` call has a default (volume 0.8, language = system language, dungeon 0);
  - the "Continue" button is disabled when `SM_Unlocked` does not exist.
- **Broken values:** `SaveSystem.Validate()` runs **before the first scene loads** (`[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`). It clamps every key to its allowed range:
  - language 7 → 2;
  - unlocked 99 → 2;
  - volume NaN → 0.8;
  - junk characters are removed from the shadow list.

  It writes a warning `"[SaveSystem] repaired N broken save value(s)"`. Unknown unit names in `SM_Shadows` are simply skipped by `ShadowArmy.Load`.
- **Broken XML file:** Android's `SharedPreferences` cannot parse it, logs an error and starts with an empty set. The game then behaves like a first launch, with no crash.

Tested in the editor by writing broken values and calling `Validate()`:
```
before: SM_Lang=7, SM_Volume=NaN, SM_Unlocked=99, SM_Shadows="...,<bad>!!"
result: repaired=4 | lang=2 vol=0.8 unlocked=2 shadows=GatekeeperKnight,InfernalColossus,OrcShaman,bad
```

## Records
- When a boss dies, `DungeonDirector` calls `SaveSystem.RecordClear(dungeonIndex, time since entering)`.
  - A new best time shows the toast **«Новый рекорд: 3:20!»**.
  - The dungeon select window shows «рекорд 3:20» next to each cleared dungeon.
- "New game" resets progress (unlocked dungeon, fireball, shadows). It does **not** reset records or settings.

## Settings flow
`MainMenu.BuildUI` → sliders and buttons → `PlayerPrefs.Set…` → the value is applied immediately:

| Setting | Applied by |
|---|---|
| volume | `AudioListener.volume` |
| language | `Loc.Changed` event rebuilds the UI |
| touch mode | `TouchControls.Mode` |
| FPS | `FPSCounter.Enabled` |

`SoundBank` restores the volume at start. `Loc.Current` restores the language.

## Proof clip for the video
1. Play D1 and kill the boss → see the "New record" toast.
2. **Quit the app completely** (swipe it away), launch it again.
3. Main menu → "Continue" is active → Dungeons shows the record. Settings still have the chosen language and volume.
