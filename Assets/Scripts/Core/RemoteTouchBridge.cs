#if UNITY_EDITOR && ENABLE_LEGACY_INPUT_MANAGER
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using NewTouchPhase = UnityEngine.InputSystem.TouchPhase;

/// Мост касаний для Unity Remote 5 (только в редакторе).
/// Unity Remote присылает касания телефона в СТАРЫЙ Input Manager (Input.touches), а наша игра читает
/// новую Input System (Touchscreen). Мост каждый кадр копирует Input.touches в виртуальное устройство
/// "RemoteTouch", поэтому TouchControls, кнопки и меню (InputSystemUIInputModule) работают с iPhone.
/// Нужен Player Settings → Active Input Handling = Both (иначе ENABLE_LEGACY_INPUT_MANAGER не определён).
public class RemoteTouchBridge : MonoBehaviour
{
    public const string DeviceName = "RemoteTouch";
    static Touchscreen screen;

    // id касания -> последняя позиция пальца (касания, которые ещё не закончились)
    readonly Dictionary<int, Vector2> active = new Dictionary<int, Vector2>();
    readonly List<int> gone = new List<int>();
    readonly HashSet<int> seen = new HashSet<int>();

    /// Есть ли сейчас виртуальный сенсорный экран от Unity Remote.
    public static bool HasDevice => screen != null && screen.added;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        // Input System переживает перезагрузку скриптов вместе со всеми устройствами, а наша static-ссылка — нет.
        // Без этой чистки каждый запуск добавлял RemoteTouch1, RemoteTouch2... и игра читала мёртвое устройство.
        RemoveStaleDevices();
        var go = new GameObject("RemoteTouchBridge");
        go.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(go);
        go.AddComponent<RemoteTouchBridge>();

        // Пока играешь на телефоне, окно Unity часто не в фокусе. По умолчанию Input System тогда
        // выбрасывает касания (Pointer respects Game View focus) — разрешаем вводу всегда идти в игру.
        // В проекте нет ассета InputSettings, так что это меняет только настройки в памяти редактора.
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Application.runInBackground = true;
    }

    void Update()
    {
        int n = Input.touchCount;
        if (n == 0 && active.Count == 0) return;
        if (screen == null || !screen.added) screen = InputSystem.AddDevice<Touchscreen>(DeviceName);

        seen.Clear();
        for (int i = 0; i < n; i++)
        {
            Touch t = Input.GetTouch(i);
            int id = t.fingerId + 1; // 0 в Input System значит "нет касания"
            seen.Add(id);
            bool finished = t.phase == UnityEngine.TouchPhase.Ended || t.phase == UnityEngine.TouchPhase.Canceled;
            if (finished)
            {
                // Отпускание всегда шлём как Ended в последней точке пальца: Canceled или позиция (0,0)
                // ломают клик в uGUI — кнопка нажимается, но onClick не вызывается.
                Vector2 pos = t.position;
                if (pos == Vector2.zero && active.TryGetValue(id, out var last)) pos = last;
                Queue(id, NewTouchPhase.Ended, pos, Vector2.zero);
                active.Remove(id);
            }
            else
            {
                Queue(id, t.phase == UnityEngine.TouchPhase.Began ? NewTouchPhase.Began
                        : t.phase == UnityEngine.TouchPhase.Moved ? NewTouchPhase.Moved : NewTouchPhase.Stationary,
                      t.position, t.deltaPosition);
                active[id] = t.position;
            }
        }

        // Палец пропал без Ended (Unity Remote так делает, особенно при низком FPS) — закрываем касание
        // как Ended в последней точке: так засчитывается клик по кнопке меню и джойстик не "залипает".
        gone.Clear();
        foreach (var kv in active) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (int id in gone)
        {
            Queue(id, NewTouchPhase.Ended, active[id], Vector2.zero);
            active.Remove(id);
        }
    }

    static void Queue(int id, NewTouchPhase phase, Vector2 pos, Vector2 delta)
    {
        InputSystem.QueueStateEvent(screen, new TouchState
        {
            touchId = id,
            phase = phase,
            position = pos,
            delta = delta,
            pressure = 1f
        });
    }

    void OnDestroy()
    {
        RemoveStaleDevices();
    }

    static void RemoveStaleDevices()
    {
        for (int i = InputSystem.devices.Count - 1; i >= 0; i--)
        {
            var d = InputSystem.devices[i];
            if (d is Touchscreen && d.name.StartsWith(DeviceName)) InputSystem.RemoveDevice(d);
        }
        screen = null;
    }
}
#endif
