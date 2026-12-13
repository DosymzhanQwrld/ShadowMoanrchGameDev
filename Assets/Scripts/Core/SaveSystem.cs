using UnityEngine;

/// Сохранения игры: прогресс, рекорды и настройки хранятся в PlayerPrefs.
/// На Android это XML-файл в личной папке приложения:
///   /data/data/com.dosymzhan.shadowmonarch/shared_prefs/com.dosymzhan.shadowmonarch.v2.playerprefs.xml
/// Перед загрузкой первой сцены Validate() проверяет каждое значение и чинит битые
/// (например, язык 7, громкость NaN, открыто подземелье 99), поэтому повреждённое сохранение не роняет игру.
public static class SaveSystem
{
    // ключи — в одном месте, чтобы не опечататься в разных скриптах
    public const string Unlocked = "SM_Unlocked";   // int 0..2 — последнее открытое подземелье
    public const string Fireball = "SM_Fireball";   // int 0/1 — огненный шар открыт
    public const string Shadows = "SM_Shadows";     // string "UnitA,UnitB" — армия теней (ShadowArmy)
    public const string Lang = "SM_Lang";           // int 0..2 — RU/EN/KK
    public const string Volume = "SM_Volume";       // float 0..1
    public const string Sens = "SM_Sens";           // float 0.2..3 — чувствительность камеры
    public const string Touch = "SM_Touch";         // int 0..2 — авто/вкл/выкл
    public const string ShowFps = "SM_ShowFPS";     // int 0/1
    public const string Pool = "SM_Pool";           // int 0/1 — пулинг эффектов
    const string BestPrefix = "SM_Best";            // float секунды, рекорд прохождения подземелья i
    const string ClearsPrefix = "SM_Clears";        // int, сколько раз пройдено подземелье i
    public const int DungeonCount = 3;

    /// Сколько значений было исправлено при последней проверке (для отладки и защиты).
    public static int LastRepaired { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot() => Validate();

    /// Проверяет все ключи и исправляет недопустимые значения. Возвращает число исправлений.
    public static int Validate()
    {
        int fixedCount = 0;
        fixedCount += ClampInt(Unlocked, 0, DungeonCount - 1);
        fixedCount += ClampInt(Fireball, 0, 1);
        fixedCount += ClampInt(Lang, 0, 2);
        fixedCount += ClampInt(Touch, 0, 2);
        fixedCount += ClampInt(ShowFps, 0, 1);
        fixedCount += ClampInt(Pool, 0, 1);
        fixedCount += ClampFloat(Volume, 0f, 1f, 0.8f);
        fixedCount += ClampFloat(Sens, 0.2f, 3f, 1f);
        for (int i = 0; i < DungeonCount; i++)
        {
            fixedCount += ClampFloat(BestPrefix + i, 0f, 24f * 3600f, 0f);
            fixedCount += ClampInt(ClearsPrefix + i, 0, 1_000_000);
        }
        // армия теней: только имена из букв/цифр через запятую (неизвестные имена ShadowArmy и так пропускает)
        if (PlayerPrefs.HasKey(Shadows))
        {
            string s = PlayerPrefs.GetString(Shadows, "");
            string clean = System.Text.RegularExpressions.Regex.Replace(s, "[^A-Za-z0-9_,]", "");
            if (clean != s) { PlayerPrefs.SetString(Shadows, clean); fixedCount++; }
        }
        if (fixedCount > 0)
        {
            PlayerPrefs.Save();
            Debug.LogWarning($"[SaveSystem] repaired {fixedCount} broken save value(s)");
        }
        LastRepaired = fixedCount;
        return fixedCount;
    }

    static int ClampInt(string key, int min, int max)
    {
        if (!PlayerPrefs.HasKey(key)) return 0;
        int v = PlayerPrefs.GetInt(key, min);
        if (v >= min && v <= max) return 0;
        PlayerPrefs.SetInt(key, Mathf.Clamp(v, min, max));
        return 1;
    }

    static int ClampFloat(string key, float min, float max, float fallback)
    {
        if (!PlayerPrefs.HasKey(key)) return 0;
        float v = PlayerPrefs.GetFloat(key, fallback);
        if (!float.IsNaN(v) && !float.IsInfinity(v) && v >= min && v <= max) return 0;
        PlayerPrefs.SetFloat(key, float.IsNaN(v) || float.IsInfinity(v) ? fallback : Mathf.Clamp(v, min, max));
        return 1;
    }

    // ================= РЕКОРДЫ =================
    /// Лучшее время прохождения подземелья в секундах, 0 — ещё не пройдено.
    public static float BestTime(int dungeon) => PlayerPrefs.GetFloat(BestPrefix + dungeon, 0f);
    public static int Clears(int dungeon) => PlayerPrefs.GetInt(ClearsPrefix + dungeon, 0);

    /// Записывает прохождение. true — это новый рекорд.
    public static bool RecordClear(int dungeon, float seconds)
    {
        if (dungeon < 0 || dungeon >= DungeonCount || seconds <= 0f || float.IsNaN(seconds)) return false;
        PlayerPrefs.SetInt(ClearsPrefix + dungeon, Clears(dungeon) + 1);
        float best = BestTime(dungeon);
        bool record = best <= 0f || seconds < best;
        if (record) PlayerPrefs.SetFloat(BestPrefix + dungeon, seconds);
        PlayerPrefs.Save();
        return record;
    }

    public static string FormatTime(float s)
    {
        int t = Mathf.Max(0, Mathf.RoundToInt(s));
        return $"{t / 60}:{t % 60:00}";
    }

    /// Полный сброс прогресса (настройки остаются).
    public static void ResetProgress()
    {
        PlayerPrefs.SetInt(Unlocked, 0);
        PlayerPrefs.DeleteKey(Fireball);
        PlayerPrefs.Save();
    }
}
