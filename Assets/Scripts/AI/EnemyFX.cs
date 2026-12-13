using UnityEngine;

/// Эффекты только для врагов. Собраны из готовых материалов FX, поэтому новых ассетов нет.
public static class EnemyFX
{
    /// Красный «!» над головой, когда враг замечает игрока.
    public static void Alert(Transform owner, float height)
    {
        Color c = new(1f, 0.25f, 0.1f);
        float size = Mathf.Max(1f, height / 1.8f);
        Vector3 top = Vector3.up * (height + 0.55f * size);
        Sprite("AlertBar", owner, top + Vector3.up * 0.22f * size, new Vector2(0.34f, 0.85f) * size, c, 0.9f);
        Sprite("AlertDot", owner, top - Vector3.up * 0.2f * size, new Vector2(0.36f, 0.36f) * size, c, 0.9f);
    }

    /// Блик на оружии в начале замаха — игрок видит, что сейчас будет удар.
    public static void WindUp(Transform hand, Color c, float scale, float life)
    {
        Sprite("WindUpGlint", hand, Vector3.zero, new Vector2(1.1f, 0.14f) * scale, c, life, 0.2f);
        Sprite("WindUpCore", hand, Vector3.zero, new Vector2(0.35f, 0.35f) * scale, c, life, 0.2f);
    }

    /// Огненный шар «набирается» в руке мага перед выстрелом.
    public static void ChargeOrb(Transform hand, Color c, float scale, float time)
    {
        Sprite("ChargeGlow", hand, Vector3.zero, Vector2.one * 1.1f * scale, c, time, 0.1f).GrowTime = time;
        Sprite("ChargeCore", hand, Vector3.zero, Vector2.one * 0.45f * scale, Color.Lerp(c, Color.white, 0.6f), time, 0.1f).GrowTime = time;
    }

    /// Постоянная красная аура босса в ярости. Дочерний объект — гаснет сама, когда босс умирает.
    public static void RageAura(Transform boss, float scale)
    {
        var ps = FX.MakePS("RageAura", boss.position, Quaternion.Euler(-90f, 0f, 0f), boss, FX.FXMat(true, FX.Tex.Dot, 3f), true);
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1f * scale, 2.2f * scale);
        m.startSize = new ParticleSystem.MinMaxCurve(0.06f * scale, 0.18f * scale);
        m.startColor = new Color(1f, 0.18f, 0.05f);
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 6f; sh.radius = 0.5f * scale;
        var em = ps.emission; em.rateOverTime = Perf.Mobile ? 18f : 35f;
        ps.Play();
    }

    static Mesh cube;

    /// Каменные шипы вырастают из земли там, куда босс ударил (Slam).
    public static void GroundSpikes(Vector3 center, float radius, Color c)
    {
        if (!cube)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
        }
        var mat = FX.Lit(new Color(0.09f, 0.075f, 0.07f), 0.1f, 0f, c * 0.07f);
        int count = Perf.Mobile ? 9 : 14;
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 360f / count + Random.Range(-10f, 10f), 0f) * Vector3.forward;
            var go = new GameObject("GroundSpike");
            go.transform.position = center + dir * radius * Random.Range(0.45f, 0.85f);
            go.transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(28f, 45f, 0f);   // наклон наружу
            go.AddComponent<MeshFilter>().sharedMesh = cube;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<GroundSpike>().Init(new Vector3(0.35f, Random.Range(1f, 2f), 0.35f));
        }
    }

    /// Светящийся квадрат, который всегда повёрнут к камере и исчезает через life секунд.
    static EnemySprite Sprite(string name, Transform follow, Vector3 offset, Vector2 size, Color c, float life, float growFrom = 1.8f)
    {
        var mr = FX.QuadObject(name, follow.position + offset, Quaternion.identity, Vector3.one, FX.FXMat(true, FX.Tex.Dot, 3f), c);
        var s = mr.gameObject.AddComponent<EnemySprite>();
        s.Init(follow, offset, size, life, growFrom);
        return s;
    }
}

/// Движение спрайта эффекта: следует за владельцем, смотрит в камеру, меняет размер.
public class EnemySprite : MonoBehaviour
{
    Transform follow;
    Vector3 offset;
    Vector2 size;
    float life, growFrom, t;
    public float GrowTime { get; set; } = 0.18f;

    public void Init(Transform follow, Vector3 offset, Vector2 size, float life, float growFrom)
    {
        this.follow = follow; this.offset = offset; this.size = size; this.life = life; this.growFrom = growFrom;
    }

    void LateUpdate()
    {
        t += Time.deltaTime;
        if (t >= life || !follow) { Destroy(gameObject); return; }
        float k = Mathf.Lerp(growFrom, 1f, Mathf.Clamp01(t / GrowTime));
        transform.position = follow.position + offset;
        var cam = Camera.main;
        // FX.Quad лежит в плоскости XZ, поэтому поворачиваем его на -90° по X лицом к камере
        if (cam) transform.rotation = cam.transform.rotation * Quaternion.Euler(-90f, 0f, 0f);
        transform.localScale = new Vector3(size.x * k, 1f, size.y * k);
    }
}

/// Шип быстро вырастает, стоит и уходит обратно под землю.
public class GroundSpike : MonoBehaviour
{
    const float Rise = 0.12f, Hold = 0.6f, Sink = 0.4f;
    Vector3 size;
    float t;

    public void Init(Vector3 s) { size = s; transform.localScale = Vector3.zero; }

    void Update()
    {
        t += Time.deltaTime;
        if (t >= Rise + Hold + Sink) { Destroy(gameObject); return; }
        float k = t < Rise ? t / Rise : t < Rise + Hold ? 1f : 1f - (t - Rise - Hold) / Sink;
        transform.localScale = new Vector3(size.x, size.y * k, size.z);
    }
}
