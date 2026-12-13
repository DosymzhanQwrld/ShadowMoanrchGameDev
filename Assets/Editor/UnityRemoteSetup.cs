using UnityEditor;
using UnityEngine;

/// Настройки Unity Remote 5 ставятся автоматически при открытии проекта (на любом ноутбуке):
///  - Device = Any iOS Device, если устройство ещё не выбрано;
///  - Compression = JPEG и Resolution = Normal — по умолчанию Unity шлёт картинку в половинном
///    разрешении (Downsize), и текст на iPhone размыт. PNG чётче, но кодирование PNG каждого кадра
///    роняет FPS до 5-10, поэтому JPEG.
/// Эти значения хранятся в UserSettings (не в git), поэтому их и выставляет скрипт.
/// Меню: ShadowMonarch → Unity Remote → iOS (sharp) / Android (sharp).
[InitializeOnLoad]
public static class UnityRemoteSetup
{
    const string Done = "SM_UnityRemoteSetup_v2";

    static UnityRemoteSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorPrefs.GetBool(Done, false)) return;
            Apply(string.IsNullOrEmpty(EditorSettings.unityRemoteDevice) || EditorSettings.unityRemoteDevice == "None"
                ? "Any iOS Device" : EditorSettings.unityRemoteDevice);
            EditorPrefs.SetBool(Done, true);
        };
    }

    [MenuItem("ShadowMonarch/Unity Remote/iOS (sharp)")]
    static void IOS() => Apply("Any iOS Device");

    [MenuItem("ShadowMonarch/Unity Remote/Android (sharp)")]
    static void Android() => Apply("Any Android Device");

    static void Apply(string device)
    {
        EditorSettings.unityRemoteDevice = device;
        EditorSettings.unityRemoteCompression = "JPEG";
        EditorSettings.unityRemoteResolution = "Normal";
        Debug.Log($"[UnityRemoteSetup] Unity Remote: device={device}, compression=JPEG, resolution=Normal");
    }
}
