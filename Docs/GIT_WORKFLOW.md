# Git workflow: branches and pull requests

The exam asks for "branches and pull requests — no Git, no project". It also asks every member to show **their own commits through PRs**.

## Rules
1. `main` must always open and play. **Never commit to `main` directly.**
2. One branch per piece of work: `feature/<area>-<what>`, `fix/…`, `docs/…`.
3. Small commits with clear messages: `ai: chase state uses NavMesh path`, not `update`.
4. Push the branch → open a **Pull Request** on GitHub → a teammate looks at it → **Merge**.
5. Before you start new work: `git checkout main` → `git pull`.

## Commands
```powershell
git checkout main
git pull
git checkout -b feature/enemies-state-diagram
# ... work in Unity, save ...
git add Assets/Scripts/AI/UnitAI.cs Docs/parts/ENEMIES_AI.md
git commit -m "ai: document UnitAI states and add state diagram"
git push -u origin feature/enemies-state-diagram
```
Then open the link that git prints (`https://github.com/DosymzhanQwrld/ShadowMoanrchGameDev/pull/new/...`) → **Create pull request** → after review → **Merge pull request**.

In **GitHub Desktop** this is: Current branch → New branch → commit → Publish branch → Create Pull Request.

## Branches already made by Dosymzhan
| Branch | What it contains |
|---|---|
| `feature/remote-touch-buttons` | Touch buttons visible on the iPhone through Unity Remote 5 |
| `chore/mobile-render-settings` | URP mobile shader prefilter settings after the Android build |
| `perf/object-pooling` | Object pool for FX, pooling toggle, PerfStress, Profiler before/after |
| `release/store-page` | App icon, store screenshots, store page, privacy policy, keystore in .gitignore |
| `feature/save-system` | SaveSystem (repairs broken saves), records per dungeon |
| `docs/readme-decisions` | README, DECISIONS.md, part proofs, this file |

Merge order (each one is a separate PR to `main`):
1. `chore/mobile-render-settings`
2. `feature/remote-touch-buttons`
3. `perf/object-pooling`
4. `feature/save-system`
5. `release/store-page`
6. `docs/readme-decisions`

If GitHub reports a conflict in `MainMenu.cs` or `Loc.cs`, keep **both** sides: they add different lines.

## What Serzhan must do (Enemies + AI)
Your branches, each with a few commits and a PR:

1. **`feature/enemies-ai-docs`**
   - `Docs/parts/ENEMIES_AI.md` with a **state diagram** of `UnitAI`: Idle → Chase → Attack → (Cast / Slam / Charge / Summon / Volley / Meteor / Blink for bosses) → Dead.
   - Show which `UnitDef` fields each state uses: `aggroRange`, `attackRange`, `attackCooldown`, `moveSpeed`.
2. **`feature/enemies-ai-tuning`**: one real improvement that you make and can explain yourself.
   - Right now `UnitAI` has **no explicit state enum**. The states are implicit: `target == null` means idle, `busy` means attacking, a coroutine per skill.
   - A good task for you: make an `enum State { Idle, Patrol, Chase, Attack, Dead }` and switch on it in `Update`.
   - Other options:
     - a **patrol** state for enemies before they see the player (the exam lists patrol / chase / attack);
     - or better ranged-enemy spacing (casters back away when the player is close).
3. **`docs/decisions-serzhan`**: your lines in `DECISIONS.md` (section "Serzhan").
4. **Proof:** a clip of each enemy type.

Be ready for: "Open `UnitAI.cs` — what calls it, and what does it change?" and "What happens if I change `attackRange` in the asset?"

## What Rasul must do (Sound + UI + languages)
1. **`fix/ui-shadow-slot-text`**: the boss names in the shadow slots (bottom of the HUD) overflow and overlap. Make the font smaller or wrap the text in `HUD.cs`.
2. **`feature/ui-languages-check`**: go through every screen in **kz, ru, en** and fix wrong or too-long translations in `Loc.cs`. Take screenshots of the game in all three languages for your proof.
3. **`feature/sound-settings`**: for example a separate music / SFX volume (both saved), or a check that the volume survives a restart.
4. **`docs/decisions-rasul`**: your lines in `DECISIONS.md` (section "Rasul").
5. **Proof:** the game in all three languages, plus the settings → restart → the volume is still there.

Be ready for: "How does `Loc.T()` find the text?" and "Where is the volume saved?"
