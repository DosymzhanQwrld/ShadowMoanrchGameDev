using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

/// Логика подземелья: путь-зигзаг (ломаная), волны по пройденной вдоль пути дистанции, барьеры,
/// босс (4-я волна) на арене в конце пути, Arise, портал в следующее подземелье.
/// Игрок не может уйти с дороги/арены (Constrain) — всё вокруг только декорации.
public class DungeonDirector : MonoBehaviour
{
    [System.Serializable]
    public class Wave
    {
        [Tooltip("Дистанция вдоль пути, на которой начинается волна")]
        public float triggerDist = 30f;
        public UnitDef[] units;
    }

    public static DungeonDirector Instance { get; private set; }

    [Header("Подземелье")]
    public int dungeonIndex;
    public string dungeonName = "Руины Небесных Врат";
    public string nextScene = "Dungeon2";
    public string music = "music_d1";
    public float difficulty = 1f;
    public Color themeColor = new(0.5f, 0.3f, 1f);

    [Header("Путь: ломаная линия, последняя точка — центр арены")]
    public Vector3[] path;
    public float pathHalfWidth = 6f;
    public float arenaRadius = 20f;

    [Header("Волны (1-3)")]
    public Wave[] waves;

    [Header("Босс (4-я волна)")]
    public UnitDef boss;
    public Transform bossSpawn;
    public Transform portalPoint;
    public Transform gateBars;

    enum State { Explore, Wave, Boss, BossDead }
    State state;
    int waveIndex;
    UnitAI bossAI;
    bool arisen, portalOpen, leaving;
    float startTime;
    Transform portal;
    float[] cum;                       // накопленная длина пути до каждой точки
    float minProgress = -999f, maxProgress = 99999f;

    public float TotalLength => cum != null && cum.Length > 0 ? cum[cum.Length - 1] : 0f;
    public Vector3 ArenaCenter => path != null && path.Length > 0 ? path[path.Length - 1] : Vector3.zero;
    public float BossTriggerDist => TotalLength - arenaRadius + 1f;
    public float PlayerProgress { get; private set; }

