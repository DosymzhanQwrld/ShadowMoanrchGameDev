using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// Все визуальные эффекты игры: материалы, частицы, вспышки, молнии, тряска камеры, слоу-мо.
/// Создаётся автоматически при первом обращении.
public class FX : MonoBehaviour
{
    static FX inst;
    static FX I { get { if (!inst) inst = new GameObject("[FX]").AddComponent<FX>(); return inst; } }

    // ================= ВРЕМЯ / КАМЕРА =================
    public static bool Paused { get; private set; }
    public static float Trauma;
    static float hitStopUntil, slowUntil, slowScale = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; litCache.Clear(); fxCache.Clear(); ResetTime(); }

    public static void ResetTime()
    {
        Paused = false; Trauma = 0f; hitStopUntil = slowUntil = 0f; slowScale = 1f; Time.timeScale = 1f; Perf.ActiveFxLights = 0;
    }
    public static void SetPaused(bool p) { Paused = p; Time.timeScale = p ? 0f : 1f; _ = I; }
    public static void Shake(float amount) => Trauma = Mathf.Min(1f, Trauma + amount);
    public static void HitStop(float d) { _ = I; hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + d); }
    public static void SlowMo(float scale, float d) { _ = I; slowScale = scale; slowUntil = Time.unscaledTime + d; }

    // ================= ПУЛЫ =================
    ComponentPool<ParticleSystem> burstPool;
    DelayedReleases<ParticleSystem> burstReleases;
    ComponentPool<Light> lightPool;
    ComponentPool<MeshRenderer> decalPool;

    /// Статистика пулов для FPS-счётчика и Profiler (создано / переиспользовано).
    public static int PoolCreated => inst ? inst.burstPool.Created + inst.lightPool.Created + inst.decalPool.Created : 0;
    public static int PoolReused => inst ? inst.burstPool.Reused + inst.lightPool.Reused + inst.decalPool.Reused : 0;

    void Awake()
    {
        var root = new GameObject("[Pool]").transform;
        root.SetParent(transform, false);
        burstPool = new ComponentPool<ParticleSystem>(root, () => MakePS("Burst", Vector3.zero, Quaternion.identity, root, null, false));
        burstReleases = new DelayedReleases<ParticleSystem>(burstPool);
        lightPool = new ComponentPool<Light>(root, () =>
        {
            var go = new GameObject("Flash");
            go.transform.SetParent(root, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.shadows = LightShadows.None;
            return l;
        });
        decalPool = new ComponentPool<MeshRenderer>(root, () => QuadObject("Decal", Vector3.zero, Quaternion.identity, Vector3.one, null, Color.white, root));
    }

    void Update()
    {
        burstReleases.Tick();
        float ts = Paused ? 0f : Time.unscaledTime < hitStopUntil ? 0.05f : Time.unscaledTime < slowUntil ? slowScale : 1f;
        if (!Mathf.Approximately(Time.timeScale, ts)) Time.timeScale = ts;
    }

    // ================= МАТЕРИАЛЫ =================
    static Material litTemplate;
    static readonly Dictionary<string, Material> litCache = new();
    static readonly Dictionary<string, Material> fxCache = new();
    static MaterialPropertyBlock mpb;

    public static Material Lit(Color c, float smooth = 0.3f, float metal = 0f, Color emission = default)
    {
        string key = $"{c}|{smooth}|{metal}|{emission}";
        if (litCache.TryGetValue(key, out var m) && m) return m;
        if (!litTemplate) litTemplate = Resources.Load<Material>("SM/M_LitTemplate");
        m = litTemplate ? new Material(litTemplate) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        litCache[key] = m;
        return m;
    }

    public static Material Glow(Color c, float intensity = 4f) => Lit(c * 0.25f, 0.5f, 0f, c * intensity);

    public enum Tex { Dot, Ring, Smoke, Beam, Wall }
    static readonly Dictionary<Tex, Texture2D> texCache = new();

    static Texture2D GetTex(Tex k)
    {
        if (texCache.TryGetValue(k, out var t) && t) return t;
        t = k switch
        {
            Tex.Ring => MakeTex(128, (u, v) => { float r = Mathf.Sqrt(u * u + v * v); return Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.09f, 2f)) + Mathf.Clamp01(0.78f - r) * 0.25f; }),
            Tex.Smoke => MakeTex(64, (u, v) => { float r = Mathf.Sqrt(u * u + v * v); return Mathf.Pow(Mathf.Clamp01(1f - r), 1.5f) * (0.55f + 0.45f * Mathf.PerlinNoise(u * 3f + 7f, v * 3f + 3f)); }),
            Tex.Beam => MakeTex(32, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v)), 1.6f)),
            Tex.Wall => MakeTex(64, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - (v + 1f) * 0.5f), 1.3f) * (1f - Mathf.Pow(Mathf.Abs(u), 8f)) * 0.9f + 0.1f * (1f - Mathf.Pow(Mathf.Abs(u), 8f))),
            _ => MakeTex(64, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2f)),
        };
        texCache[k] = t;
        return t;
    }

    static Texture2D MakeTex(int n, System.Func<float, float, float> f)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "fx" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(f(u, v)) * 255f));
            }
        t.SetPixels32(px);
        t.Apply();
        return t;
    }

    /// Материал для частиц/декалей. additive=true — светящийся, false — дым. hdr — яркость (для Bloom).
    public static Material FXMat(bool additive, Tex tex = Tex.Dot, float hdr = 1f)
    {
        string key = $"{additive}{tex}{hdr}";
        if (fxCache.TryGetValue(key, out var m) && m) return m;
        var src = Resources.Load<Material>(additive ? "SM/M_FXAdd" : "SM/M_FXAlpha");
        m = src ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        m.SetTexture("_BaseMap", GetTex(tex));
        m.SetColor("_BaseColor", new Color(hdr, hdr, hdr, 1f));
        fxCache[key] = m;
        return m;
    }

    static Mesh quad;
    public static Mesh Quad
    {
        get
        {
            if (quad) return quad;
            quad = new Mesh { name = "FXQuad" };
            quad.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f), new Vector3(.5f, 0, .5f), new Vector3(-.5f, 0, .5f) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            return quad;
        }
    }

    public static void SetColor(Renderer r, Color c)
    {
        mpb ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(mpb);
        mpb.SetColor("_BaseColor", c);
        r.SetPropertyBlock(mpb);
    }

    public static MeshRenderer QuadObject(string name, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, Color color, Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = scale;
        if (parent) go.transform.SetParent(parent, true);
        go.AddComponent<MeshFilter>().sharedMesh = Quad;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        SetColor(mr, color);
        return mr;
    }

    // ================= ЧАСТИЦЫ =================
    public static ParticleSystem MakePS(string name, Vector3 pos, Quaternion rot, Transform parent, Material mat, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetPositionAndRotation(pos, rot);
        if (parent) go.transform.SetParent(parent, true);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = loop;
        main.playOnAwake = false;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 600;
        var em = ps.emission; em.rateOverTime = 0f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.1f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static readonly ParticleSystem.Burst[] burstBuf = new ParticleSystem.Burst[1];

    public static ParticleSystem Burst(Vector3 pos, Color c, int count, float speed, float size, float life,
                                       float gravity = 0f, bool additive = true, float radius = 0.2f)
    {
        var mat = additive ? FXMat(true, Tex.Dot, 3f) : FXMat(false, Tex.Smoke);
        ParticleSystem ps;
        bool pooled = Perf.Pooling;
        if (pooled)
        {
            ps = I.burstPool.Get();
            ps.transform.SetPositionAndRotation(pos, Quaternion.identity);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // duration можно менять только у остановленной системы
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.renderMode = ParticleSystemRenderMode.Billboard; // HitSpark мог переключить на Stretch
        }
        else ps = MakePS("Burst", pos, Quaternion.identity, null, mat, false);
        var main = ps.main;
        main.duration = 0.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.startColor = c;
        main.gravityModifier = gravity;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var sh = ps.shape; sh.radius = Mathf.Max(0.01f, radius);
        burstBuf[0] = new ParticleSystem.Burst(0f, (short)Perf.Count(count));
        var em = ps.emission; em.SetBursts(burstBuf); // без new[] каждый вызов — меньше мусора для GC
        ps.Play();
        if (pooled) I.burstReleases.Add(ps, life + 0.6f);
        else Destroy(ps.gameObject, life + 0.6f);
        return ps;
    }

    public static void HitSpark(Vector3 pos, Color c)
    {
        var ps = Burst(pos, c, 14, 11f, 0.14f, 0.35f, 1.5f, true, 0.1f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.05f; r.lengthScale = 1.2f;
        Burst(pos, Color.Lerp(c, Color.white, 0.5f), 1, 0f, 1.6f, 0.12f, 0f, true, 0f);
    }

    public static void Death(Vector3 pos, Color glow, float scale)
    {
        Burst(pos, new Color(0.06f, 0.02f, 0.06f, 0.85f), 18, 2.5f * scale, 1.4f * scale, 1.2f, -0.15f, false, 0.4f * scale);
        Burst(pos, glow, 30, 6f * scale, 0.22f * scale, 1.0f, -0.4f, true, 0.3f * scale);
        Flash(pos, glow, 6f, 6f * scale, 0.35f);
    }

    public static void ShadowPuff(Vector3 pos)
    {
        Burst(pos + Vector3.up, new Color(0.02f, 0.01f, 0.05f, 0.9f), 14, 2.5f, 1.3f, 0.8f, -0.2f, false, 0.4f);
        Burst(pos + Vector3.up, new Color(0.35f, 0.4f, 1f), 18, 5f, 0.18f, 0.6f, -0.5f, true, 0.3f);
    }

    public static GameObject Decal(Vector3 pos, Quaternion rot, Vector3 scale, Color c, Tex tex, float life, float growFrom, bool fade)
    {
        MeshRenderer r;
        if (Perf.Pooling)
        {
            r = I.decalPool.Get();
            r.transform.SetPositionAndRotation(pos + Vector3.up * 0.06f, rot);
            r.transform.localScale = scale * growFrom;
            r.sharedMaterial = FXMat(true, tex, 2f);
            SetColor(r, c);
        }
        else r = QuadObject("Decal", pos + Vector3.up * 0.06f, rot, scale * growFrom, FXMat(true, tex, 2f), c);
        I.StartCoroutine(I.DecalRoutine(r, scale, growFrom, c, life, fade));
        return r.gameObject;
    }

    IEnumerator DecalRoutine(MeshRenderer r, Vector3 scale, float from, Color c, float life, bool fade)
    {
        float t = 0f;
        while (t < life)
        {
            if (!r) yield break;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / life);
            r.transform.localScale = scale * Mathf.Lerp(from, 1f, 1f - (1f - k) * (1f - k));
            Color cc = c;
            cc.a *= fade ? (1f - k) : (0.6f + 0.4f * Mathf.Sin(t * 20f));
            SetColor(r, cc);
            yield return null;
        }
        if (r) decalPool.Release(r);
    }

    public static void Shockwave(Vector3 pos, float size, Color c)
    {
        Decal(pos, Quaternion.identity, Vector3.one * size, c, Tex.Ring, 0.45f, 0.1f, true);
        Burst(pos + Vector3.up * 0.3f, new Color(0.25f, 0.22f, 0.2f, 0.5f), 12, size * 0.8f, size * 0.25f, 0.8f, 0f, false, size * 0.15f);
    }

    public static GameObject Telegraph(Vector3 pos, float radius, float time)
    {
        var root = Decal(pos, Quaternion.identity, Vector3.one * radius * 2f, new Color(1f, 0.1f, 0.05f, 0.55f), Tex.Dot, time, 0.15f, false);
        Decal(pos, Quaternion.identity, Vector3.one * radius * 2.1f, new Color(1f, 0.2f, 0.1f, 0.9f), Tex.Ring, time, 1f, false);
        return root;
    }

    public static void Flash(Vector3 pos, Color c, float intensity, float range, float dur)
    {
        if (Perf.ActiveFxLights >= Perf.MaxFxLights) return; // на телефоне ограничиваем число динамических источников
        Perf.ActiveFxLights++;
        var l = I.lightPool.Get();
        l.transform.position = pos;
        l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
        I.StartCoroutine(I.FlashRoutine(l, intensity, dur));
    }

    IEnumerator FlashRoutine(Light l, float i0, float dur)
    {
        float t = 0f;
        while (t < dur && l) { t += Time.deltaTime; l.intensity = i0 * (1f - t / dur); yield return null; }
        Perf.ActiveFxLights = Mathf.Max(0, Perf.ActiveFxLights - 1);
        if (l) lightPool.Release(l);
    }

    public static void Lightning(Vector3 a, Vector3 b, Color c, float width = 0.6f, bool sound = true)
    {
        var go = new GameObject("Bolt");
        var lr = go.AddComponent<LineRenderer>();
        const int n = 18;
        lr.positionCount = n;
        lr.widthMultiplier = width;
        lr.sharedMaterial = FXMat(true, Tex.Beam, 4f);
        lr.startColor = c; lr.endColor = c;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        Vector3 dir = (b - a).normalized;
        Vector3 p1 = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        Vector3 p2 = Vector3.Cross(dir, p1);
        float len = Vector3.Distance(a, b);
        for (int i = 0; i < n; i++)
        {
            float t = i / (n - 1f);
            float j = (i == 0 || i == n - 1) ? 0f : len * 0.045f;
            lr.SetPosition(i, Vector3.Lerp(a, b, t) + (p1 * Random.Range(-1f, 1f) + p2 * Random.Range(-1f, 1f)) * j);
        }
        Flash(b + Vector3.up * 3f, c, 10f, Mathf.Max(30f, len), 0.3f);
        I.StartCoroutine(I.BoltRoutine(lr));
        if (sound) SoundBank.Play("thunder", 0.55f, Random.Range(0.8f, 1.15f));
    }

    IEnumerator BoltRoutine(LineRenderer lr)
    {
        float t = 0f;
        while (t < 0.28f && lr)
        {
            t += Time.deltaTime;
            lr.enabled = Random.value > 0.25f;
            lr.widthMultiplier *= 0.93f;
            yield return null;
        }
        if (lr) Destroy(lr.gameObject);
    }

    public static void SpawnPortal(Vector3 pos, float scale = 1f)
    {
        Decal(pos, Quaternion.identity, Vector3.one * 3.2f * scale, new Color(0.9f, 0.05f, 0.05f, 0.9f), Tex.Dot, 1.6f, 0.1f, true);
        Decal(pos, Quaternion.identity, Vector3.one * 3.6f * scale, new Color(1f, 0.2f, 0.1f, 1f), Tex.Ring, 1.2f, 0.2f, true);
        var ps = MakePS("SpawnSmoke", pos, Quaternion.Euler(-90, 0, 0), null, FXMat(false, Tex.Smoke), false);
        var main = ps.main; main.duration = 0.8f; main.startLifetime = 1.2f; main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f * scale, 1.6f * scale); main.startColor = new Color(0.08f, 0.01f, 0.02f, 0.8f);
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 10f; sh.radius = 0.8f * scale;
        var em = ps.emission; em.rateOverTime = 40f;
        ps.Play(); Destroy(ps.gameObject, 2.5f);
        Burst(pos + Vector3.up * 0.5f, new Color(1f, 0.25f, 0.1f), 25, 4f, 0.2f, 0.9f, -0.6f, true, 0.6f * scale);
        SoundBank.Play("spawn", 0.5f, Random.Range(0.9f, 1.1f));
    }

    static readonly Color AriseColor = new(0.45f, 0.2f, 1f);

    public static void Arise(Vector3 pos, float scale)
    {
        Decal(pos, Quaternion.identity, Vector3.one * 10f * scale, new Color(0.25f, 0.05f, 0.6f, 0.9f), Tex.Dot, 4.5f, 0.05f, true);
        Decal(pos, Quaternion.identity, Vector3.one * 14f * scale, AriseColor, Tex.Ring, 1.6f, 0.1f, true);
        Decal(pos, Quaternion.identity, Vector3.one * 7f * scale, new Color(0.3f, 0.5f, 1f), Tex.Ring, 3.5f, 0.02f, true);

        var col = MakePS("AriseColumn", pos, Quaternion.Euler(-90, 0, 0), null, FXMat(true, Tex.Dot, 3f), false);
        var m = col.main; m.duration = 2.6f; m.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(5f, 14f); m.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
        m.startColor = new ParticleSystem.MinMaxGradient(AriseColor, new Color(0.3f, 0.6f, 1f));
        var sh = col.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 4f; sh.radius = 1.6f * scale;
        var em = col.emission; em.rateOverTime = 160f;
        col.Play(); Destroy(col.gameObject, 5f);

        var smoke = MakePS("AriseSmoke", pos, Quaternion.Euler(-90, 0, 0), null, FXMat(false, Tex.Smoke), false);
        m = smoke.main; m.duration = 2.6f; m.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f); m.startSize = new ParticleSystem.MinMaxCurve(1.5f * scale, 3f * scale);
        m.startColor = new Color(0.03f, 0.0f, 0.07f, 0.85f);
        sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = 1.8f * scale;
        em = smoke.emission; em.rateOverTime = 70f;
        var szl = smoke.sizeOverLifetime; szl.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        smoke.Play(); Destroy(smoke.gameObject, 6f);

        Flash(pos + Vector3.up * 2f, AriseColor, 40f, 25f, 3f);
        I.StartCoroutine(I.AriseBolts(pos, scale));
        Shake(0.6f);
    }

    IEnumerator AriseBolts(Vector3 pos, float scale)
    {
        for (int i = 0; i < 7; i++)
        {
            Vector2 r = Random.insideUnitCircle * 3f * scale;
            Lightning(pos + new Vector3(r.x, 14f, r.y), pos + new Vector3(r.x * 0.3f, 0.2f, r.y * 0.3f), AriseColor, 0.5f, i % 3 == 0);
            yield return new WaitForSeconds(Random.Range(0.12f, 0.35f));
        }
    }

    public static void SummonFX(Vector3 pos)
    {
        Decal(pos, Quaternion.identity, Vector3.one * 4f, new Color(0.25f, 0.05f, 0.6f, 0.9f), Tex.Dot, 1.6f, 0.1f, true);
        Decal(pos, Quaternion.identity, Vector3.one * 5f, AriseColor, Tex.Ring, 0.8f, 0.1f, true);
        Burst(pos + Vector3.up * 0.5f, AriseColor, 30, 6f, 0.25f, 0.9f, -1.2f, true, 0.6f);
        ShadowPuff(pos);
        Flash(pos + Vector3.up, AriseColor, 8f, 8f, 0.6f);
        SoundBank.Play("summon", 0.7f);
    }

    public static void Victory(Vector3 pos)
    {
        Color gold = new(1f, 0.75f, 0.3f);
        Burst(pos + Vector3.up, gold, 80, 14f, 0.3f, 1.8f, -0.2f, true, 1f);
        Burst(pos + Vector3.up, AriseColor, 60, 9f, 0.35f, 2.2f, -0.4f, true, 1.5f);
        Decal(pos, Quaternion.identity, Vector3.one * 30f, gold, Tex.Ring, 1.2f, 0.05f, true);
        Decal(pos, Quaternion.identity, Vector3.one * 20f, AriseColor, Tex.Ring, 1.8f, 0.05f, true);
        Flash(pos + Vector3.up * 3f, gold, 30f, 40f, 1.5f);
    }

    public static void Projectile(Vector3 from, Vector3 to, float speed, Team team, float dmg, Color c)
        => I.StartCoroutine(I.ProjectileRoutine(from, to, speed, team, dmg, c));

    IEnumerator ProjectileRoutine(Vector3 from, Vector3 to, float speed, Team team, float dmg, Color c)
    {
        var ps = MakePS("Orb", from, Quaternion.identity, null, FXMat(true, Tex.Dot, 3f), true);
        var main = ps.main; main.startLifetime = 0.3f; main.startSpeed = 0.4f; main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.8f); main.startColor = c;
        var em = ps.emission; em.rateOverTime = 70f;
        ps.Play();
        var l = ps.gameObject.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = 5f; l.intensity = 4f;
        Vector3 dir = (to - from).normalized;
        float travelled = 0f; Vector3 hitPos = from; bool done = false;
        while (travelled < 32f && !done && ps)
        {
            Vector3 p = ps.transform.position;
            float step = speed * Time.deltaTime;
            for (int i = 0; i < Health.All.Count; i++)
            {
                var h = Health.All[i];
                if (h.team == team || h.IsDead) continue;
                Vector3 d = h.transform.position - p;
                if (p.y < h.transform.position.y - 0.5f || p.y > h.transform.position.y + h.height + 0.5f) continue;
                d.y = 0f;
                if (d.magnitude < h.radius + 0.45f) { h.TakeDamage(dmg, p); hitPos = p; done = true; break; }
            }
            if (!done && Physics.Raycast(p, dir, out var hit, step + 0.1f, ~(1 << 2), QueryTriggerInteraction.Ignore) && !hit.collider.GetComponentInParent<Health>())
            { hitPos = hit.point; done = true; }
            if (!done) { ps.transform.position = p + dir * step; travelled += step; hitPos = ps.transform.position; }
            yield return null;
        }
        if (ps)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(ps.gameObject, 0.5f);
        }
        Burst(hitPos, c, 20, 5f, 0.3f, 0.5f, 0.5f, true, 0.2f);
        Burst(hitPos, new Color(0.1f, 0.05f, 0.05f, 0.7f), 6, 1.5f, 1f, 0.7f, -0.2f, false, 0.2f);
        Flash(hitPos, c, 6f, 6f, 0.3f);
        SoundBank.Play("explode", 0.45f, Random.Range(0.9f, 1.15f));
    }

    // ================= АМБИЕНТ =================
    public static void Fire(Transform parent, Color c, float size)
    {
        var fire = MakePS("Fire", parent.position, Quaternion.Euler(-90, 0, 0), parent, FXMat(true, Tex.Dot, 2.5f), true);
        var m = fire.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * size, 2.4f * size); m.startSize = new ParticleSystem.MinMaxCurve(0.35f * size, 0.8f * size);
        m.startColor = new ParticleSystem.MinMaxGradient(c, Color.Lerp(c, new Color(1f, 0.9f, 0.4f), 0.6f));
        var sh = fire.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.25f * size;
        var em = fire.emission; em.rateOverTime = 28f;
        fire.Play();

        var smoke = MakePS("Smoke", parent.position + Vector3.up * 0.6f * size, Quaternion.Euler(-90, 0, 0), parent, FXMat(false, Tex.Smoke), true);
        m = smoke.main; m.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f); m.startSize = new ParticleSystem.MinMaxCurve(0.6f * size, 1.4f * size);
        m.startColor = new Color(0.05f, 0.04f, 0.04f, 0.45f);
        sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = 0.2f * size;
        em = smoke.emission; em.rateOverTime = 6f;
        var szl = smoke.sizeOverLifetime; szl.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 1.8f));
        smoke.Play();
    }

    public static void Embers(Transform parent, Color c, Vector3 area, float rate, bool additive = true)
    {
        var ps = MakePS("Embers", parent.position, Quaternion.identity, parent, additive ? FXMat(true, Tex.Dot, 3f) : FXMat(false, Tex.Smoke), true);
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
        m.startSize = additive ? new ParticleSystem.MinMaxCurve(0.05f, 0.14f) : new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        m.startColor = c; m.gravityModifier = additive ? -0.03f : 0f; m.maxParticles = 1500;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = area;
        var em = ps.emission; em.rateOverTime = rate;
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.3f;
        var szl = ps.sizeOverLifetime; szl.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 1f));
        ps.Play();
        ps.Simulate(6f, true, true);
        ps.Play();
    }
}
