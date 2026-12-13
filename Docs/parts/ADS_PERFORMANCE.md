# Part: Ads + performance (Dosymzhan)

## Rewarded ad: revive with full HP
Package: **Google Mobile Ads Unity plugin 11.7.0**, installed from the OpenUPM scoped registry in `Packages/manifest.json`. AdMob is used **only with Google's official test IDs**:

| | Android | iOS |
|---|---|---|
| App ID | `ca-app-pub-3940256099942544~3347511713` | `ca-app-pub-3940256099942544~1458002511` |
| Rewarded unit | `ca-app-pub-3940256099942544/5224354917` | `ca-app-pub-3940256099942544/1712485313` |

No real ad unit IDs are in the repository.

### Flow
```
Health hits 0 → HUD shows the defeat panel → [Revive (ad)]
   HUD.OnReviveClicked
     └─ AdService.I.ShowRewarded(onReward, onFail)
          ├─ waits up to 6 s for a loaded RewardedAd (it is preloaded at start: Warmup/Load)
          ├─ ad.Show(reward => earned = true)          ← ONLY the reward callback sets "earned"
          ├─ waits for OnAdFullScreenContentClosed / Failed
          └─ earned ? onReward() : onFail()
onReward → Health.Revive(3 s invulnerability), full HP, unpause, banner "Revived"
onFail   → text "Ad not available", the player can retry or go to the menu
```
- One revive per dungeon (`reviveUsed`).
- In the editor and on PC there is no AdMob SDK. `AdService` shows a **simulated 5-second ad** with the same callbacks, so the flow can be tested anywhere. Real AdMob code is compiled only with `#if GOOGLE_MOBILE_ADS && !UNITY_EDITOR`.

### Why the reward is given only in the reward callback
Closing the ad (`OnAdFullScreenContentClosed`) does **not** mean the player watched it: they can close it after 2 seconds. Google calls the reward callback `ad.Show(reward => …)` only when the video was watched to the end.

If we revived in the "closed" event, the player would get the reward for free. AdMob policy also forbids rewarding without a completed view. So "closed" only ends the waiting loop, and the decision comes from the `earned` flag that only the reward callback can set.

## Performance
- **Target:** 60 FPS on phones, at least 30. `Perf.cs` sets `targetFrameRate = 60`, `vSync = 0` and quality level "Mobile".
  - Android caps games at 30 FPS by default.
- **Mobile URP asset:**
  - render scale 0.75;
  - shadow distance 28;
  - 2 additional lights;
  - no anisotropic filtering.
- **Effect budget on mobile:**
  - max 3 FX point lights (`Perf.MaxFxLights`);
  - 60 % of the particles (`Perf.Particles`);
  - no point lights on fireballs.
- **Object pooling** (`Core/Pool.cs` + `FX.cs`) for particle bursts, flash lights and decals.
  - **Profiler before/after:** GC alloc **102 KB → 54 KB per frame** in the stress test.
  - Details and screenshots: [`../PERFORMANCE.md`](../PERFORMANCE.md), [`../profiler_before_pooling.jpg`](../profiler_before_pooling.jpg), [`../profiler_after_pooling.jpg`](../profiler_after_pooling.jpg).
- **FPS counter** in the top-right corner. Turn it on or off in Settings. Green ≥ 50, yellow ≥ 30, red below 30.

## Proof for the video
- Clip: lose → press Revive → the test ad plays (it has the "Test Ad" label) → close it after the reward → the hero revives with full HP.
- Clip: close the ad early → no revive, "Ad not available" message.
- Profiler screenshots before and after pooling, plus the FPS counter on the phone (30+).
