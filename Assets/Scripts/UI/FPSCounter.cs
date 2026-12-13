using UnityEngine;
using UnityEngine.UI;

/// Счётчик кадров в секунду (включается в настройках, "SM_ShowFPS").
/// Обновляет текст 2 раза в секунду, чтобы не создавать мусор каждый кадр. Цвет: зелёный ≥ 50, жёлтый ≥ 30, красный ниже.
public class FPSCounter : MonoBehaviour
{
    static FPSCounter inst;
    Text label;
    int frames;
    float timer, worst = 999f;
    static readonly string[] cache = new string[241];

    public static bool Enabled
    {
        get => PlayerPrefs.GetInt("SM_ShowFPS", 1) == 1;
        set { PlayerPrefs.SetInt("SM_ShowFPS", value ? 1 : 0); PlayerPrefs.Save(); if (inst) inst.label.enabled = value; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst) return;
        var go = new GameObject("[FPS]");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<FPSCounter>();
    }

    void Awake()
    {
        var c = UIKit.MakeCanvas("FPS Canvas", 500);
        c.transform.SetParent(transform, false);
        label = UIKit.Label(c.transform, "", 26, Color.green, new Vector2(1f, 1f), new Vector2(-110f, -28f), new Vector2(200f, 40f), TextAnchor.MiddleRight, true);
        label.raycastTarget = false;
        label.enabled = Enabled;
    }

    void Update()
    {
        frames++;
        float dt = Time.unscaledDeltaTime;
        timer += dt;
        if (dt > 0f) worst = Mathf.Min(worst, 1f / dt);
        if (timer < 0.5f) return;
        int fps = Mathf.Clamp(Mathf.RoundToInt(frames / timer), 0, 240);
        frames = 0; timer = 0f; worst = 999f;
        if (!label.enabled) return;
        label.text = cache[fps] ??= fps + " FPS";
        label.color = fps >= 50 ? new Color(0.4f, 1f, 0.4f) : fps >= 30 ? new Color(1f, 0.9f, 0.3f) : new Color(1f, 0.35f, 0.3f);
    }
}
