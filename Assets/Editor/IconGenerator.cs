using System.IO;
using UnityEditor;
using UnityEngine;

/// Процедурная иконка приложения "Shadow Monarch" (как и всё остальное в проекте — без готовых картинок).
/// Меню: ShadowMonarch → Generate App Icon. Рисует 1024×1024 PNG: тёмный фиолетовый фон, светящееся кольцо,
/// корона и два голубых глаза "тени", сохраняет в Assets/Textures/AppIcon.png и ставит иконкой по умолчанию.
public static class IconGenerator
{
    const int N = 1024;
    public const string Path = "Assets/Textures/AppIcon.png";

    [MenuItem("ShadowMonarch/Generate App Icon")]
    public static void Generate()
    {
        var px = new Color[N * N];
        Color bgIn = new(0.20f, 0.06f, 0.42f), bgOut = new(0.02f, 0.01f, 0.05f);
        Color violet = new(0.62f, 0.32f, 1f), eye = new(0.45f, 0.85f, 1f);

        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f; // -1..1, v вверх
                float r = Mathf.Sqrt(u * u + v * v);

                // фон: радиальный градиент + лёгкий шум-туман
                float fog = Mathf.PerlinNoise(u * 3f + 11f, v * 3f + 5f) * 0.25f;
                Color c = Color.Lerp(bgIn, bgOut, Mathf.Clamp01(r * 0.95f - fog * 0.3f));

                // светящееся кольцо
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.035f, 2f));
                float ringGlow = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.16f, 2f)) * 0.35f;
                c += violet * (ring * 1.1f + ringGlow);

                // силуэт головы в капюшоне (тёмная капля) — на него ложатся глаза
                float head = Ellipse(u, v + 0.05f, 0.42f, 0.5f);
                float hood = Mathf.Clamp01(1f - head) ;
                c = Color.Lerp(c, new Color(0.01f, 0.0f, 0.03f), Mathf.Clamp01(hood * 6f) * 0.92f);
                c += violet * Mathf.Exp(-Mathf.Pow((head - 1f) / 0.05f, 2f)) * 0.6f; // контур капюшона

                // корона: основание + 3 зубца
                float crown = Crown(u, v - 0.52f);
                c = Color.Lerp(c, new Color(0.85f, 0.7f, 1f), crown);
                c += violet * Mathf.Clamp01(Crown(u * 0.92f, (v - 0.52f) * 0.92f) - crown) * 0.8f;

                // глаза: две вытянутые голубые искры + свечение
                float e = Mathf.Max(Eye(u + 0.17f, v), Eye(-(u - 0.17f), v));
                float eGlow = Mathf.Max(EyeGlow(u + 0.17f, v), EyeGlow(u - 0.17f, v));
                c += eye * (e * 1.6f + eGlow * 0.55f);

                // мягкая виньетка по углам (иконка обрезается кругом/сквиркелом на телефоне)
                c *= Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((r - 0.95f) * 2f));
                c.a = 1f;
                px[y * N + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
            }

        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        Directory.CreateDirectory("Assets/Textures");
        File.WriteAllBytes(Path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate);

        var imp = (TextureImporter)AssetImporter.GetAtPath(Path);
        imp.textureType = TextureImporterType.Default;
        imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 1024;
        imp.SaveAndReimport();

        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
        PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
        Debug.Log("[IconGenerator] App icon generated: " + Path);
    }

    // 1 внутри эллипса, плавно спадает наружу (значение = "радиус" эллипса)
    static float Ellipse(float u, float v, float a, float b) => Mathf.Sqrt(u * u / (a * a) + v * v / (b * b));

    static float Crown(float u, float v)
    {
        // основание: полоса
        float band = Smooth(Mathf.Abs(u), 0.30f) * Smooth(Mathf.Abs(v + 0.02f), 0.05f);
        // зубцы: треугольники над полосой
        float spikes = 0f;
        float[] xs = { -0.22f, 0f, 0.22f };
        float[] hs = { 0.17f, 0.24f, 0.17f };
        for (int i = 0; i < 3; i++)
        {
            float t = (v - 0.02f) / hs[i];                    // 0 у основания .. 1 у вершины
            if (t < 0f || t > 1f) continue;
            float half = 0.085f * (1f - t);
            spikes = Mathf.Max(spikes, Smooth(Mathf.Abs(u - xs[i]), half));
        }
        return Mathf.Max(band, spikes);
    }

    static float Eye(float u, float v)
    {
        // вытянутая к виску щель, слегка наклонена
        float tilt = v - u * 0.25f;
        return Smooth(Ellipse(u, tilt, 0.11f, 0.028f), 1f);
    }

    static float EyeGlow(float u, float v)
    {
        float d = Ellipse(u, v, 0.2f, 0.09f);
        return Mathf.Exp(-d * d * 1.6f);
    }

    // 1 внутри (x < edge), 0 снаружи, сглаженный край ~2 px
    static float Smooth(float x, float edge) => Mathf.Clamp01((edge - x) * N * 0.25f);
}
