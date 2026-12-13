using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;

/// Сенсорное управление для Android/iOS и Unity Remote 5:
/// левая половина экрана — плавающий джойстик, правая — поворот камеры свайпом, справа внизу — кнопки умений.
/// Работает напрямую с Touchscreen из New Input System, поэтому касания с iPhone через Unity Remote тоже обрабатываются.
/// Настройка "SM_Touch": 0 — авто (есть сенсорный экран), 1 — всегда (в редакторе мышь имитирует касания), 2 — выкл.
public class TouchControls : MonoBehaviour
{
    public enum Btn { Attack, Burst, Flurry, Dash, Fireball, Summon, Arise, Pause, Count }

    static TouchControls inst;
    public static bool Active => inst && inst.root && inst.root.gameObject.activeSelf;
    public static Vector2 Move { get; private set; }
    public static Vector2 Look { get; private set; }

    static readonly bool[] pressed = new bool[(int)Btn.Count];
    static readonly bool[] held = new bool[(int)Btn.Count];
    /// Кнопка нажата в этом кадре.
    public static bool Pressed(Btn b) => Active && pressed[(int)b];
    public static bool Held(Btn b) => Active && held[(int)b];

    public static int Mode
    {
        get => PlayerPrefs.GetInt("SM_Touch", 0);
        set { PlayerPrefs.SetInt("SM_Touch", value); PlayerPrefs.Save(); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; Move = Look = Vector2.zero; }

    class ButtonView { public Btn id; public RectTransform rt; public Image img, ring; public Text label; public float radius; public Color color; }

    RectTransform root, stickBase, stickKnob;
    readonly List<ButtonView> buttons = new();
    readonly Dictionary<int, Btn> buttonTouches = new();
    int stickTouch = -1, lookTouch = -1;
    Vector2 stickOrigin, lastLookPos;
    Canvas canvas;
    bool simulated;
    static Sprite circle, ringSprite;
    const float StickRadius = 120f;

    public static void Create(Transform parent)
    {
        if (inst) return;
        var go = new GameObject("TouchControls");
        go.transform.SetParent(parent, false);
        inst = go.AddComponent<TouchControls>();
    }

    void Awake()
    {
        canvas = UIKit.MakeCanvas("Touch Canvas", 20);
        canvas.transform.SetParent(transform, false);
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.matchWidthOrHeight = 1f; // телефоны в ландшафте: масштаб по высоте
        root = UIKit.Stretch("TouchRoot", canvas.transform);

        // джойстик (появляется там, где коснулись)
        stickBase = UIKit.Rect("StickBase", root, Vector2.zero, new Vector2(260f, 240f), new Vector2(StickRadius * 2f, StickRadius * 2f));
        var bi = stickBase.gameObject.AddComponent<Image>(); bi.sprite = Ring(); bi.color = new Color(1f, 1f, 1f, 0.5f); bi.raycastTarget = false;
        stickKnob = UIKit.Rect("StickKnob", stickBase, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 110f));
        var ki = stickKnob.gameObject.AddComponent<Image>(); ki.sprite = Circle(); ki.color = new Color(0.6f, 0.5f, 1f, 0.55f); ki.raycastTarget = false;

        Vector2 BR = new(1f, 0f);
        AddButton(Btn.Attack, Loc.T("touch.attack"), BR, new Vector2(-190f, 190f), 105f, new Color(0.75f, 0.3f, 0.3f));
        AddButton(Btn.Dash, Loc.T("hud.dash"), BR, new Vector2(-400f, 110f), 66f, new Color(0.4f, 0.7f, 1f));
        AddButton(Btn.Burst, "Q", BR, new Vector2(-390f, 280f), 66f, UIKit.Purple);
        AddButton(Btn.Flurry, "I", BR, new Vector2(-255f, 400f), 66f, new Color(0.85f, 0.4f, 1f));
        AddButton(Btn.Fireball, "F", BR, new Vector2(-560f, 190f), 62f, new Color(1f, 0.5f, 0.15f));
        AddButton(Btn.Summon, "R", BR, new Vector2(-95f, 390f), 54f, new Color(0.35f, 0.4f, 1f));
        AddButton(Btn.Arise, "ARISE", BR, new Vector2(-560f, 360f), 62f, new Color(0.5f, 0.35f, 1f));
        AddButton(Btn.Pause, "II", Vector2.one, new Vector2(-70f, -150f), 44f, new Color(0.7f, 0.7f, 0.8f));

        bool want = Wanted();
        SyncSimulation(want);
        root.gameObject.SetActive(want);
    }

