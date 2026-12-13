#if UNITY_EDITOR && ENABLE_LEGACY_INPUT_MANAGER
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
    readonly int[] lastIds = new int[10];
    int lastCount;

    /// Есть ли сейчас виртуальный сенсорный экран от Unity Remote.
    public static bool HasDevice => screen != null && screen.added;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("RemoteTouchBridge");
        go.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(go);
        go.AddComponent<RemoteTouchBridge>();
    }

    void Update()
    {
        int n = Input.touchCount;
        if (n == 0 && lastCount == 0) return;
        if (screen == null || !screen.added) screen = InputSystem.AddDevice<Touchscreen>(DeviceName);

        int count = 0;
        for (int i = 0; i < n && i < lastIds.Length; i++)
        {
            Touch t = Input.GetTouch(i);
            int id = t.fingerId + 1; // 0 в Input System значит "нет касания"
            Queue(id, Convert(t.phase), t.position, t.deltaPosition);
            if (t.phase != UnityEngine.TouchPhase.Ended && t.phase != UnityEngine.TouchPhase.Canceled)
                lastIds[count++] = id;
        }

        // палец пропал без Ended (Remote отключился, потеря фокуса) — закрываем касание, чтобы джойстик не "залип"
        for (int i = 0; i < lastCount; i++)
        {
            bool still = false;
            for (int j = 0; j < count; j++) if (lastIds[j] == prevIds[i]) { still = true; break; }
            if (!still) Queue(prevIds[i], NewTouchPhase.Canceled, Vector2.zero, Vector2.zero);
        }
        System.Array.Copy(lastIds, prevIds, count);
        lastCount = count;
    }

    readonly int[] prevIds = new int[10];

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
        if (screen != null && screen.added) InputSystem.RemoveDevice(screen);
        screen = null;
    }

    static NewTouchPhase Convert(UnityEngine.TouchPhase phase)
    {
        switch (phase)
        {
            case UnityEngine.TouchPhase.Began: return NewTouchPhase.Began;
            case UnityEngine.TouchPhase.Moved: return NewTouchPhase.Moved;
            case UnityEngine.TouchPhase.Stationary: return NewTouchPhase.Stationary;
            case UnityEngine.TouchPhase.Ended: return NewTouchPhase.Ended;
            default: return NewTouchPhase.Canceled;
        }
    }
}
#endif
