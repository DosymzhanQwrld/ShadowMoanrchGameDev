using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
#if GOOGLE_MOBILE_ADS
using GoogleMobileAds.Api;
#endif

/// Реклама с наградой (Google AdMob).
/// На Android/iOS с установленным пакетом Google Mobile Ads (define GOOGLE_MOBILE_ADS) показывается настоящая реклама.
/// В редакторе, в Unity Remote и без пакета — имитация рекламы (5 секунд), чтобы награду можно было проверить.
/// Сейчас стоят ОФИЦИАЛЬНЫЕ ТЕСТОВЫЕ ID Google; перед релизом замените их своими из консоли AdMob.
public class AdService : MonoBehaviour
{
    public const string AndroidRewardedId = "ca-app-pub-3940256099942544/5224354917"; // тестовый ID Google
    public const string IOSRewardedId = "ca-app-pub-3940256099942544/1712485313";     // тестовый ID Google

    static AdService inst;
    public static AdService I { get { if (!inst) { inst = new GameObject("[AdService]").AddComponent<AdService>(); DontDestroyOnLoad(inst.gameObject); } return inst; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; }

    public static bool Showing { get; private set; }

    /// Ранняя инициализация (вызывается из главного меню), чтобы реклама успела загрузиться.
    public static void Warmup() => _ = I;

#if GOOGLE_MOBILE_ADS && !UNITY_EDITOR
    RewardedAd rewarded;
    bool initialized, loading;

    void Awake()
    {
        MobileAds.RaiseAdEventsOnUnityMainThread = true;
        MobileAds.Initialize(_ => { initialized = true; Load(); });
    }

    void Load()
    {
        if (loading || (rewarded != null && rewarded.CanShowAd())) return;
        loading = true;
        string id = Application.platform == RuntimePlatform.IPhonePlayer ? IOSRewardedId : AndroidRewardedId;
        RewardedAd.Load(id, new AdRequest(), (ad, error) =>
        {
            loading = false;
            if (error != null || ad == null) { Debug.LogWarning("[Ads] load failed: " + error); return; }
            rewarded = ad;
        });
    }

    /// Показать рекламу. onReward — пользователь досмотрел и получил награду; onFail — реклама недоступна/закрыта без награды.
    public void ShowRewarded(Action onReward, Action onFail) => StartCoroutine(ShowRoutine(onReward, onFail));

    IEnumerator ShowRoutine(Action onReward, Action onFail)
    {
        // ждём загрузку до 6 секунд
        float wait = 0f;
        if (initialized) Load();
        while ((rewarded == null || !rewarded.CanShowAd()) && wait < 6f) { wait += Time.unscaledDeltaTime; yield return null; }
        if (rewarded == null || !rewarded.CanShowAd()) { onFail?.Invoke(); yield break; }

        bool earned = false, closed = false;
        var ad = rewarded; rewarded = null;
        ad.OnAdFullScreenContentClosed += () => closed = true;
        ad.OnAdFullScreenContentFailed += _ => closed = true;
        Showing = true;
        ad.Show(_ => earned = true);
        while (!closed) yield return null;
        Showing = false;
        ad.Destroy();
        Load();
        if (earned) onReward?.Invoke(); else onFail?.Invoke();
    }
#else
    public void ShowRewarded(Action onReward, Action onFail) => StartCoroutine(SimulatedAd(onReward, onFail));

    /// Имитация полноэкранной рекламы: затемнение, таймер 5 сек, затем награда.
    IEnumerator SimulatedAd(Action onReward, Action onFail)
    {
        Showing = true;
        var canvasGO = new GameObject("SimulatedAd");
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasGO.AddComponent<GraphicRaycaster>();
        var bg = UIKit.FullScreen(canvasGO.transform, "AdBg", new Color(0.05f, 0.05f, 0.08f, 0.97f));
        bg.raycastTarget = true;
        UIKit.Label(bg.transform, Loc.T("ad.sim_title"), 64, UIKit.Gold, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1600f, 90f), TextAnchor.MiddleCenter, true);
        var timer = UIKit.Label(bg.transform, Loc.F("ad.sim_body", 5), 34, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(1500f, 140f));
        float t = 5f;
        while (t > 0f)
        {
            t -= Time.unscaledDeltaTime;
            timer.text = Loc.F("ad.sim_body", Mathf.CeilToInt(Mathf.Max(0f, t)));
            yield return null;
        }
        Destroy(canvasGO);
        Showing = false;
        onReward?.Invoke();
    }
#endif
}
