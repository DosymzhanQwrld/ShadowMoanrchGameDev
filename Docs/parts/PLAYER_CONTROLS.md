# Part: Player + controls (Dosymzhan)

## Scripts
| Script | What it does | Who calls it |
|---|---|---|
| `Core/PlayerController.cs` | Movement (CharacterController), sprint, dash with i-frames, 3-hit combo, shadow burst (Q), flurry (I), fireball (F, unlocked after boss 1), ARISE (E), summon shadows (1–3 / R), regen | Unity `Update`. Reads input from keyboard, mouse, gamepad **and** `TouchControls` |
| `UI/TouchControls.cs` | Phone controls: floating joystick (left 45 % of the screen), swipe to look (right side), skill buttons with radial cooldown rings, pause | Created by `HUD.Start → TouchControls.Create`. Static `Move`, `Look`, `Pressed(Btn)` are read by PlayerController and ThirdPersonCamera |
| `Core/ThirdPersonCamera.cs` | Orbit camera: mouse / right stick / touch swipe; collision with walls; screen shake from `FX.Trauma` | `LateUpdate`, follows the `target` (Player) |
| `Core/CharacterRig.cs` | Procedural model and animation (walk cycle, attack poses, hit, death, revive) | `PlayerController` / `UnitAI` call `PlayAttack`, `PlayHit`, … |
| `Core/Health.cs` | HP, damage, death, `Revive()` event | Everyone who deals damage (`Health.DealArea`, `TakeDamage`) |

## Input map
| Action | Keyboard / mouse | Gamepad | Touch |
|---|---|---|---|
| Move | WASD | left stick | floating joystick |
| Look | mouse | right stick | swipe on the right half |
| Attack (combo ×3) | LMB | X / □ | **УДАР / HIT** |
| Shadow burst | Q / RMB | Y / △ | Q |
| Flurry | I | RB | I |
| Dash | Space | B / ○ | **Рывок / Dash** |
| Fireball | F | LB | F (shown only after boss 1) |
| ARISE | E | A / ✕ | ARISE (shown only when possible) |
| Summon shadows | 1–3 / R | — | R (shown only if you have shadows) |
| Pause | Esc | — | II |

Touch mode is set in Settings → «Сенсорное управление»:
- **АВТО** (default): on for phones, for Unity Remote 5, and for any device with a touchscreen.
- **ВКЛ**: always on; in the editor the mouse simulates touches.
- **ВЫКЛ**: always off.

## Game feel decisions
- **Floating joystick.** It appears where the thumb lands, so it works on any phone size.
- **Hit-stop** (0.05 s time-scale on a hit) plus a small camera shake on every hit, and slow-mo on a boss kill. This is `FX.HitStop`, `FX.Shake` and `FX.SlowMo`.
- **Dash gives 0.3 s of invulnerability (i-frames)**, so the player can always escape a boss attack.
- **Cooldown rings on the buttons.** On the phone there is no keyboard to remember, so the ring shows when a skill is ready.

## Unity Remote 5 (iPhone over cable)
1. Install Unity Remote 5 from the App Store and connect the iPhone by USB. Windows needs iTunes / Apple Devices.
2. In Unity: Edit → Project Settings → Editor → **Unity Remote → Device = Any iOS Device**.
3. Press Play. The Game view is streamed to the phone, and touches come back as a `Touchscreen` device.
4. `TouchControls` sees `EditorApplication.isRemoteConnected` and turns the buttons on automatically. The mouse simulation is switched off, so it no longer steals the phone's touches. This was fixed in branch `feature/remote-touch-buttons`.

## Proof for the video
- Short clip on the phone: joystick move, swipe camera, combo, dash, burst, fireball.
- Open `PlayerController.cs` and `TouchControls.cs`. Show `TouchControls.Pressed(Btn.Attack)` → `PlayerController.Update` → `Attack()`.
