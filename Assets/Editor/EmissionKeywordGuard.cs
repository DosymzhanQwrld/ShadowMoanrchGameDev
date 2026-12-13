using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// Unity иногда сам убирает ключ _EMISSION у URP-материалов при переимпорте (руны, портал),
/// и тогда в сборке они перестают светиться. Перед каждой сборкой возвращаем ключ всем
/// материалам в Assets/Materials, у которых задан ненулевой цвет свечения.
/// Меню: ShadowMonarch → Fix Emission Keywords.
public class EmissionKeywordGuard : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report) => Fix();

    [MenuItem("ShadowMonarch/Fix Emission Keywords")]
    public static void Fix()
    {
        int fixedCount = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m == null || !m.HasProperty("_EmissionColor")) continue;
            if (m.GetColor("_EmissionColor").maxColorComponent <= 0.001f || m.IsKeywordEnabled("_EMISSION")) continue;
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            fixedCount++;
        }
        if (fixedCount > 0) AssetDatabase.SaveAssets();
        Debug.Log($"[EmissionKeywordGuard] restored _EMISSION on {fixedCount} material(s)");
    }
}
