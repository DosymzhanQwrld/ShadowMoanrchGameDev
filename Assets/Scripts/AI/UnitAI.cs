using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// Состояния ИИ: стоит, патрулирует, преследует, атакует, отступает, мёртв.
public enum UnitState { Idle, Patrol, Chase, Attack, Retreat, Dead }

/// ИИ для врагов, боссов и теней (команда определяет, кого атаковать).
/// Сержан: поведение настраивается через UnitDef (Resources/Units), спец-атаки боссов — ниже.
[RequireComponent(typeof(Health), typeof(CharacterRig))]
public class UnitAI : MonoBehaviour
{
    public UnitDef def;
    public bool isShadow;
    public Health Health { get; private set; }
    public CharacterRig Rig { get; private set; }
    public UnitState State { get; private set; }

    NavMeshAgent agent;
    CapsuleCollider col;
    Health target;
    float dmg, scale, nextAttack, nextThink, nextPath, nextSlam, nextCharge, nextVolley, nextMeteor, nextBlink, lockUntil, speedMul = 1f;
    bool busy, summonedMinions, enraged, alerted;
    Vector3 home, patrolPoint;
    float patrolWait, retreatUntil, nextRetreat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { nextVoice = 0f; }

    public static UnitAI Spawn(UnitDef d, Vector3 pos, Quaternion rot, Team team, float hpMul, float dmgMul, bool shadow)
    {
        if (NavMesh.SamplePosition(pos, out var hit, 8f, NavMesh.AllAreas)) pos = hit.position;
        var go = new GameObject((shadow ? "Shadow_" : "") + d.displayName);
        go.transform.SetPositionAndRotation(pos, rot);
        go.AddComponent<Health>();
        go.AddComponent<CharacterRig>();
        var ai = go.AddComponent<UnitAI>();
        ai.Setup(d, team, hpMul, dmgMul, shadow);
        return ai;
    }

    void Setup(UnitDef d, Team team, float hpMul, float dmgMul, bool shadow)
    {
        def = d; isShadow = shadow;
        Health = GetComponent<Health>();
        Rig = GetComponent<CharacterRig>();
        scale = d.scale * (shadow && d.isBoss ? 0.75f : 1f);
        Health.Init(d.maxHealth * hpMul, team);
        Health.isBoss = d.isBoss && !shadow;
        Health.height = 1.8f * scale;
        Health.radius = 0.35f * scale * d.bulk;
        dmg = d.damage * dmgMul;

        Rig.Build(d, shadow);
        Rig.PlaySpawn();

        col = gameObject.AddComponent<CapsuleCollider>();
        col.height = 1.8f * scale; col.center = Vector3.up * 0.9f * scale; col.radius = 0.32f * scale;

        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.speed = d.moveSpeed * (shadow ? 1.25f : 1f);
        agent.angularSpeed = 600f;
        agent.acceleration = 30f;
        agent.radius = Mathf.Min(0.4f * scale, 1.2f);
        agent.height = 1.8f * scale;
        agent.stoppingDistance = Mathf.Max(0.5f, d.attackRange * 0.7f);
        agent.avoidancePriority = d.isBoss ? 10 : Random.Range(40, 70);

        home = patrolPoint = transform.position;
        if (nextVoice > Time.time + 1f) nextVoice = 0f;   // Time.time мог начаться заново
        alerted = shadow || d.isBoss;

        Health.Damaged += OnDamaged;
        Health.Died += OnDied;
        lockUntil = Time.time + 1f;
        nextAttack = Time.time + Random.Range(1.2f, 2f);
        nextSlam = Time.time + 4f;
        nextCharge = Time.time + 7f;
        nextVolley = Time.time + 3f;
        nextMeteor = Time.time + 6f;
        nextBlink = Time.time + 2f;
    }

    bool AgentOK => agent && agent.enabled && agent.isOnNavMesh;

