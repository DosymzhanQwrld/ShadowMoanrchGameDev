using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Главное меню: 3D-фон с армией теней, новая игра, продолжить, выбор подземелья, настройки, команда.
public class MainMenu : MonoBehaviour
{
    [Header("3D фон")]
    public UnitDef heroDef;
    public UnitDef[] shadowDefs;
    public Transform heroSpot;
    public Transform[] shadowSpots;
    public Transform orbitCenter;
    public float orbitRadius = 13f, orbitHeight = 3.5f, orbitSpeed = 3f;

    static readonly string[] DungeonNames = { "Руины Небесных Врат", "Тронный Зал Демонов", "Адская Цитадель" };

    Camera cam;
    Transform root;
    GameObject mainPanel, levelPanel, settingsPanel, creditsPanel;
    Image fade;
    bool loading;

    void Start()
    {
        FX.ResetTime();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        DynamicGI.UpdateEnvironment();
        SoundBank.PlayMusic("music_menu", 0.5f);
        cam = Camera.main;
        SpawnBackdrop();
        BuildUI();
    }

    void SpawnBackdrop()
    {
        if (heroDef && heroSpot) MakeRig(heroDef, heroSpot, false, false);
        if (shadowDefs == null || shadowSpots == null) return;
        for (int i = 0; i < shadowSpots.Length; i++)
        {
            var d = shadowDefs.Length > 0 ? shadowDefs[i % shadowDefs.Length] : null;
            if (d && shadowSpots[i]) MakeRig(d, shadowSpots[i], true, true);
        }
    }

    static void MakeRig(UnitDef d, Transform spot, bool shadow, bool kneel)
    {
        var go = new GameObject((shadow ? "Shadow_" : "") + d.displayName);
        go.transform.SetPositionAndRotation(spot.position, spot.rotation);
        var rig = go.AddComponent<CharacterRig>();
        rig.Build(d, shadow);
        if (kneel) rig.Kneel(1e6f);
    }

    void Update()
    {
        if (!cam || !orbitCenter) return;
        float a = Time.time * orbitSpeed * Mathf.Deg2Rad;
        Vector3 c = orbitCenter.position;
        cam.transform.position = c + new Vector3(Mathf.Sin(a) * orbitRadius * 0.4f - 2.5f,
                                                 orbitHeight + Mathf.Sin(a * 0.6f) * 0.6f,
                                                 -orbitRadius + Mathf.Cos(a * 0.8f) * 1.5f);
        cam.transform.LookAt(c + Vector3.up * 2.2f + Vector3.left * 3.2f);
    }

    // ================= UI =================
    void BuildUI()
    {
        var canvas = UIKit.MakeCanvas("Menu Canvas", 10);
        root = canvas.transform;
        Vector2 L = new(0f, 0.5f), C = new(0.5f, 0.5f);

        var side = UIKit.Panel(root, "Side", L, new Vector2(340f, 0f), new Vector2(680f, 1200f), new Color(0.01f, 0.005f, 0.03f, 0.72f));
        UIKit.Border(side.rectTransform, new Color(0.55f, 0.35f, 1f, 0.45f), 2f);

        UIKit.Label(root, "SHADOW", 104, Color.white, L, new Vector2(340f, 360f), new Vector2(660f, 110f), TextAnchor.MiddleCenter, true);
        UIKit.Label(root, "MONARCH", 104, new Color(0.75f, 0.6f, 1f), L, new Vector2(340f, 260f), new Vector2(660f, 110f), TextAnchor.MiddleCenter, true);
        UIKit.Label(root, "—  A R I S E  —", 30, new Color(0.6f, 0.75f, 1f), L, new Vector2(340f, 180f), new Vector2(660f, 40f));

        mainPanel = new GameObject("Main", typeof(RectTransform));
        mainPanel.transform.SetParent(root, false);
        StretchRect(mainPanel);
        int unlocked = PlayerPrefs.GetInt("SM_Unlocked", 0);
        bool hasSave = PlayerPrefs.HasKey("SM_Unlocked");
        string[] labels = { "НОВАЯ ИГРА", "ПРОДОЛЖИТЬ", "ПОДЗЕМЕЛЬЯ", "НАСТРОЙКИ", "КОМАНДА", "ВЫХОД" };
        System.Action[] actions =
        {
            () => { ShadowArmy.ResetAll(); PlayerPrefs.SetInt("SM_Unlocked", 0); Load("Dungeon1"); },
            () => Load("Dungeon" + (unlocked + 1)),
            () => Show(levelPanel),
            () => Show(settingsPanel),
            () => Show(creditsPanel),
            Quit
        };
        for (int i = 0; i < labels.Length; i++)
        {
            var b = UIKit.Button(mainPanel.transform, labels[i], L, new Vector2(340f, 70f - i * 82f), new Vector2(440f, 66f), actions[i], 28);
            if (i == 1) b.interactable = hasSave;
        }
        UIKit.Label(root, "v1.0  •  ShadowMonarch Team", 18, new Color(1f, 1f, 1f, 0.4f), new Vector2(0f, 0f), new Vector2(170f, 30f), new Vector2(320f, 30f));

        // выбор подземелья
        levelPanel = Window("ВЫБОР ПОДЗЕМЕЛЬЯ", out var lp);
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var b = UIKit.Button(lp, $"{i + 1}.  {DungeonNames[i]}" + (i > unlocked ? "   (закрыто)" : ""), C, new Vector2(0f, 120f - i * 90f), new Vector2(620f, 72f), () => Load("Dungeon" + (idx + 1)), 28);
            b.interactable = i <= unlocked;
        }
        UIKit.Button(lp, "НАЗАД", C, new Vector2(0f, -200f), new Vector2(300f, 60f), () => Show(mainPanel), 26);

