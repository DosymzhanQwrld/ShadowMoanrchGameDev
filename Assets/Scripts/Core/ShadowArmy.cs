using System.Collections.Generic;
using UnityEngine;

/// Армия теней: извлечённые тени сохраняются между подземельями (PlayerPrefs),
/// призываются клавишами 1-3 / R, после смерти перезаряжаются 15 секунд.
public static class ShadowArmy
{
    public const float Cooldown = 15f;
    public const int MaxSlots = 3;
    const string Key = "SM_Shadows";

    public class Slot
    {
        public UnitDef def;
        public UnitAI active;
        public float readyAt;
        public bool IsActive => active && !active.Health.IsDead;
        public bool Ready => !IsActive && Time.time >= readyAt;
        public float CooldownLeft => Mathf.Max(0f, readyAt - Time.time);
    }

    static readonly List<Slot> slots = new();
    static bool loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { slots.Clear(); loaded = false; }

    public static IReadOnlyList<Slot> Slots { get { Load(); return slots; } }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        slots.Clear();
        foreach (var name in PlayerPrefs.GetString(Key, "").Split(','))
        {
            if (string.IsNullOrEmpty(name)) continue;
            var d = Resources.Load<UnitDef>("Units/" + name);
            if (d && slots.Count < MaxSlots) slots.Add(new Slot { def = d });
        }
    }

    static void Save()
    {
        var names = new List<string>();
        foreach (var s in slots) names.Add(s.def.name);
        PlayerPrefs.SetString(Key, string.Join(",", names));
        PlayerPrefs.Save();
    }

    public static void ResetAll() { Load(); slots.Clear(); Save(); }

    public static int Add(UnitDef d)
    {
        Load();
        for (int i = 0; i < slots.Count; i++) if (slots[i].def == d) return i;
        if (slots.Count >= MaxSlots) slots.RemoveAt(0);
        slots.Add(new Slot { def = d });
        Save();
        return slots.Count - 1;
    }

    public static UnitAI Summon(int index) => Summon(index, null, null);

    public static UnitAI Summon(int index, Vector3? at, Quaternion? rot)
    {
        Load();
        var p = PlayerController.Instance;
        if (index < 0 || index >= slots.Count || !p || p.Health.IsDead) return null;
        var s = slots[index];
        if (!s.Ready)
        {
            if (!s.IsActive && at == null) HUD.Toast($"{s.def.displayName}: перезарядка {s.CooldownLeft:0} c");
            return null;
        }
        Vector3 pos = at ?? p.transform.position - p.transform.forward * 2.5f + p.transform.right * (index - 1) * 2f;
        s.active = UnitAI.Spawn(s.def, pos, rot ?? p.transform.rotation, Team.Player, 0.5f, 0.6f, true);
        FX.SummonFX(s.active.transform.position);
        return s.active;
    }

    public static void SummonAll()
    {
        Load();
        for (int i = 0; i < slots.Count; i++) if (slots[i].Ready) Summon(i);
    }

    public static void OnShadowDied(UnitAI u)
    {
        foreach (var s in slots)
            if (s.active == u)
            {
                s.active = null;
                s.readyAt = Time.time + Cooldown;
                HUD.Toast($"Тень «{s.def.displayName}» пала. Призыв через {Cooldown:0} c");
            }
    }

    /// Начало волны: призываем готовые тени, первая тень казнит одного моба.
    public static void OnWaveStarted(List<Health> enemies)
    {
        Load();
        if (slots.Count == 0) return;
        SummonAll();
        UnitAI executor = null;
        foreach (var s in slots) if (s.IsActive) { executor = s.active; break; }
        if (!executor || enemies == null) return;
        var candidates = enemies.FindAll(h => h && !h.IsDead && !h.isBoss);
        if (candidates.Count == 0) return;
        executor.Execute(candidates[Random.Range(0, candidates.Count)]);
    }
}