    void Update()
    {
        if (!Health || Health.IsDead) return;
        Rig.speed = AgentOK ? agent.velocity.magnitude : 0f;
        Rig.lookAround = State == UnitState.Patrol && Rig.speed < 0.1f;
        if (busy || Time.time < lockUntil) return;

        if (Time.time >= nextThink)
        {
            nextThink = Time.time + 0.25f;
            // встревоженный враг больше не теряет игрока из виду
            float sight = isShadow ? 20f : alerted ? Mathf.Max(def.aggroRange, 60f) : def.aggroRange;
            target = Health.Nearest(transform.position, Health.team, sight);
            if (target && !alerted) Alert(true);
        }

        Vector3 to = Vector3.zero;
        float dist = float.MaxValue;
        if (target)
        {
            to = target.transform.position - transform.position; to.y = 0f;
            dist = to.magnitude - target.radius;
        }

        State = DecideState(dist);
        if (target && def.isBoss && TryBossSkill(to, dist)) { State = UnitState.Attack; return; }

        switch (State)
        {
            case UnitState.Idle:
                if (isShadow) FollowLeader(); else Stop();
                break;
            case UnitState.Patrol:
                Patrol();
                break;
            case UnitState.Chase:
                Chase(target.transform.position);
                break;
            case UnitState.Retreat:
                Chase(transform.position - to.normalized * 4f);
                break;
            case UnitState.Attack:
                Stop(); Face(to);
                if (Time.time >= nextAttack) StartCoroutine(def.style == AttackStyle.Ranged ? Cast() : Melee());
                break;
        }
    }

    /// Дистанция, с которой юнит может атаковать: стрелки — 12 м, ближний бой — attackRange из ассета.
    float AttackDistance => def.style == AttackStyle.Ranged ? 12f : def.attackRange;

    UnitState DecideState(float dist)
    {
        if (!target) return !isShadow && def.patrolRadius > 0f ? UnitState.Patrol : UnitState.Idle;
        if (dist > AttackDistance) return UnitState.Chase;
        return ShouldRetreat(dist) ? UnitState.Retreat : UnitState.Attack;
    }

    /// Маг отбегает короткими рывками: retreatTime секунд, затем пауза, чтобы игрок мог его догнать.
    bool ShouldRetreat(float dist)
    {
        if (def.retreatRange <= 0f || isShadow) return false;
        if (Time.time < retreatUntil) return true;
        if (dist >= def.retreatRange || Time.time < nextRetreat) return false;
        retreatUntil = Time.time + def.retreatTime;
        nextRetreat = retreatUntil + 2f;
        return true;
    }

    /// Спец-атаки боссов по приоритету. true — навык запущен.
    bool TryBossSkill(Vector3 to, float dist)
    {
        if (!summonedMinions && def.canSummon && def.minion && !isShadow && Health.Percent < 0.5f) { StartCoroutine(SummonMinions()); return true; }
        if (def.canSlam && dist < 6f && Time.time >= nextSlam) { StartCoroutine(Slam()); return true; }
        if (def.canCharge && dist > 7f && dist < 22f && Time.time >= nextCharge) { StartCoroutine(Charge(to.normalized)); return true; }
        if (def.canBlink && dist < 4f && Time.time >= nextBlink) { StartCoroutine(Blink(to)); return true; }
        if (def.canMeteor && dist < 26f && Time.time >= nextMeteor) { StartCoroutine(MeteorRain()); return true; }
        if (def.canVolley && dist < 20f && Time.time >= nextVolley) { StartCoroutine(Volley(to)); return true; }
        return false;
    }

    /// Ходит между случайными точками вокруг места появления, в каждой делает паузу.
    void Patrol()
    {
        if (!AgentOK) return;
        Vector3 to = patrolPoint - transform.position; to.y = 0f;
        if (to.magnitude > 0.8f && Time.time < patrolWait)
        {
            agent.isStopped = false;
            agent.stoppingDistance = 0.2f;
            agent.speed = def.moveSpeed * def.patrolSpeed;
            if (!agent.hasPath && !agent.pathPending) agent.SetDestination(patrolPoint);
            return;
        }
        Stop();
        if (Time.time < patrolWait) patrolWait = Time.time;          // дошёл — начинаем паузу
        if (Time.time < patrolWait + def.patrolPause) return;
        Vector2 r = Random.insideUnitCircle * def.patrolRadius;
        if (NavMesh.SamplePosition(home + new Vector3(r.x, 0f, r.y), out var hit, 2f, NavMesh.AllAreas)) patrolPoint = hit.position;
        patrolWait = Time.time + 6f;                                  // не застревать дольше 6 с
    }