    // ================= ПУТЬ =================
    void BuildPathCache()
    {
        if (path == null || path.Length < 2) path = new[] { Vector3.zero, Vector3.forward * 200f };
        cum = new float[path.Length];
        for (int i = 1; i < path.Length; i++) cum[i] = cum[i - 1] + Flat(path[i] - path[i - 1]).magnitude;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    /// Ближайшая точка пути: дистанция вдоль пути, точка на оси, направление сегмента.
    public float Project(Vector3 p, out Vector3 onPath, out Vector3 tangent)
    {
        if (cum == null) BuildPathCache();
        float best = float.MaxValue, prog = 0f;
        onPath = path[0]; tangent = Vector3.forward;
        for (int i = 0; i < path.Length - 1; i++)
        {
            Vector3 a = Flat(path[i]), b = Flat(path[i + 1]), ab = b - a;
            float len = ab.magnitude;
            if (len < 0.001f) continue;
            float t = Mathf.Clamp(Vector3.Dot(Flat(p) - a, ab) / (len * len), 0f, 1f);
            Vector3 q = a + ab * t;
            float d = (Flat(p) - q).sqrMagnitude;
            if (d < best) { best = d; onPath = q; tangent = ab / len; prog = cum[i] + len * t; }
        }
        return prog;
    }

    /// Точка на оси пути по дистанции + направление.
    public Vector3 PointAt(float dist, out Vector3 tangent)
    {
        if (cum == null) BuildPathCache();
        dist = Mathf.Clamp(dist, 0f, TotalLength);
        for (int i = 0; i < path.Length - 1; i++)
        {
            if (dist > cum[i + 1] && i < path.Length - 2) continue;
            Vector3 ab = Flat(path[i + 1] - path[i]);
            float len = Mathf.Max(0.001f, ab.magnitude);
            tangent = ab / len;
            return Flat(path[i]) + tangent * Mathf.Clamp(dist - cum[i], 0f, len);
        }
        tangent = Vector3.forward;
        return Flat(path[path.Length - 1]);
    }

    /// Возвращает позицию, ограниченную дорогой (капсулы вдоль сегментов) и ареной, и текущими барьерами.
    public Vector3 Constrain(Vector3 p)
    {
        if (cum == null) BuildPathCache();
        Vector3 flat = Flat(p);
        float prog = Project(p, out var onPath, out var tan);
        float hw = pathHalfWidth - 0.45f, ar = arenaRadius - 0.8f;
        Vector3 toArena = flat - Flat(ArenaCenter);
        bool inPath = (flat - onPath).magnitude <= hw;
        bool inArena = toArena.magnitude <= ar;
        Vector3 res = flat;
        if (!inPath && !inArena)
        {
            Vector3 a = onPath + (flat - onPath).normalized * hw;
            Vector3 b = Flat(ArenaCenter) + toArena.normalized * ar;
            res = (a - flat).sqrMagnitude < (b - flat).sqrMagnitude ? a : b;
            prog = Project(res, out _, out tan);
        }
        if (prog > maxProgress) res -= tan * (prog - maxProgress);
        else if (prog < minProgress) res += tan * (minProgress - prog);
        res.y = p.y;
        return res;
    }

    public Health Boss => bossAI ? bossAI.Health : null;
    public bool AriseAvailable
    {
        get
        {
            var p = PlayerController.Instance;
            if (state != State.BossDead || arisen || !bossAI || !p) return false;
            Vector3 d = bossAI.transform.position - p.transform.position; d.y = 0f;
            return d.magnitude < 3f + boss.scale * 1.5f;
        }
    }

    void Awake() { Instance = this; BuildPathCache(); }

    void Start()
    {
        BuildNavMesh();
        DynamicGI.UpdateEnvironment();
        startTime = Time.time;
        PlayerPrefs.SetInt("SM_Unlocked", Mathf.Max(PlayerPrefs.GetInt("SM_Unlocked", 0), dungeonIndex));
        PlayerPrefs.Save();
        SoundBank.PlayMusic(music);
        HUD.Banner(Loc.Dungeon(dungeonIndex).ToUpper(), Loc.F("dng.sub", dungeonIndex + 1), themeColor);
        HUD.Objective(Loc.T("obj.advance"));
        if (ShadowArmy.Slots.Count > 0) HUD.Toast(Loc.T("toast.shadows"));
    }

    void BuildNavMesh()
    {
        var surf = GetComponent<NavMeshSurface>();
        if (!surf) surf = gameObject.AddComponent<NavMeshSurface>();
        surf.collectObjects = CollectObjects.All;
        surf.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        var p = PlayerController.Instance;
        if (p) p.Controller.enabled = false;
        surf.BuildNavMesh();
        if (p) p.Controller.enabled = true;
    }

    void Update()
    {
        var p = PlayerController.Instance;
        if (!p || p.Health.IsDead) return;
        float z = PlayerProgress = Project(p.transform.position, out _, out _);

        if (state == State.Explore)
        {
            if (waveIndex < waves.Length && z > waves[waveIndex].triggerDist) StartCoroutine(RunWave(waveIndex));
            else if (waveIndex >= waves.Length && z > BossTriggerDist) StartCoroutine(RunBoss());
        }
        else if (state == State.BossDead)
        {
            HUD.ShowArise(AriseAvailable);
            if (portalOpen && !leaving && portal && Vector3.Distance(p.transform.position, portal.position) < 2.8f)
            {
                leaving = true;
                SoundBank.Play("summon", 1f, 0.7f);
                HUD.FadeAndLoad(nextScene);
            }
        }
    }

    Vector3 RandomPointAhead(float d0, float d1, out Quaternion face)
    {
        Vector3 p = PointAt(Random.Range(d0, d1), out var tan);
        Vector3 right = Vector3.Cross(Vector3.up, tan);
        p += right * Random.Range(-pathHalfWidth + 1.5f, pathHalfWidth - 1.5f) + Vector3.up * 0.5f;
        face = Quaternion.LookRotation(-tan);
        return NavMesh.SamplePosition(p, out var hit, 5f, NavMesh.AllAreas) ? hit.position : p;
    }

    IEnumerator RunWave(int i)
    {
        state = State.Wave;
        var w = waves[i];
        float barrierAt = w.triggerDist + 26f;
        maxProgress = barrierAt - 0.6f;
        var barrier = MakeBarrier(barrierAt);
        HUD.Banner(Loc.F("wave.title", i + 1), Loc.T("wave.sub"), new Color(1f, 0.3f, 0.25f));
        SoundBank.Play("wave", 0.9f);
        SoundBank.PlayMusic("music_battle");
        yield return new WaitForSeconds(0.5f);

        var spawned = new List<Health>();
        foreach (var d in w.units)
        {
            if (!d) continue;
            Vector3 pos = RandomPointAhead(w.triggerDist + 9f, w.triggerDist + 21f, out var face);
            FX.SpawnPortal(pos, d.scale);
            yield return new WaitForSeconds(0.15f);
            spawned.Add(UnitAI.Spawn(d, pos, face, Team.Enemy, difficulty, difficulty, false).Health);
        }
        yield return new WaitForSeconds(0.6f);
        ShadowArmy.OnWaveStarted(spawned);

        int n;
        while ((n = Health.CountAlive(Team.Enemy)) > 0)
        {
            HUD.Objective(Loc.F("obj.wave", i + 1, waves.Length + 1, n));
            yield return null;
        }

        yield return new WaitForSeconds(0.4f);
        HUD.Banner(Loc.T("wave.clear"), i + 1 < waves.Length ? Loc.T("wave.next") : Loc.T("wave.boss_ahead"), new Color(0.6f, 0.8f, 1f));
        SoundBank.Play("clear", 0.8f);
        var pl = PlayerController.Instance;
        if (pl) { pl.Health.Heal(pl.Health.max * 0.3f); FX.Burst(pl.transform.position + Vector3.up, new Color(0.4f, 1f, 0.6f), 25, 3f, 0.2f, 1f, -0.5f, true, 0.6f); }
        RemoveBarrier(barrier);
        maxProgress = 99999f;
        SoundBank.PlayMusic(music);
        waveIndex++;
        state = State.Explore;
        HUD.Objective(waveIndex < waves.Length ? Loc.T("obj.advance") : Loc.T("obj.lair"));
    }

    IEnumerator RunBoss()
    {
        state = State.Boss;
        float lockAt = BossTriggerDist - 4f;
        minProgress = lockAt + 0.6f;
        var lockBarrier = MakeBarrier(lockAt);
        Vector3 sp = bossSpawn ? bossSpawn.position : ArenaCenter;
        PointAt(TotalLength, out var arenaDir);
        HUD.Banner(Loc.Unit(boss).ToUpper(), Loc.T("boss.sub"), new Color(1f, 0.2f, 0.15f));
        HUD.Objective(Loc.T("obj.boss"));
        SoundBank.PlayMusic("music_boss", 0.55f);
        FX.SpawnPortal(sp, boss.scale * 1.5f);
        FX.Lightning(sp + Vector3.up * 40f, sp, new Color(1f, 0.3f, 0.2f), 1.2f);
        yield return new WaitForSeconds(0.9f);
        bossAI = UnitAI.Spawn(boss, sp, Quaternion.LookRotation(-arenaDir), Team.Enemy, 1f, 1f, false);
        SoundBank.Play("roar", 1f);
        FX.Shake(0.7f);
        HUD.ShowBoss(bossAI.Health, Loc.Unit(boss));
        yield return new WaitForSeconds(1f);
        ShadowArmy.OnWaveStarted(null);

        while (!bossAI.Health.IsDead) yield return null;

        // --- победа над боссом ---
        HUD.ShowBoss(null, null);
        Vector3 bp = bossAI.transform.position;
        FX.SlowMo(0.25f, 1.8f);
        FX.Victory(bp);
        FX.Shake(0.9f);
        SoundBank.Play("victory", 1f);
        SoundBank.PlayMusic(music);
        foreach (var h in new List<Health>(Health.All))
            if (h && h.team == Team.Enemy && !h.IsDead && h != bossAI.Health) h.Kill(h.transform.position);
        yield return new WaitForSecondsRealtime(1.6f);
        HUD.Banner(Loc.T("boss.dead"), Loc.T("boss.dead_sub"), new Color(1f, 0.8f, 0.35f));
        HUD.Objective(Loc.T("obj.arise"));
        // рекорд прохождения: время от входа в подземелье до смерти босса
        if (SaveSystem.RecordClear(dungeonIndex, Time.time - startTime))
            HUD.Toast(Loc.F("toast.record", SaveSystem.FormatTime(Time.time - startTime)));
        RemoveBarrier(lockBarrier);
        minProgress = -999f;
        state = State.BossDead;
        if (dungeonIndex == 0 && !PlayerController.FireballUnlocked)
        {
            PlayerController.UnlockFireball();
            StartCoroutine(FireballUnlockedBanner());
        }
        if (dungeonIndex < 2) StartCoroutine(OpenGate());
    }

    IEnumerator FireballUnlockedBanner()
    {
        HUD.Toast(Loc.T("fireball.sub"));
        yield return new WaitForSecondsRealtime(3.6f);
        while (arisen && PlayerController.Instance && PlayerController.Instance.InputLocked) yield return null;
        HUD.Banner(Loc.T("fireball.title"), Loc.T("fireball.sub"), new Color(1f, 0.55f, 0.2f));
        SoundBank.Play("summon", 0.6f, 1.4f);
    }

    public void TryArise()
    {
        if (AriseAvailable) StartCoroutine(AriseRoutine());
    }

    IEnumerator AriseRoutine()
    {
        arisen = true;
        HUD.ShowArise(false);
        var p = PlayerController.Instance;
        p.InputLocked = true;
        Vector3 pos = bossAI.transform.position;
        Vector3 look = pos - p.transform.position; look.y = 0f;
        if (look.sqrMagnitude > 0.01f) p.transform.rotation = Quaternion.LookRotation(look);
        p.Rig.PlayAttack(2, 0.9f);

        HUD.Banner("ARISE", "", new Color(0.55f, 0.35f, 1f), true);
        SoundBank.Play("arise", 1f);
        FX.Arise(pos, boss.scale);
        yield return new WaitForSeconds(1.3f);
        bossAI.Rig.SinkAndDestroy(0f, 0.8f);
        yield return new WaitForSeconds(0.7f);

        int slot = ShadowArmy.Add(boss);
        Vector3 face = p.transform.position - pos; face.y = 0f;
        var shadow = ShadowArmy.Summon(slot, pos, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.back));
        yield return new WaitForSeconds(1f);
        if (shadow) shadow.Kneel(2.5f);
        HUD.Banner(Loc.T("arise.done"), Loc.F("arise.done_sub", Loc.Unit(boss), slot + 1), new Color(0.55f, 0.35f, 1f));
        yield return new WaitForSeconds(2.5f);
        p.InputLocked = false;

        if (dungeonIndex >= 2)
        {
            HUD.Objective(Loc.T("obj.done"));
            yield return new WaitForSeconds(2f);
            PlayerPrefs.SetInt("SM_Unlocked", 2);
            HUD.ShowFinal(Time.time - startTime, p.Kills);
        }
        else HUD.Objective(Loc.T("obj.portal"));
    }

