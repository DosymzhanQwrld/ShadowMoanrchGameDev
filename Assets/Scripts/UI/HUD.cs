using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Игровой интерфейс: HP, навыки, тени, босс, баннеры, Arise, урон, пауза, поражение, финал.
public class HUD : MonoBehaviour
{
    static HUD inst;

    Canvas canvas;
    Text objective, bannerTitle, bannerSub, bossName, hpText, qText, dashText, flurryText, fireText;
    RectTransform hpFill, hpTrail, bossFill, bossTrail, qFill, dashFill, flurryFill, fireFill;
    GameObject bossRoot, ariseRoot, pausePanel, defeatPanel, finalPanel;
    Text defeatInfo;
    Text helpLabel; // подсказка клавиш WASD — на телефоне/Unity Remote скрываем
    bool reviveUsed, reviveBusy;
    Text finalStats;
    Image vignette, fade, ariseImg;
    CanvasGroup bannerGroup;
    Health bossHealth;
    float hpTrailV = 1f, bossTrailV = 1f, vignetteA;
    bool paused, ended;
    Coroutine bannerCo;

    class SlotUI { public GameObject root; public Text name, status; public RectTransform fill; }
    readonly SlotUI[] slots = new SlotUI[ShadowArmy.MaxSlots];
    class Toasty { public Text text; public float until; }
    readonly List<Toasty> toasts = new();
    class DmgNum { public Text text; public Vector3 world; public float t = 99f; }
    readonly List<DmgNum> nums = new();
    int numIndex;

    // ================= СТАТИЧЕСКИЙ API =================
    public static void Banner(string title, string sub, Color c, bool big = false)
    {
        if (!inst) return;
        if (inst.bannerCo != null) inst.StopCoroutine(inst.bannerCo);
        inst.bannerCo = inst.StartCoroutine(inst.BannerRoutine(title, sub, c, big));
    }
    public static void Objective(string s) { if (inst) inst.objective.text = s; }
    public static void Toast(string s) { if (inst) inst.AddToast(s); }
    public static void ShowBoss(Health h, string name)
    {
        if (!inst) return;
        inst.bossHealth = h; inst.bossTrailV = 1f;
        inst.bossRoot.SetActive(h);
        if (h) inst.bossName.text = name.ToUpper();
    }
    public static void ShowArise(bool on) { if (inst && inst.ariseRoot.activeSelf != on) inst.ariseRoot.SetActive(on); }
    public static bool AriseVisible => inst && inst.ariseRoot.activeSelf;
    public static void ShowFinal(float time, int kills)
    {
        if (!inst) return;
        inst.ended = true;
        inst.finalStats.text = Loc.F("final.stats", Mathf.FloorToInt(time / 60f), Mathf.FloorToInt(time % 60f), kills, ShadowArmy.Slots.Count);
        inst.finalPanel.SetActive(true);
        SoundBank.Play("victory", 1f, 0.8f);
    }
    public static void FadeAndLoad(string scene)
    {
        if (inst) inst.StartCoroutine(inst.FadeRoutine(scene));
        else { FX.ResetTime(); SceneManager.LoadScene(scene); }
    }

