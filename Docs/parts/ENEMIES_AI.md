# Enemies + AI (Serzhan)

## Files
| File | What it does |
|---|---|
| `Assets/Scripts/AI/UnitAI.cs` | The brain of enemies, bosses and shadows: states, attacks, boss skills, voice |
| `Assets/Scripts/AI/EnemyFX.cs` | Enemy-only effects: alert mark, weapon glint, charge orb, rock spikes, rage aura |
| `Assets/Scripts/Core/UnitDef.cs` | The data class. One asset per enemy in `Assets/Resources/Units` |
| `Assets/Scripts/Core/CharacterRig.cs` | Enemy animations: alert pose, look around, lunge, three deaths |
| `Assets/Scripts/Core/Spells.cs` | Fireball and meteor projectiles |
| `Assets/Scripts/Core/SoundBank.cs` | Keys `growl`, `enemy_hurt`, `charge_orb` (synthesized in code) |

## Who calls what
- `DungeonDirector` starts a wave or the boss and calls `UnitAI.Spawn(def, ...)`.
- `UnitAI.Update` picks the target with `Health.Nearest` 4 times a second, decides the state and runs it.
- Attacks call `Health.DealArea`, `Health.TakeDamage` or `Spells.Fireball / Meteor`.
- `Health.Damaged` → `UnitAI.OnDamaged` (flash, stagger, alert). `Health.Died` → `UnitAI.OnDied` (death animation, sound).

## State diagram
```mermaid
stateDiagram-v2
    [*] --> Patrol : spawn
    Patrol --> Chase : player inside aggroRange, damaged, or an ally called
    Chase --> Attack : distance <= attack distance
    Attack --> Chase : player moved away
    Attack --> Retreat : ranged and distance < retreatRange
    Retreat --> Attack : after retreatTime
    Patrol --> Dead : HP = 0
    Chase --> Dead : HP = 0
    Attack --> Dead : HP = 0
    Retreat --> Dead : HP = 0
    Dead --> [*]
```
- **Idle** is used when `patrolRadius = 0`, and by shadows: they follow the player instead.
- **Attack distance** is `attackRange` for melee units and 12 m for ranged units.
- Bosses and shadows do not wait to be noticed: they start alerted.

### Boss skills
Checked in this order before the normal states. The first one that is ready runs.

| Skill | Condition | Cooldown (normal / enraged) |
|---|---|---|
| Summon + rage | HP < 50%, once | — |
| Slam | distance < 6 m | 6.5 s / 4.5 s |
| Charge | 7–22 m | 9 s / 6 s |
| Blink | distance < 4 m | 7 s / 5 s |
| Meteor rain | distance < 26 m | 10 s / 7 s |
| Fireball volley | distance < 20 m | 7 s / 5 s |

## Enemy data (`Resources/Units`)
| Enemy | Dungeon | HP | Damage | Speed | Attack range | Cooldown | Aggro | Notes |
|---|---|---|---|---|---|---|---|---|
| Stone Ghoul | 1 | 60 | 9 | 3.8 | 1.6 | 1.3 | 14 | fast melee |
| Ruin Sentinel | 1 | 170 | 20 | 2.8 | 2.2 | 1.8 | 13 | slow, heavy |
| Gatekeeper Knight (boss) | 1 | 1100 | 32 | 3.2 | 3.0 | 1.6 | 40 | slam, charge, summon |
| Hall Imp | 2 | 45 | 8 | 5.2 | 1.4 | 1.0 | 15 | very fast, weak |
| Ember Caster | 2, 3 | 70 | 14 | 3.0 | 11 | 2.2 | 16 | ranged, retreats under 5 m |
| Chain Warden | 2 | 220 | 24 | 2.7 | 2.3 | 1.9 | 13 | tank |
| High Orc Shaman (boss) | 2 | 1500 | 30 | 3.3 | 13 | 1.5 | 45 | volley, meteor, blink, summon |
| Infernal Legionnaire | 3 | 95 | 14 | 3.6 | 1.9 | 1.3 | 14 | soldier |
| Flame Brute | 3 | 280 | 30 | 2.6 | 2.4 | 2.0 | 13 | big melee |
| Infernal Colossus (boss) | 3 | 3000 | 50 | 3.0 | 3.8 | 1.7 | 40 | slam, charge, summon |

`ThroneDemon.asset` also exists but no level uses it: the Orc Shaman replaced it.

### Behaviour numbers
| Field | Default | What happens if you change it |
|---|---|---|
| `aggroRange` | 13–16 | Bigger: enemies notice the player earlier |
| `patrolRadius` | 5 | 0: the enemy stands still |
| `patrolSpeed` | 0.45 | Share of `moveSpeed` while patrolling |
| `patrolPause` | 1.5 | Seconds of looking around at each point |
| `alertRadius` | 9 | Bigger: one hit wakes more of the group |
| `retreatRange` | 5 (Ember Caster) | 0: the caster never backs away |
| `retreatTime` | 1.2 | Longer: the caster is harder to catch |

`ShadowMonarchBuilder` creates an asset only if it does not exist, so edit the values in the asset itself.

## Effects and feedback
| What the player sees | When | Code |
|---|---|---|
| Red "!" and alert pose, growl | Enemy notices the player | `UnitAI.Alert` |
| Head turning left and right | Patrol pause | `CharacterRig.lookAround` |
| Weapon glint, lunge | Melee wind-up and hit | `EnemyFX.WindUp`, `CharacterRig.lunge` |
| Glowing orb in the hand, rising tone | Before a fireball | `EnemyFX.ChargeOrb` |
| Hurt sound, flash, stagger | Enemy takes damage | `UnitAI.OnDamaged` |
| Falls backward, forward or sideways | Regular enemy dies | `CharacterRig.PlayDeath(style)` |
| Rock spikes | Boss slam | `EnemyFX.GroundSpikes` |
| Red aura | Boss below 50% HP | `EnemyFX.RageAura` |

On a phone (`Perf.Mobile`) the spikes and aura use fewer objects.

## Screenshots
| | |
|---|---|
| ![Stone Ghoul](enemy_shots/StoneGhoul.jpg) Stone Ghoul | ![Ruin Sentinel](enemy_shots/RuinSentinel.jpg) Ruin Sentinel |
| ![Hall Imp](enemy_shots/HallImp.jpg) Hall Imp | ![Ember Caster](enemy_shots/EmberCaster.jpg) Ember Caster |
| ![Chain Warden](enemy_shots/ChainWarden.jpg) Chain Warden | ![Infernal Legionnaire](enemy_shots/InfernalLegionnaire.jpg) Infernal Legionnaire |
| ![Flame Brute](enemy_shots/FlameBrute.jpg) Flame Brute | ![Gatekeeper Knight](enemy_shots/GatekeeperKnight.jpg) Gatekeeper Knight |
| ![High Orc Shaman](enemy_shots/OrcShaman.jpg) High Orc Shaman | ![Infernal Colossus](enemy_shots/InfernalColossus.jpg) Infernal Colossus |
| ![Alert](enemy_shots/alert.jpg) Alert mark | ![Wind-up](enemy_shots/windup.jpg) Melee wind-up |
| ![Charge orb](enemy_shots/charge.jpg) Charging a fireball | ![Slam](enemy_shots/slam.jpg) Slam with rock spikes |
