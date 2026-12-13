using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// Помощник для построения uGUI из кода (Расул: здесь общий стиль — цвета, кнопки, полосы).
public static class UIKit
{
    public static readonly Color Purple = new(0.55f, 0.35f, 1f);
    public static readonly Color Gold = new(1f, 0.8f, 0.4f);
    public static readonly Color PanelColor = new(0.03f, 0.02f, 0.07f, 0.82f);
    public static readonly Color ButtonColor = new(0.09f, 0.06f, 0.18f, 0.92f);

    static Font font;
    public static Font Font => font ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

    // ================= СКРУГЛЁННЫЕ СПРАЙТЫ =================
    static Sprite roundFill, roundRing;

    /// Белый скруглённый квадрат (или только его контур), генерируется в коде и режется на 9 частей.
    static Sprite Rounded(bool ring)
    {
        var cached = ring ? roundRing : roundFill;
        if (cached) return cached;
        const int n = 64; const float r = 18f, line = 2.2f;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = ring ? "ui_ring" : "ui_round" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // расстояние до края скруглённого прямоугольника (внутри положительное)
                float dx = Mathf.Max(r - (x + 0.5f), (x + 0.5f) - (n - r), 0f);
                float dy = Mathf.Max(r - (y + 0.5f), (y + 0.5f) - (n - r), 0f);
                float edge = dx > 0f || dy > 0f ? r - Mathf.Sqrt(dx * dx + dy * dy)
                                                : Mathf.Min(x + 0.5f, n - x - 0.5f, y + 0.5f, n - y - 0.5f);
                float a = Mathf.Clamp01(edge + 0.5f);
                if (ring) a *= Mathf.Clamp01(line - edge + 0.5f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        var s = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
        if (ring) roundRing = s; else roundFill = s;
        return s;
    }

    /// Делает углы картинки круглыми. sharpness больше — радиус меньше.
    public static void Round(Image img, float sharpness = 1f)
    {
        img.sprite = Rounded(false);
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = sharpness;
    }

    public static Canvas MakeCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        var s = go.GetComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1920f, 1080f);
        s.matchWidthOrHeight = 0.5f;
        EnsureEventSystem();
        return c;
    }

    public static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindAnyObjectByType<EventSystem>()) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static RectTransform Stretch(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    public static Image Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color c, bool outline = false)
    {
        var img = Rect(name, parent, anchor, pos, size).gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        if (outline)
        {
            Round(img);
            Border(img.rectTransform, new Color(Purple.r, Purple.g, Purple.b, 0.7f), 2f);
        }
        return img;
    }

    // Скруглённая рамка поверх картинки (толщина — часть спрайта, w меньше 2 делает её тоньше)
    public static void Border(RectTransform rt, Color c, float w)
    {
        var e = Stretch("Border", rt).gameObject.AddComponent<Image>();
        e.sprite = Rounded(true);
        e.type = Image.Type.Sliced;
        e.pixelsPerUnitMultiplier = 2f / Mathf.Max(1f, w);
        e.color = c;
        e.raycastTarget = false;
    }

    public static Image FullScreen(Transform parent, string name, Color c)
    {
        var img = Stretch(name, parent).gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    public static Text Label(Transform parent, string text, int size, Color c, Vector2 anchor, Vector2 pos, Vector2 box,
                             TextAnchor align = TextAnchor.MiddleCenter, bool glow = false)
    {
        var t = Rect("Text", parent, anchor, pos, box).gameObject.AddComponent<Text>();
        t.font = Font;
        t.text = text;
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
        sh.effectDistance = new Vector2(2f, -2f);
        if (glow)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(Purple.r, Purple.g, Purple.b, 0.8f);
            o.effectDistance = new Vector2(2.5f, -2.5f);
        }
        return t;
    }

    public static Button Button(Transform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size, Action onClick, int fontSize = 30)
    {
        var img = Panel(parent, "Button_" + text, anchor, pos, size, ButtonColor, true);
        img.raycastTarget = true;
        var b = img.gameObject.AddComponent<Button>();
        var cb = b.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(2.2f, 1.8f, 3.2f, 1f);
        cb.selectedColor = Color.white;
        cb.pressedColor = new Color(3f, 2.5f, 4f, 1f);
        cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        cb.fadeDuration = 0.08f;
        b.colors = cb;
        // блик сверху и золотая черта снизу
        var shine = Panel(img.transform, "Shine", new Vector2(0.5f, 0.5f), new Vector2(0f, size.y * 0.22f), new Vector2(size.x - 12f, size.y * 0.42f), new Color(0.75f, 0.6f, 1f, 0.09f));
        Round(shine, 1.5f);
        var line = Panel(img.transform, "Accent", new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(size.x * 0.4f, 3f), new Color(Gold.r, Gold.g, Gold.b, 0.85f));
        Round(line, 8f);
        img.gameObject.AddComponent<UIButtonFeel>();
        Label(img.transform, text, fontSize, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        b.onClick.AddListener(() => { SoundBank.Play("click", 0.6f); onClick?.Invoke(); });
        return b;
    }

    public static Slider Slider(Transform parent, Vector2 anchor, Vector2 pos, float width, float value, Action<float> onChange)
    {
        var root = Rect("Slider", parent, anchor, pos, new Vector2(width, 22f));
        var bg = Stretch("Background", root).gameObject.AddComponent<Image>();
        bg.color = new Color(0.1f, 0.08f, 0.18f, 1f);
        Round(bg, 3f);
        var fillArea = Stretch("FillArea", root);
        var fill = Stretch("Fill", fillArea);
        var sliderFill = fill.gameObject.AddComponent<Image>();
        sliderFill.color = Purple;
        Round(sliderFill, 3f);
        var handleArea = Stretch("HandleArea", root);
        var handle = Rect("Handle", handleArea, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22f, 0f));
        handle.sizeDelta = new Vector2(30f, 12f);
        var hImg = handle.gameObject.AddComponent<Image>();
        hImg.color = Color.white;
        Round(hImg, 1.2f);
        var s = root.gameObject.AddComponent<Slider>();
        s.fillRect = fill;
        s.handleRect = handle;
        s.targetGraphic = hImg;
        s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        s.minValue = 0f; s.maxValue = 1f;
        s.value = value;
        s.onValueChanged.AddListener(v => onChange?.Invoke(v));
        return s;
    }

    /// Полоса (HP и т.п.). Возвращает RectTransform заливки; trail — «отстающая» белая полоса урона.
    public static RectTransform Bar(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color fill, out RectTransform trail)
    {
        var bg = Panel(parent, "Bar", anchor, pos, size, new Color(0.02f, 0.02f, 0.04f, 0.9f), true);
        trail = Stretch("Trail", bg.transform);
        var ti = trail.gameObject.AddComponent<Image>(); ti.color = new Color(1f, 0.95f, 0.85f, 0.7f); ti.raycastTarget = false;
        var f = Stretch("Fill", bg.transform);
        var fi = f.gameObject.AddComponent<Image>(); fi.color = fill; fi.raycastTarget = false;
        Round(fi, 3f);
        var hl = Stretch("Highlight", f);
        hl.anchorMin = new Vector2(0f, 0.55f);
        var hi = hl.gameObject.AddComponent<Image>(); hi.color = new Color(1f, 1f, 1f, 0.12f); hi.raycastTarget = false;
        return f;
    }

    public static void SetFill(RectTransform fill, float v)
    {
        if (fill) fill.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
    }
}
