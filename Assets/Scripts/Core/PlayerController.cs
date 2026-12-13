using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// Игрок: движение, бег, рывок, комбо из 3 ударов, «Взрыв тени», призыв теней, Arise.
[RequireComponent(typeof(CharacterController), typeof(Health), typeof(CharacterRig))]
public class PlayerController : MonoBehaviour
{
    public static PlayerController Instance { get; private set; }

    public UnitDef def;
    public float walkSpeed = 5.5f, sprintSpeed = 8.5f;
    public float dashDistance = 6f, dashCooldown = 0.8f;
    public float[] comboDamage = { 24f, 28f, 50f };
    public float burstDamage = 75f, burstRadius = 6.5f, burstCooldown = 7f;
    public float[] flurryDamage = { 18f, 18f, 20f, 40f };
    public float flurryCooldown = 5f;
    public float fireballDamage = 55f, fireballSplash = 2.6f, fireballCooldown = 2.5f;
    static readonly Color FireColor = new(1f, 0.45f, 0.12f);
    public float regenPerSecond = 6f;

    public CharacterController Controller { get; private set; }
    public Health Health { get; private set; }
    public CharacterRig Rig { get; private set; }
    public bool InputLocked { get; set; }
    public int Kills { get; set; }
    public float DashReady01 => Mathf.Clamp01(1f - (nextDash - Time.time) / dashCooldown);
    public float BurstReady01 => Mathf.Clamp01(1f - (nextBurst - Time.time) / burstCooldown);
    public float FlurryReady01 => Mathf.Clamp01(1f - (nextFlurry - Time.time) / flurryCooldown);
    public float FireballReady01 => FireballUnlocked ? Mathf.Clamp01(1f - (nextFireball - Time.time) / fireballCooldown) : 0f;

    /// Огненный шар открывается после победы над боссом первого подземелья (сохраняется в PlayerPrefs).
    static int fireballCache = -1;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() => fireballCache = -1;
    public static bool FireballUnlocked { get { if (fireballCache < 0) fireballCache = PlayerPrefs.GetInt("SM_Fireball", 0); return fireballCache == 1; } }
    public static void ResetFireball() { fireballCache = 0; PlayerPrefs.DeleteKey("SM_Fireball"); }
    public static void UnlockFireball() { fireballCache = 1; PlayerPrefs.SetInt("SM_Fireball", 1); PlayerPrefs.Save(); }

    float vy, nextDash, nextBurst, nextFlurry, nextFireball, nextAttack, comboResetAt, dashUntil, lastHurt, safeTimer;
    int combo;
    bool attacking, buffered;
    Vector3 dashDir, lastSafePos;
    static readonly Color Purple = new(0.55f, 0.3f, 1f);

    void Awake()
    {
        Instance = this;
        Controller = GetComponent<CharacterController>();
        Health = GetComponent<Health>();
        Rig = GetComponent<CharacterRig>();
        if (!def) def = Resources.Load<UnitDef>("Units/Player");
        Health.Init(def ? def.maxHealth : 300f, Team.Player);
        Health.height = 1.8f; Health.radius = 0.4f;
        if (def) Rig.Build(def, false);
        Health.Damaged += OnDamaged;
        Health.Died += OnDied;
        Health.Revived += OnRevived;
        lastSafePos = transform.position;
        Health.AnyDied += OnAnyDied;
    }

    void OnDestroy() { Health.AnyDied -= OnAnyDied; }

    void OnAnyDied(Health h) { if (h.team == Team.Enemy) Kills++; }

