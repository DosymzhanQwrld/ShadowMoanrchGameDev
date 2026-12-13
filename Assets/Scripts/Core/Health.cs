using System;
using System.Collections.Generic;
using UnityEngine;

public enum Team { Player, Enemy }

/// Здоровье + общий реестр всех живых юнитов (без физики и слоёв).
public class Health : MonoBehaviour
{
    public static readonly List<Health> All = new();
    public static event Action<Health, float> AnyDamaged;
    public static event Action<Health> AnyDied;
    static readonly List<Health> tmp = new();

    public Team team = Team.Enemy;
    public float max = 100f;
    public bool isBoss;
    public float height = 1.8f, radius = 0.4f;
    [NonSerialized] public float invulnerableUntil;

    public float Current { get; private set; }
    public bool IsDead => Current <= 0f;
    public float Percent => max > 0f ? Current / max : 0f;
    public Vector3 Center => transform.position + Vector3.up * (height * 0.55f);

    public event Action<float, Vector3> Damaged;
    public event Action Died;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); AnyDamaged = null; AnyDied = null; }

    void Awake() { Current = max; }
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public void Init(float maxHp, Team t) { max = maxHp; Current = maxHp; team = t; }

    public bool TakeDamage(float amount, Vector3 source)
    {
        if (IsDead || amount <= 0f || Time.time < invulnerableUntil) return false;
        Current = Mathf.Max(0f, Current - amount);
        Damaged?.Invoke(amount, source);
        AnyDamaged?.Invoke(this, amount);
        if (Current <= 0f) { Died?.Invoke(); AnyDied?.Invoke(this); }
        return true;
    }

    public void Kill(Vector3 source) { invulnerableUntil = 0f; TakeDamage(Current + 1f, source); }
    public void Heal(float amount) { if (!IsDead) Current = Mathf.Min(max, Current + amount); }

    public event Action Revived;
    /// Воскрешение с полным здоровьем и неуязвимостью на invuln секунд.
    public void Revive(float invuln = 3f) { Current = max; invulnerableUntil = Time.time + invuln; Revived?.Invoke(); }

    public static Health Nearest(Vector3 pos, Team notTeam, float maxDist)
    {
        Health best = null; float bd = maxDist * maxDist;
        foreach (var h in All)
        {
            if (h.team == notTeam || h.IsDead) continue;
            float d = (h.transform.position - pos).sqrMagnitude;
            if (d < bd) { bd = d; best = h; }
        }
        return best;
    }

    public static int CountAlive(Team team)
    {
        int n = 0;
        foreach (var h in All) if (h.team == team && !h.IsDead) n++;
        return n;
    }

    /// Урон по дуге перед атакующим. Возвращает количество попаданий.
    public static int DealArea(Vector3 origin, Vector3 forward, float range, float arcDeg, Team attacker,
                               float damage, Color fxColor)
    {
        int hits = 0;
        forward.y = 0f; forward.Normalize();
        tmp.Clear(); tmp.AddRange(All);
        foreach (var h in tmp)
        {
            if (!h || h.team == attacker || h.IsDead) continue;
            Vector3 to = h.transform.position - origin;
            if (Mathf.Abs(to.y) > h.height + 1.5f) continue;
            to.y = 0f;
            if (to.magnitude - h.radius > range) continue;
            if (arcDeg < 359f && to.sqrMagnitude > 0.25f && Vector3.Angle(forward, to) > arcDeg * 0.5f) continue;
            if (h.TakeDamage(damage * UnityEngine.Random.Range(0.9f, 1.1f), origin))
            {
                hits++;
                FX.HitSpark(h.Center, fxColor);
            }
        }
        return hits;
    }
}
