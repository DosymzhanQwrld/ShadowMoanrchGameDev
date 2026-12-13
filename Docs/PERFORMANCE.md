# Performance: object pooling, Profiler before / after

## The problem
Every hit in combat created new GameObjects and destroyed them a second later:

- `FX.HitSpark` makes 2 particle systems.
- `FX.Death` and `FX.Shockwave` make 2–3 more, plus a point light and a ground decal.
- In a big fight with 10+ enemies and the shadow army, that is hundreds of `new GameObject` + `Destroy` calls every second.

The result was garbage for the GC and frame spikes on the phone.

## The fix
- **`Assets/Scripts/Core/Pool.cs`** has two classes:
  - `ComponentPool<T>` is a stack of disabled objects. `Get()` re-enables one; `Release()` disables it and pushes it back.
  - `DelayedReleases<T>` returns objects to the pool after N seconds. It needs no coroutines and allocates nothing.
- **`FX.cs`** uses three pools:
  - particle bursts in `Burst`, `HitSpark`, `Death`, `ShadowPuff` and `Shockwave`;
  - point lights in `Flash`;
  - ground decals in `Decal` and `Telegraph`.
- **`em.SetBursts(new[]{...})`** used to allocate an array on every call. It now uses one cached array, `burstBuf`.
- **`Perf.Pooling`** is a switch: Settings → «Пул: ВКЛ/ВЫКЛ» (PlayerPrefs `SM_Pool`). It is on by default. It exists only so the "before" capture can be repeated.

## How it was measured
`Assets/Scripts/Core/PerfStress.cs` is added in Play Mode to Dungeon 1. For 400 frames it creates:

- 6 hit sparks per frame,
- a light flash every 4 frames,
- a shockwave every 10 frames.

It reads the `GC Allocated In Frame` and `Main Thread` counters through `ProfilerRecorder` and prints the average to the Console. It then pauses the Profiler so the frames stay in the window.

Settings: Editor, Android build target (`Perf.Mobile` = true), Dungeon 1.

| | Pooling OFF (before) | Pooling ON (after) |
|---|---|---|
| GC alloc, average per frame | **~102 KB** (4 runs: 101.8 / 103.4 / 104.2 / 102.3) | **54.4 KB** (−47 %) |
| GC allocations in sample frame 201 | 196 allocations, 7.9 KB | 81 allocations, 2.2 KB |
| CPU active time, frame 201 | 18.65 ms | 15.25 ms |
| Objects re-used from the pool | 0 | 3978 (1111 created once) |

Screenshots:
- before: [`profiler_before_pooling.jpg`](profiler_before_pooling.jpg)
- after: [`profiler_after_pooling.jpg`](profiler_after_pooling.jpg)
- the earlier normal-gameplay capture: [`profiler.png`](profiler.png) (median frame 6.9 ms)

The average CPU time in the editor stays about the same (12–13 ms), because the editor itself (EditorLoop, Profiler) takes most of the frame. The real gain is the allocations: less garbage means fewer GC pauses on the phone.

## Other mobile settings (`Perf.cs`, `Mobile_RPAsset`)
- 60 FPS target, vSync off, the screen never sleeps.
- Quality level "Mobile":
  - URP render scale 0.75,
  - shadow distance 28,
  - 2 additional lights.
- At most 3 FX point lights on mobile (`Perf.MaxFxLights`).
- 60 % of the particle count on mobile (`Perf.Particles`).
- The FPS counter is in the top-right corner. Turn it on or off in Settings.

## What is still allocating
- `PerfStress.Update` (the test itself).
- `HUD.Update`: text updates.
- One coroutine per decal or flash.

These could be moved to an update list like `DelayedReleases` if needed.