    void Update()
    {
        if (Health.IsDead) { Rig.speed = 0f; return; }
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        var pad = Gamepad.current;
        bool canInput = !InputLocked && !FX.Paused;

        // --- ввод движения ---
        Vector2 mv = Vector2.zero;
        if (canInput && kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) mv.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) mv.y -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) mv.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) mv.x -= 1f;
        }
        if (canInput && pad != null) mv += pad.leftStick.ReadValue();
        if (canInput) mv += TouchControls.Move;

        float yaw = ThirdPersonCamera.Instance ? ThirdPersonCamera.Instance.Yaw : 0f;
        Quaternion camYaw = Quaternion.Euler(0f, yaw, 0f);
        Vector3 wish = camYaw * new Vector3(mv.x, 0f, mv.y);
        if (wish.sqrMagnitude > 1f) wish.Normalize();

        bool sprint = canInput && ((kb != null && kb.leftShiftKey.isPressed) || (pad != null && pad.leftStickButton.isPressed));
        float spd = sprint ? sprintSpeed : walkSpeed;
        if (attacking) spd *= 0.25f;
        Vector3 move = wish * spd;

        if (canInput)
        {
            bool dash = (kb != null && kb.spaceKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Dash);
            bool attack = (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked) || (pad != null && pad.buttonWest.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Attack);
            bool burst = (kb != null && kb.qKey.wasPressedThisFrame) || (mouse != null && mouse.rightButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked) || (pad != null && pad.buttonNorth.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Burst);
            if (dash && Time.time >= nextDash) StartDash(wish.sqrMagnitude > 0.01f ? wish.normalized : transform.forward);
            bool flurry = (kb != null && kb.iKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Flurry);
            if (attack) TryAttack();
            if (burst) TryBurst();
            if (flurry) TryFlurry();
            bool fire = (kb != null && kb.fKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Fireball);
            if (fire) TryFireball();
            if (TouchControls.Pressed(TouchControls.Btn.Summon)) ShadowArmy.SummonAll();
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) ShadowArmy.Summon(0);
                if (kb.digit2Key.wasPressedThisFrame) ShadowArmy.Summon(1);
                if (kb.digit3Key.wasPressedThisFrame) ShadowArmy.Summon(2);
                if (kb.rKey.wasPressedThisFrame) ShadowArmy.SummonAll();
            }
            if (((kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Arise)) && DungeonDirector.Instance)
                DungeonDirector.Instance.TryArise();
        }

        if (Time.time < dashUntil) move = dashDir * (dashDistance / 0.22f);

        // --- поворот ---
        Vector3 face = Time.time < dashUntil ? dashDir : (!attacking ? wish : Vector3.zero);
        if (face.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), Time.deltaTime * 14f);

        // --- гравитация и перемещение ---
        if (Controller.isGrounded && vy < 0f) vy = -2f;
        vy -= 25f * Time.deltaTime;
        Controller.Move((move + Vector3.up * vy) * Time.deltaTime);
        // границы подземелья: держим игрока на дороге/арене (вокруг — только декорации)
        if (DungeonDirector.Instance)
        {
            Vector3 fix = DungeonDirector.Instance.Constrain(transform.position) - transform.position;
            fix.y = 0f;
            if (fix.sqrMagnitude > 0.000001f) Controller.Move(fix);
        }
        Vector3 v = Controller.velocity; v.y = 0f;
        Rig.speed = v.magnitude;

        // --- страховка от падения ---
        if (Controller.isGrounded && (safeTimer += Time.deltaTime) > 0.5f) { safeTimer = 0f; lastSafePos = transform.position; }
        if (transform.position.y < -25f) { Teleport(lastSafePos + Vector3.up); Health.TakeDamage(Health.max * 0.1f, transform.position); }

        // --- регенерация вне боя ---
        if (Time.time - lastHurt > 5f) Health.Heal(regenPerSecond * Time.deltaTime);
    }

    public void Teleport(Vector3 pos)
    {
        Controller.enabled = false;
        transform.position = pos;
        Controller.enabled = true;
        vy = 0f;
    }

    void StartDash(Vector3 dir)
    {
        nextDash = Time.time + dashCooldown;
        dashUntil = Time.time + 0.22f;
        dashDir = dir; dashDir.y = 0f;
        Health.invulnerableUntil = Time.time + 0.3f;
        FX.ShadowPuff(transform.position);
        SoundBank.Play("dash", 0.7f);
    }

    void TryAttack()
    {
        if (attacking || Time.time < nextAttack) { buffered = true; return; }
        if (Time.time > comboResetAt) combo = 0;
        StartCoroutine(AttackRoutine(combo));
        combo = (combo + 1) % 3;
    }

    IEnumerator AttackRoutine(int idx)
    {
        attacking = true;
        bool heavy = idx == 2;
        float dur = heavy ? 0.55f : 0.36f;
        nextAttack = Time.time + dur * 0.8f;
        comboResetAt = Time.time + dur + 0.6f;

        var t = Health.Nearest(transform.position, Team.Player, 5f);
        if (t)
        {
            Vector3 d = t.transform.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
        }
        Rig.PlayAttack(idx, dur);
        SoundBank.Play("swing", 0.6f, 1f + idx * 0.1f);

        yield return new WaitForSeconds(dur * 0.42f);
        Controller.Move(transform.forward * (heavy ? 0.8f : 0.4f));
        int hits = Health.DealArea(transform.position, transform.forward, heavy ? 3.4f : 2.9f, heavy ? 220f : 140f,
                                   Team.Player, comboDamage[idx], Purple);
        if (heavy) FX.Shockwave(transform.position + transform.forward, 5f, Purple);
        if (hits > 0)
        {
            FX.HitStop(heavy ? 0.09f : 0.045f);
            FX.Shake(heavy ? 0.35f : 0.15f);
            SoundBank.Play(heavy ? "heavy" : "hit", 0.8f);
        }
        yield return new WaitForSeconds(dur * 0.45f);
        attacking = false;
        if (buffered) { buffered = false; TryAttack(); }
    }

    void TryBurst()
    {
        if (Time.time < nextBurst || attacking) return;
        nextBurst = Time.time + burstCooldown;
        StartCoroutine(BurstRoutine());
    }

    IEnumerator BurstRoutine()
    {
        attacking = true;
        Rig.PlayAttack(2, 0.6f);
        SoundBank.Play("summon", 0.6f, 1.3f);
        yield return new WaitForSeconds(0.3f);
        Vector3 p = transform.position;
        Health.DealArea(p, transform.forward, burstRadius, 360f, Team.Player, burstDamage, Purple);
        FX.Shockwave(p, burstRadius * 2.2f, Purple);
        FX.Decal(p, Quaternion.identity, Vector3.one * burstRadius * 2f, new Color(0.2f, 0.05f, 0.5f, 0.9f), FX.Tex.Dot, 1f, 0.2f, true);
        FX.Burst(p + Vector3.up * 0.5f, Purple, 60, 12f, 0.25f, 0.8f, 0f, true, 1f);
        FX.Burst(p + Vector3.up * 0.5f, new Color(0.03f, 0.01f, 0.06f, 0.8f), 20, 6f, 1.6f, 1f, 0f, false, 1f);
        FX.Flash(p + Vector3.up, Purple, 20f, 14f, 0.5f);
        FX.Shake(0.45f);
        FX.HitStop(0.06f);
        SoundBank.Play("slam", 0.8f, 1.2f);
        yield return new WaitForSeconds(0.3f);
        attacking = false;
    }

    // «Теневой шквал» (клавиша I): 4 быстрых удара с рывками к цели, последний — круговой
    void TryFlurry()
    {
        if (Time.time < nextFlurry || attacking) return;
        nextFlurry = Time.time + flurryCooldown;
        StartCoroutine(FlurryRoutine());
    }

    IEnumerator FlurryRoutine()
    {
        attacking = true;
        buffered = false;
        SoundBank.Play("cast", 0.4f, 1.6f);
        int count = flurryDamage.Length;
        for (int i = 0; i < count; i++)
        {
            bool last = i == count - 1;
            float dur = last ? 0.42f : 0.28f;
            var t = Health.Nearest(transform.position, Team.Player, 6f);
            if (t)
            {
                Vector3 d = t.transform.position - transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
            }
            Rig.PlayAttack(last ? 2 : i % 2, dur);
            SoundBank.Play("swing", 0.55f, 1.15f + i * 0.12f);
            FX.ShadowPuff(transform.position);
            yield return new WaitForSeconds(dur * 0.4f);

            // короткий рывок вперёд, но не «сквозь» врага
            float lunge = t ? Mathf.Clamp(Vector3.Distance(transform.position, t.transform.position) - 1.6f, 0f, 1.4f) : 0.7f;
            Controller.Move(transform.forward * lunge);
            Vector3 p = transform.position;
            int hits = Health.DealArea(p, transform.forward, last ? 3.8f : 3.1f, last ? 360f : 160f, Team.Player, flurryDamage[i], Purple);
            if (last)
            {
                FX.Shockwave(p, 7f, Purple);
                FX.Burst(p + Vector3.up * 0.8f, Purple, 40, 9f, 0.2f, 0.6f, 0f, true, 0.8f);
                FX.Flash(p + Vector3.up, Purple, 12f, 9f, 0.3f);
                FX.Shake(0.4f);
            }
            if (hits > 0)
            {
                FX.HitStop(last ? 0.08f : 0.03f);
                FX.Shake(last ? 0.35f : 0.12f);
                SoundBank.Play(last ? "heavy" : "hit", 0.75f, 1f + i * 0.08f);
            }
            yield return new WaitForSeconds(dur * 0.6f);
        }
        attacking = false;
    }

    // «Огненный шар» (клавиша F / LB / кнопка на экране): снаряд с лёгким самонаведением и взрывом по области
    public void TryFireball()
    {
        if (!FireballUnlocked) { HUD.Toast(Loc.T("hud.fireball_locked")); return; }
        if (Time.time < nextFireball || attacking) return;
        nextFireball = Time.time + fireballCooldown;
        StartCoroutine(FireballRoutine());
    }

    IEnumerator FireballRoutine()
    {
        attacking = true;
        // цель — ближайший враг впереди (в конусе 70°), иначе просто вперёд
        Health target = null; float best = 24f * 24f;
        foreach (var h in Health.All)
        {
            if (h.team == Team.Player || h.IsDead) continue;
            Vector3 d = h.transform.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > best) continue;
            if (d.sqrMagnitude > 4f && Vector3.Angle(transform.forward, d) > 70f) continue;
            best = d.sqrMagnitude; target = h;
        }
        if (target)
        {
            Vector3 d = target.transform.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
        }
        Rig.PlayAttack(1, 0.4f);
        SoundBank.Play("cast", 0.7f, 1.2f);
        FX.Burst(Rig.HandR.position, FireColor, 14, 2f, 0.2f, 0.3f, 0f, true, 0.1f);
        yield return new WaitForSeconds(0.16f);
        Vector3 from = transform.position + Vector3.up * 1.25f + transform.forward * 0.7f;
        Vector3 dir = target ? target.Center - from : transform.forward;
        Spells.Fireball(from, dir, Team.Player, fireballDamage, fireballSplash, FireColor, 26f, target, 1.15f);
        yield return new WaitForSeconds(0.2f);
        attacking = false;
    }

    void OnDamaged(float amount, Vector3 from)
    {
        lastHurt = Time.time;
        Rig.Hit();
        FX.Shake(Mathf.Clamp(amount / 60f, 0.12f, 0.5f));
        SoundBank.Play("hurt", 0.7f);
    }

    void OnDied()
    {
        Rig.PlayDeath();
        SoundBank.Play("death", 1f, 0.8f);
        FX.SlowMo(0.3f, 1.5f);
    }

    void OnRevived()
    {
        Rig.PlayRevive();
        attacking = false; vy = 0f;
        nextDash = nextBurst = nextFlurry = nextFireball = 0f;
        Vector3 p = transform.position;
        FX.Burst(p + Vector3.up, new Color(1f, 0.85f, 0.4f), 60, 8f, 0.3f, 1f, -0.4f, true, 0.6f);
        FX.Shockwave(p, 9f, new Color(0.5f, 0.6f, 1f));
        FX.Flash(p + Vector3.up * 2f, new Color(0.6f, 0.7f, 1f), 10f, 12f, 0.8f);
        // ударная волна отталкивает и ранит окружающих врагов, чтобы игрока не убили сразу
        Health.DealArea(p, transform.forward, 7f, 360f, Team.Player, 40f, new Color(0.5f, 0.6f, 1f));
        SoundBank.Play("summon", 1f, 0.9f);
    }
}