    // ================= ПОСТРОЕНИЕ =================
    void Awake()
    {
        inst = this;
        FX.ResetTime();
        canvas = UIKit.MakeCanvas("HUD Canvas", 10);
        canvas.transform.SetParent(transform, false);
        var root = canvas.transform;
        TouchControls.Create(transform);
        Vector2 TL = new(0f, 1f), TC = new(0.5f, 1f), BL = new(0f, 0f), BC = new(0.5f, 0f), BR = new(1f, 0f), C = new(0.5f, 0.5f), R = new(1f, 0.5f);

        vignette = UIKit.FullScreen(root, "HurtVignette", new Color(0.6f, 0f, 0f, 0f));

        // верх
        objective = UIKit.Label(root, "", 30, Color.white, TC, new Vector2(0f, -50f), new Vector2(1200f, 40f));
        bossRoot = new GameObject("Boss", typeof(RectTransform));
        bossRoot.transform.SetParent(root, false);
        bossName = UIKit.Label(bossRoot.transform, "", 34, new Color(1f, 0.55f, 0.45f), TC, new Vector2(0f, -100f), new Vector2(900f, 40f), TextAnchor.MiddleCenter, true);
        bossFill = UIKit.Bar(bossRoot.transform, TC, new Vector2(0f, -140f), new Vector2(900f, 26f), new Color(0.85f, 0.12f, 0.1f), out bossTrail);
        ((RectTransform)bossRoot.transform).anchorMin = Vector2.zero; ((RectTransform)bossRoot.transform).anchorMax = Vector2.one;
        ((RectTransform)bossRoot.transform).offsetMin = ((RectTransform)bossRoot.transform).offsetMax = Vector2.zero;
        bossRoot.SetActive(false);

        // игрок
        UIKit.Panel(root, "PlayerPanel", BL, new Vector2(300f, 105f), new Vector2(540f, 160f), UIKit.PanelColor, true);
        UIKit.Label(root, Loc.T("hud.monarch"), 26, UIKit.Purple, BL, new Vector2(300f, 160f), new Vector2(500f, 30f), TextAnchor.MiddleLeft, true);
        hpFill = UIKit.Bar(root, BL, new Vector2(300f, 120f), new Vector2(500f, 28f), new Color(0.2f, 0.75f, 0.35f), out hpTrail);
        hpText = UIKit.Label(root, "", 20, Color.white, BL, new Vector2(300f, 120f), new Vector2(500f, 28f));
        qFill = UIKit.Bar(root, BL, new Vector2(97f, 62f), new Vector2(122f, 16f), UIKit.Purple, out _);
        qText = UIKit.Label(root, Loc.T("hud.burst"), 16, Color.white, BL, new Vector2(97f, 84f), new Vector2(122f, 24f));
        flurryFill = UIKit.Bar(root, BL, new Vector2(232f, 62f), new Vector2(122f, 16f), new Color(0.85f, 0.4f, 1f), out _);
        flurryText = UIKit.Label(root, Loc.T("hud.flurry"), 16, Color.white, BL, new Vector2(232f, 84f), new Vector2(122f, 24f));
        fireFill = UIKit.Bar(root, BL, new Vector2(367f, 62f), new Vector2(122f, 16f), new Color(1f, 0.5f, 0.15f), out _);
        fireText = UIKit.Label(root, Loc.T("hud.fireball"), 16, Color.white, BL, new Vector2(367f, 84f), new Vector2(122f, 24f));
        dashFill = UIKit.Bar(root, BL, new Vector2(502f, 62f), new Vector2(122f, 16f), new Color(0.4f, 0.7f, 1f), out _);
        dashText = UIKit.Label(root, Loc.T("hud.dash"), 16, Color.white, BL, new Vector2(502f, 84f), new Vector2(122f, 24f));

        // тени
        for (int i = 0; i < slots.Length; i++)
        {
            var s = new SlotUI();
            var p = UIKit.Panel(root, "ShadowSlot" + i, BC, new Vector2(-200f + i * 200f, 70f), new Vector2(190f, 80f), UIKit.PanelColor, true);
            s.root = p.gameObject;
            UIKit.Label(p.transform, $"{i + 1}", 26, UIKit.Purple, new Vector2(0f, 1f), new Vector2(18f, -20f), new Vector2(30f, 30f), TextAnchor.MiddleCenter, true);
            s.name = UIKit.Label(p.transform, "", 18, Color.white, new Vector2(0.5f, 1f), new Vector2(12f, -20f), new Vector2(160f, 24f));
            s.status = UIKit.Label(p.transform, "", 17, new Color(0.7f, 0.8f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(180f, 24f));
            s.fill = UIKit.Bar(p.transform, new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(170f, 8f), new Color(0.35f, 0.55f, 1f), out _);
            s.root.SetActive(false);
            slots[i] = s;
        }

        // Arise
        ariseImg = UIKit.Panel(root, "Arise", BC, new Vector2(0f, 270f), new Vector2(380f, 100f), new Color(0.2f, 0.08f, 0.45f, 0.92f), true);
        ariseRoot = ariseImg.gameObject;
        ariseImg.raycastTarget = true;
        var ab = ariseRoot.AddComponent<Button>();
        ab.onClick.AddListener(() => { if (DungeonDirector.Instance) DungeonDirector.Instance.TryArise(); });
        UIKit.Label(ariseRoot.transform, "ARISE", 54, Color.white, C, new Vector2(0f, 8f), new Vector2(380f, 60f), TextAnchor.MiddleCenter, true);
        UIKit.Label(ariseRoot.transform, Loc.T("hud.arise_hint"), 18, new Color(0.8f, 0.75f, 1f), C, new Vector2(0f, -32f), new Vector2(380f, 24f));
        ariseRoot.SetActive(false);

        // баннер
        var bannerRect = UIKit.Rect("Banner", root, new Vector2(0.5f, 0.66f), Vector2.zero, new Vector2(1600f, 220f));
        bannerGroup = bannerRect.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.alpha = 0f; bannerGroup.blocksRaycasts = false;
        bannerTitle = UIKit.Label(bannerRect, "", 76, Color.white, C, new Vector2(0f, 30f), new Vector2(1600f, 100f), TextAnchor.MiddleCenter, true);
        bannerSub = UIKit.Label(bannerRect, "", 30, new Color(0.9f, 0.9f, 1f), C, new Vector2(0f, -45f), new Vector2(1600f, 40f));

        // подсказки
        helpLabel = UIKit.Label(root,
            Loc.T("hud.help"),
            16, new Color(1f, 1f, 1f, 0.55f), BR, new Vector2(-250f, 70f), new Vector2(460f, 100f), TextAnchor.LowerRight);

        // урон
        for (int i = 0; i < 28; i++)
        {
            var t = UIKit.Label(root, "", 28, Color.white, Vector2.zero, Vector2.zero, new Vector2(200f, 40f), TextAnchor.MiddleCenter, false);
            t.gameObject.SetActive(false);
            nums.Add(new DmgNum { text = t });
        }

        pausePanel = BuildMenu(root, Loc.T("pause.title"), new Color(0.8f, 0.7f, 1f), out _,
            (Loc.T("pause.resume"), () => SetPaused(false)),
            (Loc.T("pause.restart"), () => FadeAndLoad(SceneManager.GetActiveScene().name)),
            (Loc.T("pause.menu"), () => FadeAndLoad("MainMenu")));
        defeatPanel = BuildMenu(root, Loc.T("defeat.title"), new Color(1f, 0.25f, 0.2f), out defeatInfo,
            (Loc.T("defeat.revive"), OnReviveClicked),
            (Loc.T("defeat.retry"), () => FadeAndLoad(SceneManager.GetActiveScene().name)),
            (Loc.T("pause.menu"), () => FadeAndLoad("MainMenu")));
        finalPanel = BuildMenu(root, Loc.T("final.title"), UIKit.Gold, out finalStats,
            (Loc.T("pause.menu"), () => FadeAndLoad("MainMenu")));

        fade = UIKit.FullScreen(root, "Fade", Color.black);
        StartCoroutine(FadeIn());

        Health.AnyDamaged += OnAnyDamaged;
    }

    void Start()
    {
        var p = PlayerController.Instance;
        if (p) p.Health.Died += OnPlayerDied;
    }

    void OnDestroy()
    {
        Health.AnyDamaged -= OnAnyDamaged;
        if (inst == this) inst = null;
    }

    GameObject BuildMenu(Transform root, string title, Color c, out Text extra, params (string label, System.Action action)[] buttons)
    {
        var bg = UIKit.FullScreen(root, title, new Color(0f, 0f, 0.02f, 0.78f));
        bg.raycastTarget = true;
        UIKit.Label(bg.transform, title, 84, c, new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), new Vector2(1600f, 110f), TextAnchor.MiddleCenter, true);
        extra = UIKit.Label(bg.transform, "", 30, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 110f), new Vector2(1600f, 40f));
        for (int i = 0; i < buttons.Length; i++)
        {
            var (label, action) = buttons[i];
            UIKit.Button(bg.transform, label, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f - i * 90f), new Vector2(420f, 70f), action);
        }
        bg.gameObject.SetActive(false);
        return bg.gameObject;
    }

    // ================= ОБНОВЛЕНИЕ =================
    void Update()
    {
        if (helpLabel && helpLabel.enabled == TouchControls.Active) helpLabel.enabled = !TouchControls.Active;
        var kb = Keyboard.current;
        bool pausePressed = (kb != null && kb.escapeKey.wasPressedThisFrame) || TouchControls.Pressed(TouchControls.Btn.Pause);
        if (pausePressed && !ended && !defeatPanel.activeSelf) SetPaused(!paused);

        bool menu = paused || ended || defeatPanel.activeSelf;
        // в сенсорном режиме курсор не захватываем (мышь в редакторе имитирует касания)
        bool free = menu || TouchControls.Active;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;

        float dt = Time.unscaledDeltaTime;
        var p = PlayerController.Instance;
        if (p)
        {
            float hp = p.Health.Percent;
            UIKit.SetFill(hpFill, hp);
            hpTrailV = Mathf.MoveTowards(Mathf.Max(hpTrailV, hp), hp, dt * 0.4f);
            UIKit.SetFill(hpTrail, hpTrailV);
            hpText.text = $"{Mathf.CeilToInt(p.Health.Current)} / {Mathf.CeilToInt(p.Health.max)}";
            UIKit.SetFill(qFill, p.BurstReady01);
            UIKit.SetFill(dashFill, p.DashReady01);
            UIKit.SetFill(flurryFill, p.FlurryReady01);
            UIKit.SetFill(fireFill, p.FireballReady01);
            fireText.color = PlayerController.FireballUnlocked && p.FireballReady01 >= 1f ? Color.white : new Color(1f, 1f, 1f, PlayerController.FireballUnlocked ? 0.45f : 0.22f);
            flurryText.color = p.FlurryReady01 >= 1f ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            qText.color = p.BurstReady01 >= 1f ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            dashText.color = p.DashReady01 >= 1f ? Color.white : new Color(1f, 1f, 1f, 0.45f);
        }

        if (bossHealth)
        {
            float b = bossHealth.Percent;
            UIKit.SetFill(bossFill, b);
            bossTrailV = Mathf.MoveTowards(Mathf.Max(bossTrailV, b), b, dt * 0.25f);
            UIKit.SetFill(bossTrail, bossTrailV);
        }

        var army = ShadowArmy.Slots;
        for (int i = 0; i < slots.Length; i++)
        {
            bool has = i < army.Count;
            if (slots[i].root.activeSelf != has) slots[i].root.SetActive(has);
            if (!has) continue;
            var s = army[i];
            slots[i].name.text = Loc.Unit(s.def);
            if (s.IsActive)
            {
                slots[i].status.text = Loc.T("hud.slot_fight");
                UIKit.SetFill(slots[i].fill, s.active.Health.Percent);
            }
            else if (s.Ready) { slots[i].status.text = Loc.F("hud.slot_ready", i + 1); UIKit.SetFill(slots[i].fill, 1f); }
            else { slots[i].status.text = Loc.F("hud.slot_cd", s.CooldownLeft); UIKit.SetFill(slots[i].fill, 1f - s.CooldownLeft / ShadowArmy.Cooldown); }
        }

        if (ariseRoot.activeSelf)
        {
            float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            ariseRoot.transform.localScale = Vector3.one * (1f + 0.05f * k);
            ariseImg.color = Color.Lerp(new Color(0.2f, 0.08f, 0.45f, 0.92f), new Color(0.4f, 0.2f, 0.85f, 0.95f), k);
        }

        vignetteA = Mathf.MoveTowards(vignetteA, 0f, dt * 1.2f);
        float low = p && p.Health.Percent < 0.3f && !p.Health.IsDead ? 0.18f + 0.08f * Mathf.Sin(Time.unscaledTime * 5f) : 0f;
        vignette.color = new Color(0.6f, 0f, 0f, Mathf.Max(vignetteA, low));

        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            var t = toasts[i];
            float left = t.until - Time.unscaledTime;
            if (left <= 0f) { Destroy(t.text.gameObject); toasts.RemoveAt(i); continue; }
            t.text.color = new Color(1f, 1f, 1f, Mathf.Clamp01(left));
            var rt = t.text.rectTransform;
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, new Vector2(-270f, 160f - (toasts.Count - 1 - i) * 42f), dt * 10f);
        }

        var cam = Camera.main;
        foreach (var n in nums)
        {
            if (n.t > 1f) { if (n.text.gameObject.activeSelf) n.text.gameObject.SetActive(false); continue; }
            n.t += dt;
            if (!cam) continue;
            Vector3 sp = cam.WorldToScreenPoint(n.world + Vector3.up * n.t * 1.2f);
            bool vis = sp.z > 0f;
            if (n.text.gameObject.activeSelf != vis) n.text.gameObject.SetActive(vis);
            n.text.transform.position = sp;
            n.text.transform.localScale = Vector3.one * (n.t < 0.12f ? 1.4f - n.t * 3f : 1f);
            var c = n.text.color; c.a = 1f - Mathf.Clamp01((n.t - 0.6f) / 0.4f); n.text.color = c;
        }
    }

    void SetPaused(bool p)
    {
        paused = p;
        pausePanel.SetActive(p);
        FX.SetPaused(p);
    }

    void AddToast(string s)
    {
        var t = UIKit.Label(canvas.transform, s, 22, Color.white, new Vector2(1f, 0.5f), new Vector2(-270f, 120f), new Vector2(500f, 36f), TextAnchor.MiddleRight);
        toasts.Add(new Toasty { text = t, until = Time.unscaledTime + 3.5f });
        if (toasts.Count > 5) { Destroy(toasts[0].text.gameObject); toasts.RemoveAt(0); }
    }

    void OnAnyDamaged(Health h, float amount)
    {
        var p = PlayerController.Instance;
        bool isPlayer = p && h == p.Health;
        if (h.team == Team.Player && !isPlayer) return;
        if (isPlayer) vignetteA = Mathf.Min(0.5f, vignetteA + amount / 80f);
        var n = nums[numIndex = (numIndex + 1) % nums.Count];
        n.world = h.Center + Vector3.up * (h.height * 0.5f) + Random.insideUnitSphere * 0.4f;
        n.t = 0f;
        n.text.text = Mathf.CeilToInt(amount).ToString();
        n.text.fontSize = isPlayer ? 30 : amount >= 45f ? 40 : 28;
        n.text.color = isPlayer ? new Color(1f, 0.3f, 0.25f) : amount >= 45f ? new Color(1f, 0.8f, 0.3f) : Color.white;
    }

    void OnPlayerDied() => StartCoroutine(DefeatRoutine());

    IEnumerator DefeatRoutine()
    {
        yield return new WaitForSecondsRealtime(2.5f);
        var p = PlayerController.Instance;
        if (p && !p.Health.IsDead) yield break;
        defeatInfo.text = reviveUsed ? Loc.T("defeat.revive_used") : "";
        // кнопка воскрешения — первая в панели; одно воскрешение за подземелье
        var btn = defeatPanel.GetComponentInChildren<Button>(true);
        if (btn) btn.interactable = !reviveUsed;
        defeatPanel.SetActive(true);
        FX.SetPaused(true);
        AdService.Warmup();
    }

    // ================= ВОСКРЕШЕНИЕ ЗА РЕКЛАМУ =================
    void OnReviveClicked()
    {
        if (reviveUsed || reviveBusy) return;
        reviveBusy = true;
        defeatInfo.text = Loc.T("ad.loading");
        AdService.I.ShowRewarded(() =>
        {
            reviveBusy = false;
            reviveUsed = true;
            defeatPanel.SetActive(false);
            FX.SetPaused(false);
            var p = PlayerController.Instance;
            if (p) p.Health.Revive(3f);
            Banner(Loc.T("revive.title"), Loc.T("revive.sub"), new Color(0.6f, 0.75f, 1f));
        }, () =>
        {
            reviveBusy = false;
            defeatInfo.text = Loc.T("ad.failed");
        });
    }

    IEnumerator BannerRoutine(string title, string sub, Color c, bool big)
    {
        bannerTitle.text = title;
        bannerTitle.color = c;
        bannerTitle.fontSize = big ? 150 : 76;
        bannerSub.text = sub;
        var rt = (RectTransform)bannerGroup.transform;
        float t = 0f;
        while (t < 0.3f) { t += Time.unscaledDeltaTime; float k = t / 0.3f; bannerGroup.alpha = k; rt.localScale = Vector3.one * Mathf.Lerp(1.4f, 1f, 1f - (1f - k) * (1f - k)); yield return null; }
        bannerGroup.alpha = 1f; rt.localScale = Vector3.one;
        yield return new WaitForSecondsRealtime(big ? 2.2f : 2.4f);
        t = 0f;
        while (t < 0.6f) { t += Time.unscaledDeltaTime; bannerGroup.alpha = 1f - t / 0.6f; yield return null; }
        bannerGroup.alpha = 0f;
    }

    IEnumerator FadeIn()
    {
        float t = 0f;
        while (t < 1f) { t += Time.unscaledDeltaTime; fade.color = new Color(0f, 0f, 0f, 1f - t); yield return null; }
        fade.color = Color.clear;
    }

    IEnumerator FadeRoutine(string scene)
    {
        fade.raycastTarget = true;
        float t = 0f;
        while (t < 0.8f) { t += Time.unscaledDeltaTime; fade.color = new Color(0f, 0f, 0f, t / 0.8f); yield return null; }
        FX.ResetTime();
        SceneManager.LoadScene(scene);
    }
}
