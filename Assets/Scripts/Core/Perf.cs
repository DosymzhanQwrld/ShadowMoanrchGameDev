using UnityEngine;

/// Настройки производительности для мобильных устройств (цель — стабильные 30+ FPS, в идеале 60).
public static class Perf
{
    /// true на телефоне или в редакторе, когда активна платформа Android/iOS (для проверки в Unity Remote).
    public static bool Mobile { get; private set; }
    /// Сколько точечных источников света от эффектов может быть одновременно.
    public static int MaxFxLights => Mobile ? 3 : 12;
    /// Множитель количества частиц.
    public static float Particles => Mobile ? 0.6f : 1f;
    public static int ActiveFxLights;

    /// Пулинг эффектов (частицы, вспышки, декали). Выключается только для замера Profiler "до/после":
    /// в настройках или PlayerPrefs "SM_Pool" = 0.
    public static bool Pooling
    {
        get => pooling;
        set { pooling = value; PlayerPrefs.SetInt("SM_Pool", value ? 1 : 0); PlayerPrefs.Save(); }
    }
    static bool pooling = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        ActiveFxLights = 0;
        pooling = PlayerPrefs.GetInt("SM_Pool", 1) == 1;
        Mobile = Application.isMobilePlatform;
#if UNITY_EDITOR
        var t = UnityEditor.EditorUserBuildSettings.activeBuildTarget;
        if (t == UnityEditor.BuildTarget.Android || t == UnityEditor.BuildTarget.iOS) Mobile = true;
#endif
        if (Application.isMobilePlatform)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;          // по умолчанию Android ограничивает 30 кадрами
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            QualitySettings.SetQualityLevel(0, true);  // уровень Mobile (Mobile_RPAsset)
        }
    }

    public static int Count(int n) => Mathf.Max(1, Mathf.RoundToInt(n * Particles));
}