    /// Телефон подключён через Unity Remote 5 (только в редакторе).
    public static bool RemoteConnected
    {
        get
        {
#if UNITY_EDITOR
            // isRemoteConnected бывает false до первого касания — поэтому проверяем и устройство RemoteTouchBridge
            if (UnityEditor.EditorApplication.isRemoteConnected) return true;
            foreach (var d in InputSystem.devices) if (d.name.StartsWith("RemoteTouch")) return true;
            return false;
#else
            return false;
#endif
        }
    }

    /// Показывать ли кнопки: телефон, Unity Remote, реальный сенсорный экран или режим "ВКЛ".
    /// Unity Remote включает кнопки даже в режиме "ВЫКЛ": иначе на телефоне нечем управлять.
    static bool Wanted()
    {
        if (RemoteConnected) return true;
        if (Mode == 2) return false;
        if (Mode == 1 || Application.isMobilePlatform || RemoteConnected) return true;
        return Touchscreen.current != null;
    }

    /// Мышь имитирует касания только в редакторе без телефона. Как только подключился Unity Remote,
    /// имитацию выключаем — иначе виртуальный Touchscreen перехватывает Touchscreen.current и касания с iPhone теряются.
    void SyncSimulation(bool want)
    {
        bool needSim = want && Application.isEditor && !RemoteConnected && Mode == 1 && !HasRealTouchscreen();
        if (needSim && !simulated) { TouchSimulation.Enable(); simulated = true; }
        else if (!needSim && simulated) { TouchSimulation.Disable(); simulated = false; }
    }

    static bool HasRealTouchscreen()
    {
        foreach (var d in InputSystem.devices)
            if (d is Touchscreen && d.name != "Simulated Touchscreen") return true;
        return false;
    }

    void OnDestroy()
    {
        if (simulated) TouchSimulation.Disable();
        if (inst == this) { inst = null; Move = Look = Vector2.zero; }
    }