    /// Враг замечает игрока. callAllies — позвать соседей (они дальше по цепочке уже не зовут).
    public void Alert(bool callAllies)
    {
        if (alerted || Health.IsDead) return;
        alerted = true;
        nextThink = 0f;
        EnemyFX.Alert(transform, Health.height);
        PlayVoice("growl", 0.5f, 0.15f);
        Rig.PlayAlert();
        if (!callAllies) return;
        foreach (var h in Health.All)
        {
            if (h == Health || h.team != Health.team || h.IsDead) continue;
            if ((h.transform.position - transform.position).sqrMagnitude > def.alertRadius * def.alertRadius) continue;
            if (h.TryGetComponent<UnitAI>(out var ally)) ally.Alert(false);
        }
    }

    void FollowLeader()
    {
        var p = PlayerController.Instance;
        if (!p) { Stop(); return; }
        float d = Vector3.Distance(p.transform.position, transform.position);
        if (d > 30f && AgentOK)
        {
            FX.ShadowPuff(transform.position);
            if (NavMesh.SamplePosition(p.transform.position - p.transform.forward * 2f, out var hit, 4f, NavMesh.AllAreas)) agent.Warp(hit.position);
            FX.ShadowPuff(transform.position);
        }
        else if (d > 4.5f) Chase(p.transform.position - p.transform.forward * 2.5f);
        else Stop();
    }

    void Chase(Vector3 pos)
    {
        if (!AgentOK) return;
        agent.isStopped = false;
        agent.stoppingDistance = State == UnitState.Retreat ? 0.2f : Mathf.Max(0.5f, def.attackRange * 0.7f);
        agent.speed = def.moveSpeed * speedMul * (isShadow ? 1.25f : 1f);
        if (Time.time >= nextPath) { nextPath = Time.time + 0.2f; agent.SetDestination(pos); }
    }

    void Stop()
    {
        if (AgentOK && !agent.isStopped) { agent.isStopped = true; agent.ResetPath(); }
    }