        // настройки
        settingsPanel = Window("НАСТРОЙКИ", out var sp);
        UIKit.Label(sp, "Громкость", 28, Color.white, C, new Vector2(-220f, 110f), new Vector2(300f, 40f), TextAnchor.MiddleLeft);
        UIKit.Slider(sp, C, new Vector2(150f, 110f), 360f, PlayerPrefs.GetFloat("SM_Volume", 0.8f), v => { AudioListener.volume = v; PlayerPrefs.SetFloat("SM_Volume", v); });
        UIKit.Label(sp, "Чувствительность мыши", 28, Color.white, C, new Vector2(-220f, 30f), new Vector2(300f, 40f), TextAnchor.MiddleLeft);
        UIKit.Slider(sp, C, new Vector2(150f, 30f), 360f, Mathf.InverseLerp(0.2f, 3f, PlayerPrefs.GetFloat("SM_Sens", 1f)), v => PlayerPrefs.SetFloat("SM_Sens", Mathf.Lerp(0.2f, 3f, v)));
        Text fsText = null;
        var fsBtn = UIKit.Button(sp, "", C, new Vector2(0f, -60f), new Vector2(460f, 64f), () =>
        {
            Screen.fullScreen = !Screen.fullScreen;
            fsText.text = !Screen.fullScreen ? "Полный экран: ВКЛ" : "Полный экран: ВЫКЛ";
        }, 26);
        fsText = fsBtn.GetComponentInChildren<Text>();
        fsText.text = Screen.fullScreen ? "Полный экран: ВКЛ" : "Полный экран: ВЫКЛ";
        UIKit.Button(sp, "НАЗАД", C, new Vector2(0f, -200f), new Vector2(300f, 60f), () => { PlayerPrefs.Save(); Show(mainPanel); }, 26);

        // команда
        creditsPanel = Window("КОМАНДА", out var cp);
        UIKit.Label(cp,
            "Досымжан — лидер: игрок, движок, окружение, эффекты, звук, анимации\n\n" +
            "Сержан — враги, боссы и искусственный интеллект\n\n" +
            "Расул — UI/UX: главное меню и интерфейс",
            26, Color.white, C, new Vector2(0f, 40f), new Vector2(900f, 260f));
        UIKit.Button(cp, "НАЗАД", C, new Vector2(0f, -200f), new Vector2(300f, 60f), () => Show(mainPanel), 26);

        fade = UIKit.FullScreen(root, "Fade", Color.black);
        StartCoroutine(FadeIn());
    }

    static void StretchRect(GameObject go)
    {
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    GameObject Window(string title, out Transform content)
    {
        var bg = UIKit.FullScreen(root, title, new Color(0f, 0f, 0.02f, 0.6f));
        bg.raycastTarget = true;
        var win = UIKit.Panel(bg.transform, "Window", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 600f), UIKit.PanelColor, true);
        UIKit.Label(win.transform, title, 50, new Color(0.8f, 0.7f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 230f), new Vector2(880f, 70f), TextAnchor.MiddleCenter, true);
        content = win.transform;
        bg.gameObject.SetActive(false);
        return bg.gameObject;
    }

    void Show(GameObject panel)
    {
        foreach (var p in new[] { levelPanel, settingsPanel, creditsPanel }) p.SetActive(p == panel);
        mainPanel.SetActive(panel == mainPanel);
    }

    void Load(string scene)
    {
        if (loading) return;
        loading = true;
        StartCoroutine(FadeOut(scene));
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    IEnumerator FadeIn()
    {
        float t = 0f;
        while (t < 1.2f) { t += Time.unscaledDeltaTime; fade.color = new Color(0f, 0f, 0f, 1f - t / 1.2f); yield return null; }
        fade.color = Color.clear;
    }

    IEnumerator FadeOut(string scene)
    {
        fade.raycastTarget = true;
        SoundBank.Play("summon", 0.8f, 0.8f);
        float t = 0f;
        while (t < 0.9f) { t += Time.unscaledDeltaTime; fade.color = new Color(0f, 0f, 0f, t / 0.9f); yield return null; }
        SceneManager.LoadScene(scene);
    }
}
