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

    struct Finger { public int id; public Vector2 pos; }
    // fingerId из Unity Remote -> наше касание (уникальный id + последняя позиция), пока палец на экране
    readonly Dictionary<int, Finger> active = new Dictionary<int, Finger>();
    readonly List<int> gone = new List<int>();
    readonly HashSet<int> seen = new HashSet<int>();
    // Каждое новое касание получает новый id, как на настоящем телефоне. Unity Remote всегда даёт fingerId 0,
    // а повтор одного id путал Touchscreen: "висящая" копия касания держала джойстик, и игрок шёл сам.
    static int nextId;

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
        if (n == 0 && active.Count == 0)
        {
            // Пальцев нет, а на устройстве остались "висящие" касания — сбрасываем его целиком,
            // иначе игра считает, что палец держит джойстик, и игрок идёт сам.
            if (screen != null && screen.added && HasStuckTouch()) InputSystem.ResetDevice(screen);
            return;
        }
        if (screen == null || !screen.added) screen = InputSystem.AddDevice<Touchscreen>(DeviceName);


        seen.Clear();
        for (int i = 0; i < n; i++)
        {
            Touch t = Input.GetTouch(i);
            seen.Add(t.fingerId);
            bool finished = t.phase == UnityEngine.TouchPhase.Ended || t.phase == UnityEngine.TouchPhase.Canceled;
            bool known = active.TryGetValue(t.fingerId, out var f);
            if (!known)
            {
                // новое касание (или мы пропустили его Began) — открываем его с новым id
                f = new Finger { id = NewId(), pos = t.position };
                Queue(f.id, NewTouchPhase.Began, t.position, Vector2.zero);
            }
            if (finished)
            {
                // Отпускание всегда шлём как Ended в последней точке пальца: Canceled или позиция (0,0)
                // ломают клик в uGUI — кнопка нажимается, но onClick не вызывается.
                Vector2 pos = t.position == Vector2.zero ? f.pos : t.position;
                Queue(f.id, NewTouchPhase.Ended, pos, Vector2.zero);
                active.Remove(t.fingerId);
            }
            else
            {
                if (known)
                    Queue(f.id, t.phase == UnityEngine.TouchPhase.Stationary ? NewTouchPhase.Stationary : NewTouchPhase.Moved,
                          t.position, t.deltaPosition);
                f.pos = t.position;
                active[t.fingerId] = f;
            }
        }

        // Палец пропал без Ended (Unity Remote так делает, особенно при низком FPS) — закрываем касание
        // как Ended в последней точке: так засчитывается клик по кнопке меню и джойстик не "залипает".
        gone.Clear();
        foreach (var kv in active) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (int finger in gone)
        {
            Queue(active[finger].id, NewTouchPhase.Ended, active[finger].pos, Vector2.zero);
            active.Remove(finger);
        }
    }

    static int NewId()
    {
        nextId = nextId >= 1000000 ? 1 : nextId + 1; // 0 в Input System значит "нет касания"
        return nextId;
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

    static bool HasStuckTouch()
    {
        foreach (var t in screen.touches)
        {
            var p = t.phase.ReadValue();
            if (p == NewTouchPhase.Began || p == NewTouchPhase.Moved || p == NewTouchPhase.Stationary) return true;
        }
        return false;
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
