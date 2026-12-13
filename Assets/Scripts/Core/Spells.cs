using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// Магические снаряды: огненный шар (игрок, маги, босс-шаман и его тень) и метеор.
/// Снаряд летит без физики, проверяет попадание по реестру Health и взрывается с уроном по области.
public class Spells : MonoBehaviour
{
    static Spells inst;
    static Spells I { get { if (!inst) inst = new GameObject("[Spells]").AddComponent<Spells>(); return inst; } }
    static Mesh sphere;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; }

    /// Огненный шар. homing — цель для лёгкого самонаведения (может быть null).
    public static void Fireball(Vector3 from, Vector3 dir, Team team, float damage, float splash, Color c,
                                float speed = 22f, Health homing = null, float size = 1f, float range = 36f)
        => I.StartCoroutine(I.FireballRoutine(from, dir, team, damage, splash, c, speed, homing, size, range));

    /// Метеор: предупреждающий круг, затем падение с неба и взрыв.
    public static void Meteor(Vector3 at, Team team, float damage, float radius, Color c, float delay = 1.1f)
        => I.StartCoroutine(I.MeteorRoutine(at, team, damage, radius, c, delay));

    static MeshRenderer Core(Vector3 pos, float size, Color c)
    {
        if (!sphere)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }
        var go = new GameObject("FireballCore");
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * 0.38f * size;
        go.AddComponent<MeshFilter>().sharedMesh = sphere;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = FX.Glow(Color.Lerp(c, Color.white, 0.35f), 6f);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    IEnumerator FireballRoutine(Vector3 from, Vector3 dir, Team team, float dmg, float splash, Color c,
                                float speed, Health homing, float size, float range)
    {
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
        var core = Core(from, size, c);
        var t = core.transform;
        // огненный хвост
        var trail = FX.MakePS("FireTrail", from, Quaternion.identity, t, FX.FXMat(true, FX.Tex.Dot, 3f), true);
        var m = trail.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.35f * size, 0.75f * size);
        m.startColor = c;
        var em = trail.emission; em.rateOverTime = 60f;
        trail.Play();
        var smoke = FX.MakePS("FireSmoke", from, Quaternion.identity, t, FX.FXMat(false, FX.Tex.Smoke), true);
        m = smoke.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        m.startSpeed = 0.3f;
        m.startSize = new ParticleSystem.MinMaxCurve(0.3f * size, 0.6f * size);
        m.startColor = new Color(0.08f, 0.04f, 0.03f, 0.5f);
        em = smoke.emission; em.rateOverTime = 18f;
        smoke.Play();
        if (!Perf.Mobile)
        {
            var light = core.gameObject.AddComponent<Light>();
            light.type = LightType.Point; light.color = c; light.range = 6f * size; light.intensity = 5f; light.shadows = LightShadows.None;
        }
        else { em = trail.emission; em.rateOverTime = 35f; em = smoke.emission; em.rateOverTime = 8f; }

        float travelled = 0f;
        Vector3 hitPos = from;
        bool done = false;
        while (!done && travelled < range && t)
        {
            float dt = Time.deltaTime;
            if (homing && !homing.IsDead)
            {
                Vector3 want = (homing.Center - t.position).normalized;
                dir = Vector3.RotateTowards(dir, want, 2.2f * dt, 0f);
            }
            Vector3 p = t.position;
            float step = speed * dt;
            foreach (var h in Health.All)
            {
                if (h.team == team || h.IsDead) continue;
                if (p.y < h.transform.position.y - 0.5f || p.y > h.transform.position.y + h.height + 0.6f) continue;
                Vector3 d = h.transform.position - p; d.y = 0f;
                if (d.magnitude < h.radius + 0.4f * size) { hitPos = p; done = true; break; }
            }
            if (!done && Physics.Raycast(p, dir, out var hit, step + 0.1f, ~(1 << 2), QueryTriggerInteraction.Ignore) && !hit.collider.GetComponentInParent<Health>())
            { hitPos = hit.point; done = true; }
            if (!done)
            {
                t.position = p + dir * step;
                t.localScale = Vector3.one * 0.38f * size * (1f + 0.12f * Mathf.Sin(Time.time * 40f));
                travelled += step;
                hitPos = t.position;
            }
            yield return null;
        }
        if (t)
        {
            trail.transform.SetParent(null, true); smoke.transform.SetParent(null, true);
            trail.Stop(true, ParticleSystemStopBehavior.StopEmitting); smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(trail.gameObject, 0.8f); Destroy(smoke.gameObject, 1f);
            Destroy(t.gameObject);
        }
        Explode(hitPos, team, dmg, splash, c, size);
    }

    static void Explode(Vector3 pos, Team team, float dmg, float radius, Color c, float size)
    {
        Health.DealArea(pos, Vector3.forward, radius, 360f, team, dmg, c);
        FX.Burst(pos, c, 26, 7f * size, 0.32f * size, 0.5f, 0.5f, true, 0.25f);
        FX.Burst(pos, new Color(1f, 0.85f, 0.4f), 10, 4f, 0.6f * size, 0.25f, 0f, true, 0.1f);
        FX.Burst(pos, new Color(0.1f, 0.05f, 0.04f, 0.65f), 8, 1.8f, 1.1f * size, 0.9f, -0.2f, false, 0.3f);
        Vector3 ground = new(pos.x, 0.02f, pos.z);
        FX.Shockwave(ground, radius * 2f, c);
        FX.Flash(pos, c, 8f, 7f * size, 0.3f);
        FX.Shake(0.12f * size);
        SoundBank.Play("explode", 0.5f, Random.Range(0.9f, 1.1f));
    }

    IEnumerator MeteorRoutine(Vector3 at, Team team, float dmg, float radius, Color c, float delay)
    {
        at.y = 0.02f;
        FX.Telegraph(at, radius, delay);
        float fall = 0.35f;
        yield return new WaitForSeconds(Mathf.Max(0f, delay - fall));
        Vector3 start = at + new Vector3(Random.Range(-3f, 3f), 18f, Random.Range(-3f, 3f));
        var core = Core(start, 2.2f, c);
        var trail = FX.MakePS("MeteorTrail", start, Quaternion.identity, core.transform, FX.FXMat(true, FX.Tex.Dot, 3f), true);
        var m = trail.main; m.startLifetime = 0.3f; m.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.4f); m.startColor = c;
        var em = trail.emission; em.rateOverTime = 90f;
        trail.Play();
        float t = 0f;
        while (t < fall && core)
        {
            t += Time.deltaTime;
            core.transform.position = Vector3.Lerp(start, at, t / fall);
            yield return null;
        }
        if (core)
        {
            trail.transform.SetParent(null, true);
            trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(trail.gameObject, 0.6f);
            Destroy(core.gameObject);
        }
        Explode(at + Vector3.up * 0.3f, team, dmg, radius, c, 1.8f);
        FX.Shake(0.25f);
    }
}
