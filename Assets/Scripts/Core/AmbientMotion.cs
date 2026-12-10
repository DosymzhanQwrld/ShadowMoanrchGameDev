using UnityEngine;

/// Оживление окружения: парящие камни, вращение, мерцание огня, молнии, угольки, пыль.
public class AmbientMotion : MonoBehaviour
{
    public enum Mode { Float, Spin, Flicker, Lightning, Fire, Embers, Dust }

    public Mode mode = Mode.Float;
    public float amplitude = 0.6f, speed = 0.5f;
    public Vector3 axis = Vector3.up;
    public Color color = new(1f, 0.45f, 0.15f);
    public float size = 1f;
    public Vector3 area = new(60f, 30f, 60f);

    Vector3 basePos;
    float seed, baseIntensity, nextBolt;
    Light lt;

    public AmbientMotion Configure(Mode m, float spd, Vector3 ax)
    {
        mode = m; speed = spd; axis = ax;
        return this;
    }

    void Start()
    {
        basePos = transform.localPosition;
        seed = Random.value * 100f;
        lt = GetComponent<Light>();
        switch (mode)
        {
            case Mode.Fire:
                FX.Fire(transform, color, size);
                if (!lt)
                {
                    var go = new GameObject("FireLight");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = Vector3.up * 0.8f * size;
                    lt = go.AddComponent<Light>();
                    lt.type = LightType.Point; lt.color = color; lt.range = 9f * size; lt.intensity = 3f * size; lt.shadows = LightShadows.None;
                }
                break;
            case Mode.Embers: FX.Embers(transform, color, area, area.x * area.z * 0.006f); break;
            case Mode.Dust: FX.Embers(transform, color, area, area.x * area.z * 0.002f, false); break;
        }
        if (lt) baseIntensity = lt.intensity;
        nextBolt = Time.time + Random.Range(1f, 4f);
    }

    void Update()
    {
        float t = Time.time * speed + seed;
        switch (mode)
        {
            case Mode.Float:
                transform.localPosition = basePos + Vector3.up * Mathf.Sin(t) * amplitude;
                transform.Rotate(axis, speed * 6f * Time.deltaTime, Space.World);
                break;
            case Mode.Spin:
                transform.Rotate(axis, speed * Time.deltaTime, Space.Self);
                break;
            case Mode.Flicker:
            case Mode.Fire:
                if (lt) lt.intensity = baseIntensity * (0.7f + 0.6f * Mathf.PerlinNoise(Time.time * 6f, seed));
                break;
            case Mode.Lightning:
                if (Time.time >= nextBolt)
                {
                    nextBolt = Time.time + Random.Range(2.5f, 7f);
                    Vector3 c = transform.position + new Vector3(Random.Range(-area.x, area.x), 0f, Random.Range(-area.z, area.z)) * 0.5f;
                    FX.Lightning(c + Vector3.up * area.y, c + new Vector3(Random.Range(-8f, 8f), -area.y * 0.6f, Random.Range(-8f, 8f)), color, 1.2f);
                }
                break;
        }
    }
}