    IEnumerator OpenGate()
    {
        if (gateBars)
        {
            SoundBank.Play("slam", 0.6f, 0.6f);
            Vector3 from = gateBars.position, to = from + Vector3.up * 12f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 3f)
            {
                gateBars.position = Vector3.Lerp(from, to, t * t * (3f - 2f * t));
                if (Random.value < 0.1f) FX.Shake(0.05f);
                yield return null;
            }
        }
        if (!portalPoint) yield break;
        portal = new GameObject("Portal").transform;
        portal.position = portalPoint.position;
        Color c = new(0.5f, 0.3f, 1f);
        var ring = FX.QuadObject("Ring", portal.position + Vector3.up * 2.4f, Quaternion.Euler(-90f, 0f, 0f), new Vector3(4.5f, 1f, 4.5f), FX.FXMat(true, FX.Tex.Ring, 3f), c, portal);
        ring.gameObject.AddComponent<AmbientMotion>().Configure(AmbientMotion.Mode.Spin, 90f, Vector3.up);
        FX.QuadObject("Core", portal.position + Vector3.up * 2.4f, Quaternion.Euler(-90f, 0f, 0f), new Vector3(4f, 1f, 4f), FX.FXMat(true, FX.Tex.Dot, 1.5f), new Color(0.3f, 0.1f, 0.8f, 0.8f), portal);
        var swirl = FX.MakePS("Swirl", portal.position + Vector3.up * 2.4f, Quaternion.identity, portal, FX.FXMat(true, FX.Tex.Dot, 3f), true);
        var m = swirl.main; m.startLifetime = 1.2f; m.startSpeed = -1.5f; m.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.3f); m.startColor = c;
        var sh = swirl.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 2.2f; sh.rotation = Vector3.zero;
        var em = swirl.emission; em.rateOverTime = 60f;
        swirl.Play();
        var l = new GameObject("PortalLight").AddComponent<Light>();
        l.transform.SetParent(portal, false); l.transform.localPosition = Vector3.up * 2.4f + Vector3.back;
        l.type = LightType.Point; l.color = c; l.range = 14f; l.intensity = 8f;
        FX.SummonFX(portal.position);
        portalOpen = true;
    }

    // Барьер поперёк пути на заданной дистанции (сама блокировка — через min/maxProgress в Constrain)
    GameObject MakeBarrier(float dist)
    {
        var go = new GameObject("Barrier") { layer = 2 };
        Vector3 pos = PointAt(dist, out var tan);
        go.transform.SetPositionAndRotation(new Vector3(pos.x, path[0].y, pos.z), Quaternion.LookRotation(tan));
        float w = pathHalfWidth * 2f + 1f;
        Color c = new(0.6f, 0.2f, 1f, 0.9f);
        FX.QuadObject("Wall", go.transform.position + Vector3.up * 3.5f, go.transform.rotation * Quaternion.Euler(-90f, 0f, 0f), new Vector3(w, 1f, 7f), FX.FXMat(true, FX.Tex.Wall, 2.5f), c, go.transform);
        var ps = FX.MakePS("Sparks", go.transform.position, go.transform.rotation, go.transform, FX.FXMat(true, FX.Tex.Dot, 3f), true);
        var m = ps.main; m.startLifetime = 1.5f; m.startSpeed = 0f; m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.15f); m.startColor = c; m.gravityModifier = -0.3f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(w, 0.5f, 0.3f);
        var em = ps.emission; em.rateOverTime = 50f;
        ps.Play();
        SoundBank.Play("barrier", 0.7f);
        return go;
    }

    void RemoveBarrier(GameObject b)
    {
        if (!b) return;
        FX.Burst(b.transform.position + Vector3.up * 2f, new Color(0.6f, 0.3f, 1f), 50, 6f, 0.2f, 1f, 0f, true, pathHalfWidth);
        SoundBank.Play("barrier", 0.7f, 0.7f);
        Destroy(b);
    }
}