    void Face(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 540f * Time.deltaTime);
    }

    void FaceNow(Vector3 dir) { dir.y = 0f; if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir); }

    // ================= АТАКИ =================
    IEnumerator Melee()
    {
        busy = true;
        float dur = 0.75f * Mathf.Sqrt(scale) / speedMul;
        Rig.lunge = 0.35f;
        Rig.PlayAttack(Random.Range(0, 3), dur);
        EnemyFX.WindUp(Rig.HandR, Rig.GlowColor, scale, dur * 0.42f);
        yield return new WaitForSeconds(dur * 0.42f);
        if (!Health.IsDead)
        {
            SoundBank.Play("swing", 0.4f, 1.1f / Mathf.Sqrt(scale));
            int hits = Health.DealArea(transform.position, transform.forward, def.attackRange + 0.6f * scale, 130f, Health.team, dmg, Rig.GlowColor);
            if (hits > 0) SoundBank.Play(def.isBoss ? "heavy" : "hit", 0.6f);
            if (def.isBoss) FX.Shake(0.25f);
        }
        yield return new WaitForSeconds(dur * 0.58f);
        nextAttack = Time.time + def.attackCooldown * Random.Range(0.8f, 1.2f) / speedMul;
        busy = false;
    }

    IEnumerator Cast()
    {
        busy = true;
        Rig.lunge = 0f;
        Rig.PlayAttack(0, 0.8f);
        SoundBank.Play("cast", 0.5f);
        EnemyFX.ChargeOrb(Rig.HandR, Rig.GlowColor, scale, 0.38f);
        SoundBank.Play("charge_orb", 0.35f, 1f / Mathf.Sqrt(scale));
        yield return new WaitForSeconds(0.38f);
        if (!Health.IsDead && target)
        {
            Vector3 from = Rig.HandR.position + transform.forward * 0.5f * scale;
            float size = def.isBoss ? 1.3f : 0.85f;
            Spells.Fireball(from, target.Center - from, Health.team, dmg, def.isBoss ? 2.2f : 1.2f, Rig.GlowColor,
                            def.isBoss ? 19f : 15f, def.isBoss ? target : null, size);
        }
        yield return new WaitForSeconds(0.42f);
        nextAttack = Time.time + def.attackCooldown * Random.Range(0.8f, 1.3f);
        busy = false;
    }

    // ================= МАГ-БОСС =================
    /// Веер из пяти огненных шаров.
    IEnumerator Volley(Vector3 to)
    {
        busy = true; Stop();
        FaceNow(to);
        Rig.PlayAttack(2, 1f);
        SoundBank.Play("cast", 0.8f, 0.8f);
        if (!isShadow) HUD.Toast(Loc.F("boss.volley", Loc.Unit(def)));
        FX.Burst(Rig.HandR.position, Rig.GlowColor, 30, 3f, 0.3f, 0.6f, -0.5f, true, 0.4f);
        yield return new WaitForSeconds(0.5f);
        int n = enraged ? 7 : 5;
        for (int i = 0; i < n && !Health.IsDead; i++)
        {
            float ang = Mathf.Lerp(-32f, 32f, n == 1 ? 0.5f : i / (float)(n - 1));
            Vector3 from = transform.position + Vector3.up * 1.4f * scale + transform.forward * 0.8f * scale;
            Vector3 dir = Quaternion.Euler(0f, ang, 0f) * transform.forward;
            if (target) dir.y = Mathf.Clamp((target.Center.y - from.y) / 10f, -0.3f, 0.3f);
            Spells.Fireball(from, dir, Health.team, dmg * 0.8f, 1.8f, Rig.GlowColor, 17f, null, 1.1f);
            yield return new WaitForSeconds(0.06f);
        }
        yield return new WaitForSeconds(0.5f);
        nextVolley = Time.time + (enraged ? 5f : 7f);
        nextAttack = Time.time + 1f;
        busy = false;
    }

    /// Дождь метеоров вокруг цели (первый — точно под ней).
    IEnumerator MeteorRain()
    {
        busy = true; Stop();
        Rig.PlayAttack(2, 1.3f);
        SoundBank.Play("roar", 0.6f, 1.3f);
        FX.Lightning(Rig.HandR.position + Vector3.up * 0.5f, Rig.HandR.position + Vector3.up * 30f, Rig.GlowColor, 0.5f, false);
        yield return new WaitForSeconds(0.6f);
        int count = enraged ? 6 : 4;
        for (int i = 0; i < count && !Health.IsDead; i++)
        {
            var tgt = target && !target.IsDead ? target : Health.Nearest(transform.position, Health.team, 30f);
            if (!tgt) break;
            Vector3 at = tgt.transform.position + (i == 0 ? Vector3.zero : new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f)));
            Spells.Meteor(at, Health.team, dmg * 1.3f, 2.6f, Rig.GlowColor, 1.2f);
            yield return new WaitForSeconds(0.28f);
        }
        yield return new WaitForSeconds(0.6f);
        nextMeteor = Time.time + (enraged ? 7f : 10f);
        busy = false;
    }

    /// Телепорт подальше от цели, если она подошла вплотную.
    IEnumerator Blink(Vector3 to)
    {
        busy = true; Stop();
        Vector3 away = -to.normalized;
        Vector3 dest = transform.position + Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * away * 9f;
        if (DungeonDirector.Instance) dest = DungeonDirector.Instance.Constrain(dest);
        FX.ShadowPuff(transform.position);
        FX.Burst(Health.Center, Rig.GlowColor, 30, 6f, 0.25f, 0.5f, 0f, true, 0.5f);
        SoundBank.Play("dash", 0.7f, 0.8f);
        if (AgentOK && NavMesh.SamplePosition(dest, out var hit, 4f, NavMesh.AllAreas)) agent.Warp(hit.position);
        FX.Burst(Health.Center, Rig.GlowColor, 30, 6f, 0.25f, 0.5f, 0f, true, 0.5f);
        if (target) FaceNow(target.transform.position - transform.position);
        yield return new WaitForSeconds(0.35f);
        nextBlink = Time.time + (enraged ? 5f : 7f);
        nextAttack = Time.time + 0.3f;
        busy = false;
    }

    IEnumerator Slam()
    {
        busy = true; Stop();
        Vector3 center = transform.position + transform.forward * 1.5f * scale;
        float radius = 3f + 1.2f * scale;
        float windup = enraged ? 0.75f : 1f;
        FX.Telegraph(center, radius, windup);
        Rig.PlayAttack(2, windup + 0.4f);
        SoundBank.Play("roar", 0.5f, 1.2f);
        yield return new WaitForSeconds(windup * 0.95f);
        if (!Health.IsDead)
        {
            Health.DealArea(center, transform.forward, radius, 360f, Health.team, dmg * 1.6f, Rig.GlowColor);
            FX.Shockwave(center, radius * 2.4f, Rig.GlowColor);
            FX.Burst(center + Vector3.up * 0.3f, Rig.GlowColor, 40, 10f, 0.3f, 0.8f, 1f, true, radius * 0.5f);
            FX.Flash(center + Vector3.up, Rig.GlowColor, 15f, radius * 3f, 0.5f);
            EnemyFX.GroundSpikes(center, radius, Rig.GlowColor);
            FX.Shake(0.6f);
            SoundBank.Play("slam", 1f);
        }
        yield return new WaitForSeconds(0.6f);
        nextSlam = Time.time + (enraged ? 4.5f : 6.5f);
        busy = false;
    }

    IEnumerator Charge(Vector3 dir)
    {
        busy = true; Stop();
        FaceNow(dir);
        float len = 16f;
        FX.Decal(transform.position + dir * len * 0.5f, Quaternion.LookRotation(dir), new Vector3(2.4f * scale, 1f, len),
                 new Color(1f, 0.15f, 0.05f, 0.5f), FX.Tex.Beam, 0.8f, 1f, false);
        SoundBank.Play("roar", 0.7f);
        Rig.PlayAttack(1, 0.8f);
        yield return new WaitForSeconds(0.8f);
        var hitSet = new HashSet<Health>();
        float t = 0f;
        while (t < 0.55f && !Health.IsDead && AgentOK)
        {
            t += Time.deltaTime;
            agent.Move(dir * 30f * Time.deltaTime);
            Rig.speed = 12f;
            foreach (var h in Health.All)
            {
                if (h.team == Health.team || h.IsDead || hitSet.Contains(h)) continue;
                if ((h.transform.position - transform.position).sqrMagnitude < Mathf.Pow(1.4f * scale + h.radius, 2f))
                {
                    hitSet.Add(h);
                    h.TakeDamage(dmg * 1.3f, transform.position);
                    FX.HitSpark(h.Center, Rig.GlowColor);
                    FX.Shake(0.4f);
                    SoundBank.Play("heavy", 0.8f);
                }
            }
            if (Random.value < 0.5f) FX.Burst(transform.position + Vector3.up * 0.3f, new Color(0.3f, 0.25f, 0.2f, 0.5f), 2, 1f, 1.2f, 0.6f, 0f, false, 0.5f);
            yield return null;
        }
        yield return new WaitForSeconds(0.5f);
        nextCharge = Time.time + (enraged ? 6f : 9f);
        busy = false;
    }

    IEnumerator SummonMinions()
    {
        busy = true; summonedMinions = true; enraged = true; speedMul = 1.25f;
        Stop();
        Rig.PlayAttack(2, 1.2f);
        Rig.PlayAlert();
        EnemyFX.RageAura(transform, scale);
        SoundBank.Play("roar", 1f, 0.8f);
        FX.Shake(0.5f);
        HUD.Banner(Loc.T("boss.rage"), Loc.F("boss.rage_sub", Loc.Unit(def)), new Color(1f, 0.3f, 0.2f));
        var spawned = new List<Health>();
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = transform.position + Quaternion.Euler(0f, i * 90f + 45f, 0f) * Vector3.forward * 5f;
            FX.SpawnPortal(p);
            yield return new WaitForSeconds(0.15f);
            var minion = Spawn(def.minion, p, transform.rotation, Team.Enemy, 1f, 1f, false);
            minion.Alert(false);
            spawned.Add(minion.Health);
        }
        ShadowArmy.OnWaveStarted(spawned);
        yield return new WaitForSeconds(0.8f);
        busy = false;
    }

    // ================= ТЕНИ =================
    public void Execute(Health victim) => StartCoroutine(ExecuteRoutine(victim));

    IEnumerator ExecuteRoutine(Health v)
    {
        busy = true;
        while (Rig.IsSpawning) yield return null;
        yield return new WaitForSeconds(0.5f);
        if (v && !v.IsDead && AgentOK)
        {
            FX.ShadowPuff(transform.position);
            Vector3 behind = v.transform.position - v.transform.forward * (v.radius + 1.3f);
            if (NavMesh.SamplePosition(behind, out var hit, 3f, NavMesh.AllAreas)) agent.Warp(hit.position);
            FaceNow(v.transform.position - transform.position);
            FX.ShadowPuff(transform.position);
            Rig.PlayAttack(2, 0.6f);
            yield return new WaitForSeconds(0.27f);
            if (v && !v.IsDead)
            {
                v.Kill(transform.position);
                FX.HitSpark(v.Center, Rig.GlowColor);
                FX.Burst(v.Center, Rig.GlowColor, 40, 8f, 0.25f, 0.6f, 0f, true, 0.3f);
                FX.Shake(0.3f);
                SoundBank.Play("heavy", 0.9f);
                HUD.Toast(Loc.F("shadow.executed", Loc.Unit(def)));
            }
            yield return new WaitForSeconds(0.35f);
        }
        busy = false;
    }

    public void Kneel(float seconds) => StartCoroutine(KneelRoutine(seconds));
    IEnumerator KneelRoutine(float s) { busy = true; Stop(); Rig.Kneel(s); yield return new WaitForSeconds(s + 0.3f); busy = false; }

    // ================= ЗВУК =================
    static float nextVoice;

    /// Голос врага: крупные звучат ниже; не чаще одного за gap секунд на всю толпу.
    void PlayVoice(string key, float volume, float gap)
    {
        if (Time.time < nextVoice) return;
        nextVoice = Time.time + gap;
        SoundBank.Play(key, volume, 1.15f / Mathf.Sqrt(scale));
    }

    // ================= СОБЫТИЯ =================
    void OnDamaged(float amount, Vector3 from)
    {
        Rig.Flash();
        if (!isShadow) { Alert(true); PlayVoice("enemy_hurt", 0.45f, 0.12f); }
        if (def.isBoss || busy) return;
        Rig.Hit();
        lockUntil = Time.time + 0.18f;
        Vector3 push = transform.position - from; push.y = 0f;
        if (AgentOK && push.sqrMagnitude > 0.001f) agent.Move(push.normalized * 0.35f);
    }

    void OnDied()
    {
        StopAllCoroutines();
        State = UnitState.Dead;
        busy = true;
        if (agent) agent.enabled = false;
        if (col) col.enabled = false;
        Rig.PlayDeath(def.isBoss ? 0 : Random.Range(0, 3));
        FX.Death(Health.Center, Rig.GlowColor, scale);
        SoundBank.Play("death", 0.7f, 1.2f / Mathf.Sqrt(scale));
        if (isShadow) ShadowArmy.OnShadowDied(this);
        if (!def.isBoss || isShadow) Rig.SinkAndDestroy(2.2f);
    }
}
