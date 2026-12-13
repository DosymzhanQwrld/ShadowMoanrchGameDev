using UnityEngine;
using UnityEngine.InputSystem;

/// Камера от третьего лица: вращение мышью, коллизия со стенами, тряска.
public class ThirdPersonCamera : MonoBehaviour
{
    public static ThirdPersonCamera Instance { get; private set; }
    public Transform target;
    public float distance = 6.5f, height = 1.7f, minPitch = -20f, maxPitch = 65f;
    public float sensitivity = 0.12f;
    public float Yaw { get; private set; }

    float pitch = 15f, curDist;
    static readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake()
    {
        Instance = this;
        sensitivity *= PlayerPrefs.GetFloat("SM_Sens", 1f);
        curDist = distance;
    }

    void Start() { if (target) Yaw = target.eulerAngles.y; }

    void LateUpdate()
    {
        if (!target) return;
        var mouse = Mouse.current;
        if (Cursor.lockState == CursorLockMode.Locked && mouse != null && !FX.Paused)
        {
            Vector2 d = mouse.delta.ReadValue();
            Yaw += d.x * sensitivity;
            pitch = Mathf.Clamp(pitch - d.y * sensitivity, minPitch, maxPitch);
        }
        if (TouchControls.Active && !FX.Paused)
        {
            // свайп по правой половине экрана; нормируем на высоту экрана
            Vector2 t = TouchControls.Look * (1080f / Mathf.Max(1, Screen.height));
            Yaw += t.x * sensitivity * 1.6f;
            pitch = Mathf.Clamp(pitch - t.y * sensitivity * 1.2f, minPitch, maxPitch);
        }
        var pad = Gamepad.current;
        if (pad != null && !FX.Paused)
        {
            Vector2 r = pad.rightStick.ReadValue();
            Yaw += r.x * 180f * Time.unscaledDeltaTime;
            pitch = Mathf.Clamp(pitch - r.y * 120f * Time.unscaledDeltaTime, minPitch, maxPitch);
        }

        Quaternion rot = Quaternion.Euler(pitch, Yaw, 0f);
        Vector3 pivot = target.position + Vector3.up * height;
        Vector3 back = rot * Vector3.back;

        float best = distance;
        int n = Physics.SphereCastNonAlloc(pivot, 0.3f, back, hits, distance, ~(1 << 2), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = hits[i];
            if (h.distance <= 0f || h.collider.GetComponentInParent<Health>()) continue;
            if (h.distance < best) best = h.distance;
        }
        curDist = best < curDist ? best : Mathf.Lerp(curDist, best, Time.unscaledDeltaTime * 4f);
        Vector3 pos = pivot + back * Mathf.Max(0.8f, curDist);

        float tr = FX.Trauma;
        if (tr > 0f)
        {
            FX.Trauma = Mathf.Max(0f, tr - Time.unscaledDeltaTime * 1.6f);
            float s = tr * tr, tt = Time.unscaledTime * 30f;
            pos += rot * new Vector3(Mathf.PerlinNoise(tt, 0f) - 0.5f, Mathf.PerlinNoise(0f, tt) - 0.5f, 0f) * s * 1.2f;
            rot *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(tt, tt) - 0.5f) * s * 8f);
        }
        transform.SetPositionAndRotation(pos, rot);
    }
}