    void AddButton(Btn id, string text, Vector2 anchor, Vector2 pos, float r, Color c)
    {
        var rt = UIKit.Rect("Btn_" + id, root, anchor, pos, new Vector2(r * 2f, r * 2f));
        var img = rt.gameObject.AddComponent<Image>(); img.sprite = Circle(); img.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.8f); img.raycastTarget = false;
        var ringRt = UIKit.Stretch("Ring", rt);
        var ring = ringRt.gameObject.AddComponent<Image>(); ring.sprite = Ring(); ring.color = c; ring.raycastTarget = false;
        ring.type = Image.Type.Filled; ring.fillMethod = Image.FillMethod.Radial360; ring.fillOrigin = (int)Image.Origin360.Top;
        var label = UIKit.Label(rt, text, Mathf.RoundToInt(r * (text.Length > 2 ? 0.36f : 0.6f)), Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(r * 2f, r), TextAnchor.MiddleCenter, true);
        buttons.Add(new ButtonView { id = id, rt = rt, img = img, ring = ring, label = label, radius = r, color = c });
    }

    void Update()
    {
        for (int i = 0; i < pressed.Length; i++) { pressed[i] = false; held[i] = false; }
        Move = Vector2.zero; Look = Vector2.zero;

        bool want = Wanted();
        SyncSimulation(want);
        if (root.gameObject.activeSelf != want) root.gameObject.SetActive(want);
        if (!want) return;

        bool blocked = FX.Paused;
        var seen = new HashSet<int>();
        endedPresent.Clear();
        // Читаем ВСЕ сенсорные экраны (телефон, RemoteTouch от Unity Remote), а не только первый:
        // в редакторе их может быть несколько, и первый часто оказывается не тем.
        bool realExists = HasRealTouchscreen();
        if (!blocked)
        foreach (var dev in InputSystem.devices)
        {
            var ts = dev as Touchscreen;
            if (ts == null || !ts.enabled) continue;
            if (realExists && ts.name == "Simulated Touchscreen") continue;
            foreach (var t in ts.touches)
            {
                var phase = t.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.None) continue;
                int id = ts.deviceId * 100 + t.touchId.ReadValue(); // уникальный id через все устройства
                Vector2 pos = t.position.ReadValue();
                bool ended = phase == UnityEngine.InputSystem.TouchPhase.Ended || phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                // Одно касание (id) учитываем один раз: в Touchscreen могут оказаться копии с тем же id.
                if (seen.Contains(id)) continue;
                if (ended && InProgressElsewhere(ts, t)) continue; // старая копия; палец всё ещё на экране
                if (ended)
                {
                    // Быстрый тап при низком FPS (Unity Remote): Began и Ended приходят в одном кадре,
                    // и Began мы не видим. Засчитываем такой тап как нажатие кнопки на этот кадр.
                    bool tracked = buttonTouches.ContainsKey(id) || id == stickTouch || id == lookTouch;
                    double start = t.startTime.ReadValue();
                    bool handled = endedTouches.TryGetValue(id, out var last) && last == start;
                    if (!tracked && !handled) TapButton(pos);
                    endedTouches[id] = start; // каждое касание засчитываем один раз
                    endedPresent.Add(id);
                    Release(id);
                    continue;
                }
                seen.Add(id);

                if (phase == UnityEngine.InputSystem.TouchPhase.Began || (!buttonTouches.ContainsKey(id) && id != stickTouch && id != lookTouch))
                    Begin(id, pos);

                if (buttonTouches.TryGetValue(id, out var b)) held[(int)b] = true;
                else if (id == stickTouch)
                {
                    Vector2 d = ScreenToCanvas(pos) - stickOrigin;
                    d = Vector2.ClampMagnitude(d, StickRadius);
                    stickKnob.anchoredPosition = d;
                    Move = d / StickRadius;
                }
                else if (id == lookTouch)
                {
                    Look += pos - lastLookPos;
                    lastLookPos = pos;
                }
            }
        }
        // забываем закончившиеся касания, которых уже нет на экранах (id уникальны, иначе словарь растёт)
        if (!blocked && endedTouches.Count > endedPresent.Count)
            foreach (var k in new List<int>(endedTouches.Keys)) if (!endedPresent.Contains(k)) endedTouches.Remove(k);
        // касания, которых больше нет (например, потеря фокуса/Remote отключился)
        if (stickTouch >= 0 && !seen.Contains(stickTouch)) Release(stickTouch);
        if (lookTouch >= 0 && !seen.Contains(lookTouch)) Release(lookTouch);
        if (buttonTouches.Count > 0)
            foreach (var k in new List<int>(buttonTouches.Keys)) if (!seen.Contains(k)) buttonTouches.Remove(k);

        UpdateVisuals();
    }

    void Begin(int id, Vector2 pos)
    {
        Vector2 cp = ScreenToCanvas(pos);
        foreach (var b in buttons)
        {
            if (!b.rt.gameObject.activeSelf) continue;
            Vector2 center = ScreenToCanvas(RectTransformUtility.WorldToScreenPoint(null, b.rt.position));
            if ((cp - center).sqrMagnitude <= (b.radius * 1.15f) * (b.radius * 1.15f))
            {
                buttonTouches[id] = b.id;
                pressed[(int)b.id] = true;
                b.rt.localScale = Vector3.one * 0.88f;
                return;
            }
        }
        if (pos.x < Screen.width * 0.45f && stickTouch < 0)
        {
            stickTouch = id;
            stickOrigin = cp;
            stickBase.anchoredPosition = cp;
            stickKnob.anchoredPosition = Vector2.zero;
        }
        else if (lookTouch < 0)
        {
            lookTouch = id;
            lastLookPos = pos;
        }
    }

    readonly Dictionary<int, double> endedTouches = new Dictionary<int, double>();
    readonly HashSet<int> endedPresent = new HashSet<int>();

    /// Есть ли на этом же экране другая, ещё не законченная копия касания с тем же id.
    static bool InProgressElsewhere(Touchscreen ts, UnityEngine.InputSystem.Controls.TouchControl self)
    {
        int tid = self.touchId.ReadValue();
        foreach (var o in ts.touches)
        {
            if (o == self || o.touchId.ReadValue() != tid) continue;
            var p = o.phase.ReadValue();
            if (p == UnityEngine.InputSystem.TouchPhase.Began || p == UnityEngine.InputSystem.TouchPhase.Moved || p == UnityEngine.InputSystem.TouchPhase.Stationary) return true;
        }
        return false;
    }

    /// Нажатие кнопки по точке без удержания (тап короче одного кадра).
    void TapButton(Vector2 pos)
    {
        Vector2 cp = ScreenToCanvas(pos);
        foreach (var b in buttons)
        {
            if (!b.rt.gameObject.activeSelf) continue;
            Vector2 center = ScreenToCanvas(RectTransformUtility.WorldToScreenPoint(null, b.rt.position));
            float r = b.radius * 1.15f;
            if ((cp - center).sqrMagnitude <= r * r) { pressed[(int)b.id] = true; return; }
        }
    }

    void Release(int id)
    {
        if (id == stickTouch) { stickTouch = -1; stickBase.anchoredPosition = new Vector2(260f, 240f); stickKnob.anchoredPosition = Vector2.zero; }
        if (id == lookTouch) lookTouch = -1;
        buttonTouches.Remove(id);
    }

    Vector2 ScreenToCanvas(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var local);
        // root растянут на весь экран с pivot по центру — переводим в координаты от левого нижнего угла
        return local + root.rect.size * 0.5f;
    }

    void UpdateVisuals()
    {
        var p = PlayerController.Instance;
        bool ariseAvail = HUD.AriseVisible;
        foreach (var b in buttons)
        {
            float ready = 1f;
            bool show = true;
            if (p)
            {
                switch (b.id)
                {
                    case Btn.Burst: ready = p.BurstReady01; break;
                    case Btn.Flurry: ready = p.FlurryReady01; break;
                    case Btn.Dash: ready = p.DashReady01; break;
                    case Btn.Fireball: show = PlayerController.FireballUnlocked; ready = p.FireballReady01; break;
                    case Btn.Summon: show = ShadowArmy.Slots.Count > 0; break;
                    case Btn.Arise: show = ariseAvail; break;
                }
            }
            if (b.rt.gameObject.activeSelf != show) b.rt.gameObject.SetActive(show);
            if (!show) continue;
            b.ring.fillAmount = ready;
            b.label.color = ready >= 1f ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            bool isHeld = buttonTouches.ContainsValue(b.id);
            b.rt.localScale = Vector3.Lerp(b.rt.localScale, Vector3.one * (isHeld ? 0.88f : 1f), Time.unscaledDeltaTime * 18f);
        }
        stickBase.GetComponent<Image>().color = new Color(1f, 1f, 1f, stickTouch >= 0 ? 0.6f : 0.4f);
    }

    // ================= ПРОЦЕДУРНЫЕ СПРАЙТЫ =================
    static Sprite Circle() => circle ? circle : (circle = MakeSprite(false));
    static Sprite Ring() => ringSprite ? ringSprite : (ringSprite = MakeSprite(true));

    static Sprite MakeSprite(bool ring)
    {
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S * 0.5f, S * 0.5f)) / (S * 0.5f);
                float a = Mathf.Clamp01((1f - d) * S * 0.5f);              // сглаженный край
                if (ring) a *= Mathf.Clamp01((d - 0.86f) * S * 0.5f);     // толщина кольца
                px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
    }
}
