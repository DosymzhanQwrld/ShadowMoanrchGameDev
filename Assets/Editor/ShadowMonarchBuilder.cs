using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// Генератор проекта: материалы, текстуры, юниты, 4 сцены (меню + 3 подземелья), настройки сборки.
/// Меню: ShadowMonarch → Build Everything. Существующие ассеты юнитов НЕ перезаписываются.
public static class ShadowMonarchBuilder
{
    const string Root = "Assets";
    static Transform env;
    static System.Random rnd;
    static Texture2D texTiles, texRock, texLava, texLavaEmit;

    class U { public UnitDef player, ghoul, sentinel, knight, imp, warden, caster, demon, shaman, soldier, brute, colossus; }

    // ================= МЕНЮ =================
    [MenuItem("ShadowMonarch/Build Everything", priority = 0)]
    public static void BuildAll()
    {
        var u = Prepare();
        BuildDungeon1(u);
        BuildDungeon2(u);
        BuildDungeon3(u);
        BuildMenu(u);
        SetBuildScenes();
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene($"{Root}/Scenes/MainMenu.unity");
        Debug.Log("<color=#a070ff>ShadowMonarch: все сцены построены.</color>");
    }

    [MenuItem("ShadowMonarch/Rebuild/Main Menu")] static void RM() { BuildMenu(Prepare()); Reopen("MainMenu"); }
    [MenuItem("ShadowMonarch/Rebuild/Dungeon 1")] static void R1() { BuildDungeon1(Prepare()); Reopen("Dungeon1"); }
    [MenuItem("ShadowMonarch/Rebuild/Dungeon 2")] static void R2() { BuildDungeon2(Prepare()); Reopen("Dungeon2"); }
    [MenuItem("ShadowMonarch/Rebuild/Dungeon 3")] static void R3() { BuildDungeon3(Prepare()); Reopen("Dungeon3"); }
    // Переоткрываем сохранённую сцену с диска, чтобы ссылки на ассеты были свежими
    static void Reopen(string scene) { AssetDatabase.SaveAssets(); EditorSceneManager.OpenScene($"{Root}/Scenes/{scene}.unity"); }
    [MenuItem("ShadowMonarch/Reset Save (shadows + progress)")]
    static void ResetSave() { PlayerPrefs.DeleteKey("SM_Shadows"); PlayerPrefs.DeleteKey("SM_Unlocked"); Debug.Log("Сохранение сброшено"); }

    static U Prepare()
    {
        foreach (var f in new[] { "Scenes", "Materials", "Textures", "Settings", "Meshes", "Resources", "Resources/SM", "Resources/Units" })
            EnsureFolder($"{Root}/{f}");
        CoreMaterials();
        Textures();
        return Units();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ================= МАТЕРИАЛЫ =================
    static Material LoadOrCreate(string path, string shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find(shader);
        if (m && m.shader == sh) return m;
        if (m) AssetDatabase.DeleteAsset(path);
        m = new Material(sh);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void CoreMaterials()
    {
        var lit = LoadOrCreate($"{Root}/Resources/SM/M_LitTemplate.mat", "Universal Render Pipeline/Lit");
        lit.EnableKeyword("_EMISSION");
        lit.SetColor("_EmissionColor", Color.black);
        lit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(lit);
        ParticleMat($"{Root}/Resources/SM/M_FXAdd.mat", true);
        ParticleMat($"{Root}/Resources/SM/M_FXAlpha.mat", false);
    }

    static void ParticleMat(string path, bool additive)
    {
        var m = LoadOrCreate(path, "Universal Render Pipeline/Particles/Unlit");
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_Cull", 0f);
        m.SetColor("_BaseColor", Color.white);
        BaseShaderGUI.SetMaterialKeywords(m);
        EditorUtility.SetDirty(m);
    }

    static Material LitMat(string name, Color c, float smooth = 0.15f, float metal = 0f, Texture2D tex = null, Vector2? tiling = null, Color? emission = null, Texture2D emitTex = null)
    {
        var m = LoadOrCreate($"{Root}/Materials/{name}.mat", "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.SetTexture("_EmissionMap", emitTex);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Glow(string name, Color c, float intensity) => LitMat(name, c * 0.3f, 0.5f, 0f, null, null, c * intensity);

    static Material Skybox(string name, Color sky, Color ground, float thickness, float exposure, float sunSize = 0.03f)
    {
        var m = LoadOrCreate($"{Root}/Settings/{name}.mat", "Skybox/Procedural");
        m.SetColor("_SkyTint", sky);
        m.SetColor("_GroundColor", ground);
        m.SetFloat("_AtmosphereThickness", thickness);
        m.SetFloat("_Exposure", exposure);
        m.SetFloat("_SunSize", sunSize);
        EditorUtility.SetDirty(m);
        return m;
    }

    // Панорамное небо из градиента + облака (процедурный skybox не умеет красное небо)
    static Material GradientSky(string name, Color top, Color horizon, Color bottom, Color cloud, float exposure)
    {
        string texPath = $"{Root}/Textures/T_{name}.png";
        const int W = 1024, H = 512;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)W, v = y / (float)H, e = v * 2f - 1f;
                Color c = e >= 0f ? Color.Lerp(horizon, top, Mathf.Pow(e, 0.45f)) : Color.Lerp(horizon, bottom, Mathf.Pow(-e, 0.3f));
                if (e > -0.05f)
                {
                    float n = Fbm(u, v * 0.5f, 6, 5, 909);
                    float band = Mathf.SmoothStep(0.42f, 0.7f, n) * Mathf.Clamp01(1f - e * 0.9f);
                    c = Color.Lerp(c, cloud, band * 0.85f);
                    float glow = Mathf.SmoothStep(0.62f, 0.78f, Fbm(u + 0.37f, v * 0.5f, 8, 4, 313)) * Mathf.Clamp01(1f - e * 2f);
                    c += horizon * glow * 0.35f;
                }
                px[y * W + x] = c;
            }
        t.SetPixels(px); t.Apply();
        File.WriteAllBytes(texPath, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(texPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(texPath);
        imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp;
        imp.mipmapEnabled = false; imp.maxTextureSize = 2048;
        imp.SaveAndReimport();
        var m = LoadOrCreate($"{Root}/Settings/{name}.mat", "Skybox/Panoramic");
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        m.SetFloat("_Mapping", 1f); m.SetFloat("_ImageType", 0f);
        m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
        m.SetFloat("_Exposure", exposure);
        EditorUtility.SetDirty(m);
        return m;
    }

    static VolumeProfile Profile(string name, float bloom, Color filter, float contrast, float saturation, float vignette, Color vigColor)
    {
        string path = $"{Root}/Settings/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(p, path);
        var b = p.Add<Bloom>(); b.intensity.Override(bloom); b.threshold.Override(0.9f); b.scatter.Override(0.72f);
        var t = p.Add<Tonemapping>(); t.mode.Override(TonemappingMode.ACES);
        var ca = p.Add<ColorAdjustments>(); ca.colorFilter.Override(filter); ca.contrast.Override(contrast); ca.saturation.Override(saturation); ca.postExposure.Override(Exposure);
        var v = p.Add<Vignette>(); v.intensity.Override(vignette * VignetteScale); v.color.Override(vigColor); v.smoothness.Override(0.45f);
        foreach (var c in p.components) { c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, p); }
        EditorUtility.SetDirty(p);
        AssetDatabase.SaveAssets();
        return p;
    }

    // ================= ТЕКСТУРЫ (процедурные, бесшовные) =================
    static float Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    static int Wrap(int a, int p) => ((a % p) + p) % p;

    static float VNoise(float x, float y, int p, int s)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float a = Hash(Wrap(x0, p), Wrap(y0, p), s), b = Hash(Wrap(x0 + 1, p), Wrap(y0, p), s);
        float c = Hash(Wrap(x0, p), Wrap(y0 + 1, p), s), d = Hash(Wrap(x0 + 1, p), Wrap(y0 + 1, p), s);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Fbm(float u, float v, int period, int oct, int s)
    {
        float sum = 0f, amp = 0.5f, norm = 0f; int p = period;
        for (int i = 0; i < oct; i++) { sum += amp * VNoise(u * p, v * p, p, s + i * 17); norm += amp; amp *= 0.5f; p *= 2; }
        return sum / norm;
    }

    static Vector2 Voronoi(float u, float v, int cells, int s)
    {
        float x = u * cells, y = v * cells;
        int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
        float f1 = 9f, f2 = 9f;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int gx = cx + dx, gy = cy + dy, wx = Wrap(gx, cells), wy = Wrap(gy, cells);
                float px = gx + Hash(wx, wy, s), py = gy + Hash(wx, wy, s + 1);
                float d = Mathf.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
            }
        return new Vector2(f1, f2);
    }

    static Texture2D Tex(string name, int n, System.Func<float, float, Color> f)
    {
        string path = $"{Root}/Textures/{name}.png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing) return existing;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                px[y * n + x] = f(x / (float)n, y / (float)n);
        t.SetPixels(px);
        t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.anisoLevel = 4;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void Textures()
    {
        texTiles = Tex("T_StoneTiles", 512, (u, v) =>
        {
            float gx = u * 4f, gy = v * 4f;
            int cx = Mathf.FloorToInt(gx), cy = Mathf.FloorToInt(gy);
            float fx = gx - cx, fy = gy - cy;
            float edge = Mathf.Min(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy));
            float tile = 0.62f + 0.25f * Hash(cx, cy, 3);
            float detail = Fbm(u, v, 8, 5, 11);
            var vo = Voronoi(u, v, 7, 21);
            float crack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((vo.y - vo.x) / 0.04f));
            crack = Mathf.Lerp(0.55f, 1f, crack);
            if (Hash(cx, cy, 9) > 0.45f) crack = 1f;
            float bevel = Mathf.SmoothStep(0.35f, 1f, Mathf.Clamp01(edge / 0.06f));
            float g = tile * (0.65f + 0.5f * detail) * crack * bevel;
            if (edge < 0.018f) g = 0.12f;
            return new Color(g * 1.02f, g, g * 0.97f, 1f);
        });
        texRock = Tex("T_Rock", 512, (u, v) =>
        {
            float n = Fbm(u, v, 4, 6, 5);
            float r = 1f - Mathf.Abs(Fbm(u, v, 6, 4, 77) * 2f - 1f);
            float g = 0.35f + 0.55f * n + 0.15f * r * r;
            return new Color(g, g * 0.98f, g * 0.95f, 1f);
        });
        texLava = Tex("T_LavaRock", 512, (u, v) =>
        {
            var vo = Voronoi(u, v, 6, 41);
            float crack = Mathf.Clamp01((vo.y - vo.x) / 0.07f);
            float n = Fbm(u, v, 5, 5, 8);
            float g = (0.25f + 0.4f * n) * Mathf.Lerp(0.15f, 1f, crack);
            return new Color(g * 1.15f, g * 0.8f, g * 0.7f, 1f);
        });
        texLavaEmit = Tex("T_LavaEmit", 512, (u, v) =>
        {
            var vo = Voronoi(u, v, 6, 41);
            float crack = 1f - Mathf.Clamp01((vo.y - vo.x) / 0.05f);
            float n = Fbm(u, v, 5, 3, 99);
            float g = crack * crack * (0.5f + 0.8f * n);
            return new Color(g, g, g, 1f);
        });
    }

    // ================= ЮНИТЫ =================
    static UnitDef Unit(string id, System.Action<UnitDef> init)
    {
        string path = $"{Root}/Resources/Units/{id}.asset";
        var u = AssetDatabase.LoadAssetAtPath<UnitDef>(path);
        if (u) return u;
        u = ScriptableObject.CreateInstance<UnitDef>();
        init(u);
        AssetDatabase.CreateAsset(u, path);
        return u;
    }

    static U Units()
    {
        var u = new U();
        u.player = Unit("Player", d => { d.displayName = "Монарх Теней"; d.maxHealth = 320; d.bodyColor = new Color(0.035f, 0.035f, 0.05f); d.armorColor = new Color(0.1f, 0.1f, 0.13f); d.glowColor = new Color(0.55f, 0.3f, 1f); d.weapon = WeaponType.Daggers; d.coat = true; d.hair = true; });
        u.ghoul = Unit("StoneGhoul", d => { d.displayName = "Каменный упырь"; d.aggroRange = 14; d.maxHealth = 60; d.damage = 9; d.moveSpeed = 3.8f; d.attackRange = 1.6f; d.attackCooldown = 1.3f; d.bulk = 0.9f; d.bodyColor = new Color(0.42f, 0.4f, 0.38f); d.armorColor = new Color(0.25f, 0.24f, 0.23f); d.glowColor = new Color(1f, 0.5f, 0.15f); d.weapon = WeaponType.Claws; });
        u.sentinel = Unit("RuinSentinel", d => { d.displayName = "Страж руин"; d.aggroRange = 13; d.maxHealth = 170; d.damage = 20; d.moveSpeed = 2.8f; d.attackRange = 2.2f; d.attackCooldown = 1.8f; d.scale = 1.35f; d.bulk = 1.3f; d.bodyColor = new Color(0.3f, 0.3f, 0.32f); d.armorColor = new Color(0.5f, 0.48f, 0.42f); d.glowColor = new Color(0.3f, 0.8f, 1f); d.weapon = WeaponType.Axe; d.helmet = true; d.pads = true; });
        u.knight = Unit("GatekeeperKnight", d => { d.displayName = "Привратник Бездны"; d.maxHealth = 1100; d.damage = 32; d.moveSpeed = 3.2f; d.attackRange = 3f; d.attackCooldown = 1.6f; d.isBoss = true; d.canSlam = true; d.canCharge = true; d.canSummon = true; d.minion = u.ghoul; d.scale = 2.1f; d.bulk = 1.2f; d.bodyColor = new Color(0.12f, 0.12f, 0.14f); d.armorColor = new Color(0.32f, 0.3f, 0.3f); d.glowColor = new Color(1f, 0.25f, 0.15f); d.weapon = WeaponType.Greatsword; d.helmet = true; d.horns = true; d.cape = true; d.pads = true; });
        u.imp = Unit("HallImp", d => { d.displayName = "Чертёнок зала"; d.aggroRange = 15; d.maxHealth = 45; d.damage = 8; d.moveSpeed = 5.2f; d.attackRange = 1.4f; d.attackCooldown = 1f; d.scale = 0.8f; d.bodyColor = new Color(0.35f, 0.12f, 0.1f); d.armorColor = new Color(0.2f, 0.08f, 0.06f); d.glowColor = new Color(1f, 0.6f, 0.1f); d.weapon = WeaponType.Claws; d.horns = true; d.wings = true; });
        u.warden = Unit("ChainWarden", d => { d.displayName = "Цепной надзиратель"; d.aggroRange = 13; d.maxHealth = 220; d.damage = 24; d.moveSpeed = 2.7f; d.attackRange = 2.3f; d.attackCooldown = 1.9f; d.scale = 1.45f; d.bulk = 1.35f; d.bodyColor = new Color(0.18f, 0.16f, 0.16f); d.armorColor = new Color(0.35f, 0.3f, 0.25f); d.glowColor = new Color(1f, 0.45f, 0.1f); d.weapon = WeaponType.Axe; d.helmet = true; d.pads = true; });
        u.caster = Unit("EmberCaster", d => { d.displayName = "Огненный заклинатель"; d.aggroRange = 16; d.retreatRange = 5; d.maxHealth = 70; d.damage = 14; d.moveSpeed = 3f; d.attackRange = 11f; d.attackCooldown = 2.2f; d.style = AttackStyle.Ranged; d.bodyColor = new Color(0.25f, 0.06f, 0.08f); d.armorColor = new Color(0.12f, 0.05f, 0.06f); d.glowColor = new Color(1f, 0.35f, 0.1f); d.weapon = WeaponType.Staff; d.horns = true; d.cape = true; });
        u.demon = Unit("ThroneDemon", d => { d.displayName = "Демон Трона"; d.maxHealth = 1700; d.damage = 38; d.moveSpeed = 3.4f; d.attackRange = 3.2f; d.attackCooldown = 1.5f; d.isBoss = true; d.canSlam = true; d.canCharge = true; d.canSummon = true; d.minion = u.imp; d.scale = 2.4f; d.bulk = 1.25f; d.bodyColor = new Color(0.25f, 0.05f, 0.06f); d.armorColor = new Color(0.12f, 0.1f, 0.12f); d.glowColor = new Color(0.2f, 0.9f, 1f); d.weapon = WeaponType.Greatsword; d.horns = true; d.wings = true; d.pads = true; d.cape = true; });
        u.shaman = Unit("OrcShaman", d => { d.displayName = "Верховный шаман орков"; d.maxHealth = 1500; d.damage = 30; d.moveSpeed = 3.3f; d.attackRange = 13f; d.attackCooldown = 1.5f; d.aggroRange = 45f; d.style = AttackStyle.Ranged; d.isBoss = true; d.canVolley = true; d.canMeteor = true; d.canBlink = true; d.canSummon = true; d.minion = u.imp; d.scale = 2.2f; d.bulk = 1.3f; d.bodyColor = new Color(0.3f, 0.4f, 0.24f); d.armorColor = new Color(0.2f, 0.09f, 0.24f); d.glowColor = new Color(0.35f, 1f, 0.45f); d.accentColor = new Color(0.8f, 0.16f, 0.1f); d.weapon = WeaponType.Staff; d.orc = true; d.pads = false; });
        u.soldier = Unit("InfernalLegionnaire", d => { d.displayName = "Адский легионер"; d.aggroRange = 14; d.maxHealth = 95; d.damage = 14; d.moveSpeed = 3.6f; d.attackRange = 1.9f; d.attackCooldown = 1.3f; d.bodyColor = new Color(0.2f, 0.08f, 0.06f); d.armorColor = new Color(0.3f, 0.12f, 0.08f); d.glowColor = new Color(1f, 0.35f, 0.05f); d.weapon = WeaponType.Sword; d.helmet = true; d.pads = true; });
        u.brute = Unit("FlameBrute", d => { d.displayName = "Пламенный громила"; d.aggroRange = 13; d.maxHealth = 280; d.damage = 30; d.moveSpeed = 2.6f; d.attackRange = 2.4f; d.attackCooldown = 2f; d.scale = 1.6f; d.bulk = 1.5f; d.bodyColor = new Color(0.15f, 0.06f, 0.04f); d.armorColor = new Color(0.35f, 0.15f, 0.08f); d.glowColor = new Color(1f, 0.5f, 0.1f); d.weapon = WeaponType.Axe; d.horns = true; d.pads = true; });
        u.colossus = Unit("InfernalColossus", d => { d.displayName = "Инфернальный Колосс"; d.maxHealth = 3000; d.damage = 50; d.moveSpeed = 3f; d.attackRange = 3.8f; d.attackCooldown = 1.7f; d.isBoss = true; d.canSlam = true; d.canCharge = true; d.canSummon = true; d.minion = u.soldier; d.scale = 3.2f; d.bulk = 1.35f; d.bodyColor = new Color(0.1f, 0.03f, 0.02f); d.armorColor = new Color(0.25f, 0.08f, 0.05f); d.glowColor = new Color(1f, 0.3f, 0.05f); d.weapon = WeaponType.Greatsword; d.horns = true; d.helmet = true; d.pads = true; d.cape = true; d.wings = true; });
        AssetDatabase.SaveAssets();
        return u;
    }

    // ================= ГЕОМЕТРИЯ =================
    static float R(float a, float b) => (float)(a + rnd.NextDouble() * (b - a));
    static float Sign() => rnd.NextDouble() < 0.5 ? -1f : 1f;

    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Vector3 scale, Material m, Vector3 euler, bool collider)
    {
        var go = GameObject.CreatePrimitive(t);
        go.name = name;
        go.transform.SetParent(parent ? parent : env, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        var rend = go.GetComponent<Renderer>();
        rend.sharedMaterial = m;
        // дальний декор не отбрасывает тени (иначе горы на горизонте затеняют весь уровень)
        if (noCol) rend.shadowCastingMode = ShadowCastingMode.Off;
        var col = go.GetComponent<Collider>();
        if (!collider || noCol) Object.DestroyImmediate(col);
        else if (t == PrimitiveType.Cylinder) { Object.DestroyImmediate(col); go.AddComponent<MeshCollider>(); }
        return go;
    }

    static GameObject Box(string n, Vector3 pos, Vector3 size, Material m, Vector3 euler = default, bool col = true, Transform parent = null)
        => Prim(PrimitiveType.Cube, n, parent, pos, size, m, euler, col);
    static GameObject Cyl(string n, Vector3 pos, float radius, float height, Material m, Vector3 euler = default, bool col = true, Transform parent = null)
        => Prim(PrimitiveType.Cylinder, n, parent, pos, new Vector3(radius * 2f, height * 0.5f, radius * 2f), m, euler, col);
    static GameObject Ball(string n, Vector3 pos, float d, Material m, bool col = false, Transform parent = null)
        => Prim(PrimitiveType.Sphere, n, parent, pos, Vector3.one * d, m, default, col);

    static Transform Group(string name, Vector3 pos, Transform parent = null, Vector3 euler = default, float scale = 1f)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent ? parent : env, false);
        t.localPosition = pos;
        t.localRotation = Quaternion.Euler(euler);
        t.localScale = Vector3.one * scale;
        return t;
    }

    static void Bound(Vector3 pos, Vector3 size, float yaw = 0f)
    {
        var t = Group("Bound", pos, null, new Vector3(0f, yaw, 0f));
        t.gameObject.layer = 2; // Ignore Raycast — камера не упирается в невидимые стены
        t.gameObject.AddComponent<BoxCollider>().size = size;
    }

    static T Ambient<T>(Transform t) where T : Component => t.gameObject.AddComponent<T>();

    static AmbientMotion Fire(Vector3 pos, Color c, float size, Transform parent = null)
    {
        var g = Group("Fire", pos, parent);
        var am = g.gameObject.AddComponent<AmbientMotion>();
        am.mode = AmbientMotion.Mode.Fire; am.color = c; am.size = size;
        return am;
    }

    static void Chain(Vector3 a, Vector3 b, float sag, float link, Material m, Transform parent = null)
    {
        var g = Group("Chain", Vector3.zero, null);
        float len = Vector3.Distance(a, b) + sag;
        int n = Mathf.Max(2, Mathf.CeilToInt(len / (link * 0.8f)));
        Vector3 prev = a;
        for (int i = 1; i <= n; i++)
        {
            float t = i / (float)n;
            Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t);
            Vector3 d = p - prev;
            var l = Box("Link", (prev + p) * 0.5f, new Vector3(link * 0.34f, link * 0.11f, d.magnitude * 1.15f), m, default, false, g);
            l.transform.rotation = Quaternion.LookRotation(d) * Quaternion.Euler(0f, 0f, i % 2 == 0 ? 0f : 90f);
            prev = p;
        }
        if (parent) g.SetParent(parent, true);
    }

    static Transform RockCluster(Vector3 pos, float size, Material m, Transform parent, bool floating)
    {
        var g = Group("Rock", pos, parent, new Vector3(0f, R(0f, 360f), 0f));
        int n = rnd.Next(2, 5);
        for (int i = 0; i < n; i++)
            Box("Chunk", new Vector3(R(-0.4f, 0.4f), R(-0.3f, 0.3f), R(-0.4f, 0.4f)) * size,
                new Vector3(R(0.5f, 1f), R(0.35f, 0.8f), R(0.5f, 1f)) * size, m, new Vector3(R(-30f, 30f), R(0f, 90f), R(-30f, 30f)), false, g);
        Box("Spike", new Vector3(0f, -0.5f * size, 0f), Vector3.one * size * 0.55f, m, new Vector3(45f, R(0f, 90f), 45f), false, g);
        if (floating)
        {
            var am = g.gameObject.AddComponent<AmbientMotion>();
            am.mode = AmbientMotion.Mode.Float; am.amplitude = R(0.3f, 1.4f); am.speed = R(0.15f, 0.5f);
        }
        return g;
    }

    static void BrokenPillar(Vector3 pos, float h, Material m, Material cap, Transform parent = null)
    {
        var g = Group("Pillar", pos, parent);
        Box("Base", new Vector3(0f, 0.25f, 0f), new Vector3(1.7f, 0.5f, 1.7f), cap, default, true, g);
        Cyl("Shaft", new Vector3(0f, 0.5f + h * 0.5f, 0f), 0.6f, h, m, default, true, g);
        if (h > 5f) Box("Capital", new Vector3(0f, 0.75f + h, 0f), new Vector3(1.5f, 0.5f, 1.5f), cap, new Vector3(0f, R(-5f, 5f), 0f), true, g);
        else
            for (int i = 0; i < 3; i++)
                Box("Rubble", new Vector3(R(-1.2f, 1.2f), 0.2f, R(-1.2f, 1.2f)), Vector3.one * R(0.3f, 0.6f), m, new Vector3(R(0f, 90f), R(0f, 90f), 0f), false, g);
    }

    static void Brazier(Vector3 pos, Color fire, float size, Material stone, Material iron, Transform parent = null)
    {
        var g = Group("Brazier", pos, parent);
        Cyl("Stand", new Vector3(0f, 0.5f * size, 0f), 0.3f * size, 1f * size, stone, default, true, g);
        Cyl("Bowl", new Vector3(0f, 1.1f * size, 0f), 0.6f * size, 0.3f * size, iron, default, false, g);
        Fire(new Vector3(0f, 1.25f * size, 0f), fire, size, g);
    }

    static void DemonStatue(Vector3 pos, float yaw, float s, Material stone, Material eyes, Transform parent = null)
    {
        var g = Group("DemonStatue", pos, parent, new Vector3(0f, yaw, 0f), s);
        Box("Pedestal", new Vector3(0f, 0.5f, 0f), new Vector3(2.2f, 1f, 2.2f), stone, default, true, g);
        Box("Torso", new Vector3(0f, 2.1f, 0f), new Vector3(1f, 1.2f, 0.8f), stone, new Vector3(20f, 0f, 0f), false, g);
        Box("Head", new Vector3(0f, 2.9f, 0.35f), new Vector3(0.6f, 0.6f, 0.65f), stone, new Vector3(10f, 0f, 0f), false, g);
        Box("Jaw", new Vector3(0f, 2.65f, 0.6f), new Vector3(0.45f, 0.2f, 0.3f), stone, default, false, g);
        foreach (float sd in new[] { -1f, 1f })
        {
            Box("Horn", new Vector3(0.25f * sd, 3.35f, 0.3f), new Vector3(0.12f, 0.65f, 0.12f), stone, new Vector3(-15f, 0f, -28f * sd), false, g);
            Box("Eye", new Vector3(0.13f * sd, 2.97f, 0.68f), new Vector3(0.13f, 0.06f, 0.04f), eyes, default, false, g);
            Box("Arm", new Vector3(0.62f * sd, 1.8f, 0.35f), new Vector3(0.28f, 1.1f, 0.28f), stone, new Vector3(-25f, 0f, 8f * sd), false, g);
            Box("Claw", new Vector3(0.62f * sd, 1.15f, 0.7f), new Vector3(0.35f, 0.15f, 0.4f), stone, default, false, g);
            Box("Leg", new Vector3(0.38f * sd, 1.35f, 0.15f), new Vector3(0.4f, 0.65f, 0.9f), stone, default, false, g);
            Box("WingBone", new Vector3(0.95f * sd, 3.0f, -0.45f), new Vector3(0.12f, 1.8f, 0.12f), stone, new Vector3(-10f, 0f, -35f * sd), false, g);
            Box("Wing", new Vector3(1.05f * sd, 2.55f, -0.5f), new Vector3(0.08f, 1.7f, 1.3f), stone, new Vector3(0f, 25f * sd, -22f * sd), false, g);
        }
    }

    static void MarkStatic(Transform t)
    {
        if (t.GetComponent<AmbientMotion>() || t.name.StartsWith("Dynamic")) return;
        GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        foreach (Transform c in t) MarkStatic(c);
    }

    // ================= СЦЕНА =================
    static void NewScene(int seed)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        env = new GameObject("Environment").transform;
        rnd = new System.Random(seed);
        sceneSeed = seed; meshIdx = 0;
        noCol = false;
    }

    // Общая яркость подземелий (на телефоне тёмные сцены плохо видны): усиление окружающего света, солнца и экспозиции.
    const float AmbientBoost = 1.45f, SunBoost = 1.3f, FogThin = 0.8f, Exposure = 0.45f, VignetteScale = 0.75f;

    static void Lighting(Material sky, Color ambSky, Color ambEq, Color ambGround, Color fog, float fogDensity, Color sun, float sunIntensity, Vector3 sunEuler)
    {
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambSky * AmbientBoost;
        RenderSettings.ambientEquatorColor = ambEq * AmbientBoost;
        RenderSettings.ambientGroundColor = ambGround * AmbientBoost;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fog;
        RenderSettings.fogDensity = fogDensity * FogThin;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 0.5f;
        if (sunIntensity <= 0f) { RenderSettings.sun = null; return; }
        var l = new GameObject("Directional Light").AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = sun;
        l.intensity = sunIntensity * SunBoost;
        l.shadows = LightShadows.Soft;
        l.shadowStrength = 0.85f;
        l.transform.rotation = Quaternion.Euler(sunEuler);
        RenderSettings.sun = l;
    }

    static Camera MakeCamera(Vector3 pos)
    {
        var go = new GameObject("Main Camera") { tag = "MainCamera" };
        go.transform.position = pos;
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = 60f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 900f;
        go.AddComponent<AudioListener>();
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        return cam;
    }

    static void MakeVolume(VolumeProfile p)
    {
        var v = new GameObject("Global Volume").AddComponent<Volume>();
        v.isGlobal = true; v.priority = 1f; v.sharedProfile = p;
    }

    static void Gameplay(UnitDef playerDef, VolumeProfile profile, Vector3 start, DungeonDirector.Wave[] waves, System.Action<DungeonDirector> setup)
    {
        var p = new GameObject("Player") { tag = "Player" };
        p.transform.position = start;
        var cc = p.AddComponent<CharacterController>();
        cc.center = new Vector3(0f, 0.92f, 0f); cc.height = 1.8f; cc.radius = 0.35f; cc.stepOffset = 0.45f; cc.slopeLimit = 50f; cc.skinWidth = 0.04f;
        p.AddComponent<Health>();
        p.AddComponent<CharacterRig>();
        p.AddComponent<PlayerController>().def = playerDef;
        var obs = p.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Capsule; obs.center = new Vector3(0f, 0.9f, 0f); obs.radius = 0.4f; obs.height = 1.8f; obs.carving = false;

        var cam = MakeCamera(start + new Vector3(0f, 3f, -6.5f));
        cam.gameObject.AddComponent<ThirdPersonCamera>().target = p.transform;
        MakeVolume(profile);
        new GameObject("HUD").AddComponent<HUD>();

        var dir = new GameObject("DungeonDirector").AddComponent<DungeonDirector>();
        dir.waves = waves;
        setup(dir);
    }

    static void Save(string name)
    {
        MarkStatic(env);
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.SaveScene(scene, $"{Root}/Scenes/{name}.unity");
    }

    static DungeonDirector.Wave W(float dist, params UnitDef[] units) => new() { triggerDist = dist, units = units };

    // ================= ПУТЬ-ЗИГЗАГ И ДЕКОР ВОКРУГ =================
    static bool noCol;                 // true — создаваемые объекты без коллайдеров (дальний декор)
    static Vector3[] curPath;
    static float curHW, curAR;

    static Vector3 V(float x, float z) => new(x, 0f, z);
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    static float Yaw(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
    static Vector3 Last(Vector3[] n) => n[n.Length - 1];

    static void SetPath(Vector3[] n, float hw, float arenaR) { curPath = n; curHW = hw; curAR = arenaR; }

    static float[] PathCum(Vector3[] n)
    {
        var c = new float[n.Length];
        for (int i = 1; i < n.Length; i++) c[i] = c[i - 1] + Flat(n[i] - n[i - 1]).magnitude;
        return c;
    }

    static float PathLength(Vector3[] n) { var c = PathCum(n); return c[c.Length - 1]; }

    static Vector3 PathPoint(Vector3[] n, float d, out Vector3 tan)
    {
        var c = PathCum(n);
        d = Mathf.Clamp(d, 0f, c[c.Length - 1]);
        for (int i = 0; i < n.Length - 1; i++)
        {
            if (d > c[i + 1] && i < n.Length - 2) continue;
            tan = Flat(n[i + 1] - n[i]).normalized;
            return Flat(n[i]) + tan * (d - c[i]);
        }
        tan = Vector3.forward;
        return Flat(Last(n));
    }

    static Vector3 ClosestOnPath(Vector3[] n, Vector3 p)
    {
        float best = float.MaxValue; Vector3 res = n[0]; p = Flat(p);
        for (int i = 0; i < n.Length - 1; i++)
        {
            Vector3 a = Flat(n[i]), ab = Flat(n[i + 1]) - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
            Vector3 q = a + ab * t;
            float d = (p - q).sqrMagnitude;
            if (d < best) { best = d; res = q; }
        }
        return res;
    }

    static float DistToPath(Vector3[] n, Vector3 p) => (Flat(p) - ClosestOnPath(n, p)).magnitude;

    /// Точка свободна от дороги и арены с запасом margin.
    static bool Free(Vector3 q, float margin) =>
        DistToPath(curPath, q) > curHW + margin && (Flat(q) - Flat(Last(curPath))).magnitude > curAR + margin;

    /// Дорога — один цельный меш-лента со скошенными (miter) стыками на поворотах: ничего не накладывается,
    /// поэтому нет мерцания (z-fighting). clipR > 0 — конец дороги обрезается по кругу арены (последний узел пути);
    /// иначе дорога идёт до endDist по пути. Коллайдер у полотна есть (по нему строится NavMesh), у бордюров — нет.
    static void PathFloor(Vector3[] n, float hw, float endDist, float clipR, Material slab, Material curb)
    {
        Strip("Road", n, -hw, hw, endDist, clipR, 0f, -0.6f, slab, true);
        if (curb)
        {
            Strip("CurbL", n, -hw - 0.7f, -hw, endDist, clipR, 0.5f, -0.3f, curb, false);
            Strip("CurbR", n, hw, hw + 0.7f, endDist, clipR, 0.5f, -0.3f, curb, false);
        }
    }

    static int sceneSeed, meshIdx;

    /// Лента между боковыми смещениями a < b от линии пути, верх на yTop, борта до yBot.
    /// UV в метрах в системе координат своего отрезка (u — поперёк, v — вдоль), шов — по биссектрисе поворота.
    static GameObject Strip(string name, Vector3[] path, float a, float b, float endDist, float clipR, float yTop, float yBot, Material m, bool collider, Transform parent = null)
    {
        // узлы: целиком (с обрезкой по кругу) или до endDist
        var n = new List<Vector3>();
        if (clipR > 0f) foreach (var p in path) n.Add(Flat(p));
        else
        {
            var c0 = PathCum(path);
            n.Add(Flat(path[0]));
            for (int i = 1; i < path.Length && c0[i] < endDist; i++) n.Add(Flat(path[i]));
            n.Add(PathPoint(path, endDist, out _));
        }
        int segs = n.Count - 1;
        var dir = new Vector3[segs]; var rgt = new Vector3[segs]; var len = new float[segs]; var cum = new float[segs + 1];
        for (int i = 0; i < segs; i++)
        {
            Vector3 d = n[i + 1] - n[i];
            len[i] = d.magnitude; dir[i] = d / len[i]; rgt[i] = new Vector3(dir[i].z, 0f, -dir[i].x);
            cum[i + 1] = cum[i] + len[i];
        }
        // сдвиг вдоль входящего отрезка до точки скоса в узле k для смещения o
        float Miter(int k, float o)
        {
            if (k <= 0 || k >= segs) return 0f;
            float c = Vector3.Dot(dir[k - 1], dir[k]), s = Vector3.Dot(dir[k - 1], rgt[k]);
            return Mathf.Abs(s) < 1e-4f ? 0f : o * (1f - c) / s;
        }

        var V = new List<Vector3>(); var UV = new List<Vector2>(); var T = new List<int>();
        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
        {
            int s = V.Count;
            V.Add(p0); V.Add(p1); V.Add(p2); V.Add(p3); UV.Add(u0); UV.Add(u1); UV.Add(u2); UV.Add(u3);
            T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3);
        }
        Vector3 up = Vector3.up * yTop, dn = Vector3.up * yBot;
        float h = yTop - yBot;
        for (int i = 0; i < segs; i++)
        {
            float sa = -Miter(i, a), sb = -Miter(i, b);
            float ea = len[i] + Miter(i + 1, a), eb = len[i] + Miter(i + 1, b);
            if (clipR > 0f && i == segs - 1)
            {
                ea = len[i] - Mathf.Sqrt(Mathf.Max(0f, clipR * clipR - a * a));
                eb = len[i] - Mathf.Sqrt(Mathf.Max(0f, clipR * clipR - b * b));
            }
            Vector3 Sa = n[i] + rgt[i] * a + dir[i] * sa, Sb = n[i] + rgt[i] * b + dir[i] * sb;
            Vector3 Ea = n[i] + rgt[i] * a + dir[i] * ea, Eb = n[i] + rgt[i] * b + dir[i] * eb;
            float vSa = cum[i] + sa, vSb = cum[i] + sb, vEa = cum[i] + ea, vEb = cum[i] + eb;
            // верх
            Quad(Sa + up, Ea + up, Eb + up, Sb + up, new Vector2(a, vSa), new Vector2(a, vEa), new Vector2(b, vEb), new Vector2(b, vSb));
            // левый и правый борта
            Quad(Ea + up, Sa + up, Sa + dn, Ea + dn, new Vector2(vEa, h), new Vector2(vSa, h), new Vector2(vSa, 0f), new Vector2(vEa, 0f));
            Quad(Sb + up, Eb + up, Eb + dn, Sb + dn, new Vector2(vSb, h), new Vector2(vEb, h), new Vector2(vEb, 0f), new Vector2(vSb, 0f));
            // торцы
            if (i == 0) Quad(Sa + up, Sb + up, Sb + dn, Sa + dn, new Vector2(a, h), new Vector2(b, h), new Vector2(b, 0f), new Vector2(a, 0f));
            if (i == segs - 1) Quad(Eb + up, Ea + up, Ea + dn, Eb + dn, new Vector2(b, h), new Vector2(a, h), new Vector2(a, 0f), new Vector2(b, 0f));
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(V); mesh.SetUVs(0, UV); mesh.SetTriangles(T, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        string mp = $"{Root}/Meshes/S{sceneSeed}_{name}_{meshIdx++}.asset";
        AssetDatabase.DeleteAsset(mp);
        AssetDatabase.CreateAsset(mesh, mp);

        var go = new GameObject(name);
        go.transform.SetParent(parent ? parent : env, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
        if (collider && !noCol) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    static void AlongPath(Vector3[] n, float from, float to, float spacing, System.Action<Vector3, Vector3, Vector3, int> f)
    {
        int idx = 0;
        for (float d = from; d <= to; d += spacing, idx++)
        {
            Vector3 p = PathPoint(n, d, out var tan);
            f(p, tan, Vector3.Cross(Vector3.up, tan), idx);
        }
    }

    /// Случайные точки в круге вокруг center, не ближе minMargin к дороге/арене и не дальше maxDist от дороги.
    static void Scatter(int count, Vector3 center, float radius, float minMargin, System.Action<Vector3> f, float maxDist = 99999f)
    {
        int placed = 0, tries = 0;
        while (placed < count && tries++ < count * 40)
        {
            float a = R(0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt(R(0f, 1f));
            Vector3 q = Flat(center) + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!Free(q, minMargin) || DistToPath(curPath, q) > maxDist) continue;
            f(q); placed++;
        }
    }

    /// Далёкие горы по кольцу — «края мира», до которых нельзя дойти.
    static void MountainRing(Vector3 center, int count, float rMin, float rMax, float hMin, float hMax, Material m, System.Action<Vector3, float> extra = null)
    {
        for (int i = 0; i < count; i++)
        {
            float a = (i + R(-0.35f, 0.35f)) / count * Mathf.PI * 2f, r = R(rMin, rMax), h = R(hMin, hMax);
            Vector3 p = Flat(center) + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            Mountain(p, h, h * R(0.55f, 0.9f), m);
            extra?.Invoke(p, h);
        }
    }

    static Transform Mountain(Vector3 pos, float h, float w, Material m)
    {
        var g = Group("Mountain", pos, null, new Vector3(0f, R(0f, 360f), 0f));
        Box("Base", new Vector3(0f, h * 0.15f, 0f), new Vector3(w, h * 0.34f, w * R(0.7f, 1f)), m, new Vector3(R(-4f, 4f), 0f, R(-4f, 4f)), false, g);
        Box("Mid", new Vector3(R(-0.1f, 0.1f) * w, h * 0.4f, R(-0.1f, 0.1f) * w), new Vector3(w * 0.62f, h * 0.42f, w * 0.58f), m, new Vector3(R(-8f, 8f), R(0f, 90f), R(-8f, 8f)), false, g);
        float ps = w * 0.42f;
        Box("Peak", new Vector3(R(-0.08f, 0.08f) * w, h * 0.66f, 0f), Vector3.one * ps, m, new Vector3(45f, R(0f, 90f), 35f), false, g);
        for (int k = 0; k < 2; k++)
            Box("Shoulder", new Vector3((k == 0 ? -1f : 1f) * w * R(0.3f, 0.45f), h * R(0.2f, 0.35f), R(-0.2f, 0.2f) * w), Vector3.one * w * R(0.3f, 0.42f), m, new Vector3(45f, R(0f, 90f), 35f), false, g);
        return g;
    }

    static void SetBuildScenes()
    {
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene($"{Root}/Scenes/MainMenu.unity", true),
            new EditorBuildSettingsScene($"{Root}/Scenes/Dungeon1.unity", true),
            new EditorBuildSettingsScene($"{Root}/Scenes/Dungeon2.unity", true),
            new EditorBuildSettingsScene($"{Root}/Scenes/Dungeon3.unity", true),
        };
    }

    // ================= ВОРОТА (подземелье 1 и меню) =================
    static Transform Gate(Vector3 origin, Material stone, Material dark, Material iron, Material rune, out Transform portal)
    {
        var g = Group("StoneGate", origin);
        for (int i = 0; i < 6; i++)
        {
            float h = (i + 1) * 0.25f;
            Box("Step", new Vector3(0f, h * 0.5f, i + 0.5f), new Vector3(12f, h, 1f), stone, default, true, g);
        }
        Box("Platform", new Vector3(0f, 0.75f, 10f), new Vector3(26f, 1.5f, 8f), stone, default, true, g);
        foreach (float s in new[] { -1f, 1f })
        {
            Box("Tower", new Vector3(8.5f * s, 11.5f, 11f), new Vector3(5f, 20f, 5f), dark, default, true, g);
            Box("TowerBand", new Vector3(8.5f * s, 6f, 11f), new Vector3(5.4f, 0.6f, 5.4f), stone, default, false, g);
            Box("TowerCap", new Vector3(8.5f * s, 22f, 11f), new Vector3(6f, 1f, 6f), stone, default, false, g);
            for (int k = 0; k < 4; k++)
                Box("Merlon", new Vector3(8.5f * s + (k % 2 == 0 ? -2.3f : 2.3f), 23.2f, 11f + (k < 2 ? -2.3f : 2.3f)), new Vector3(1.2f, 1.6f, 1.2f), stone, default, false, g);
            Box("DoorPillar", new Vector3(5.2f * s, 5.25f, 11f), new Vector3(1.6f, 7.5f, 3f), stone, default, true, g);
            Box("SideWall", new Vector3(15f * s, 5f, 11f), new Vector3(8f, 7f, 2f), dark, new Vector3(0f, 0f, R(-2f, 2f)), true, g);
            Box("Rune", new Vector3(5.2f * s, 5.5f, 9.45f), new Vector3(0.5f, 4f, 0.08f), rune, default, false, g);
        }
        for (int i = 0; i <= 8; i++)
        {
            float a = i / 8f * Mathf.PI;
            var blk = Box("ArchBlock", new Vector3(Mathf.Cos(a) * 5.2f, 9f + Mathf.Sin(a) * 5.2f, 11f), new Vector3(1.7f, 1.3f, 3f), stone, new Vector3(0f, 0f, a * Mathf.Rad2Deg + 90f), true, g);
            if (i % 2 == 0) Box("ArchRune", blk.transform.localPosition + new Vector3(0f, 0f, -1.53f), new Vector3(0.4f, 0.4f, 0.05f), rune, new Vector3(0f, 0f, 45f), false, g);
        }
        Box("WallAbove", new Vector3(0f, 14f, 12.2f), new Vector3(11f, 10f, 1.6f), dark, default, true, g);
        Box("Doorway", new Vector3(0f, 5.5f, 12.6f), new Vector3(9f, 8f, 0.5f), Glow("GateVoid", new Color(0.15f, 0.08f, 0.35f), 0.6f), default, true, g);
        var bars = Group("Dynamic_GateBars", new Vector3(0f, 0f, 9.8f), g);
        for (float x = -4.2f; x <= 4.21f; x += 0.7f) Box("Bar", new Vector3(x, 5.3f, 0f), new Vector3(0.18f, 7.6f, 0.18f), iron, default, true, bars);
        for (int k = 0; k < 4; k++) Box("Cross", new Vector3(0f, 3f + k * 2f, 0f), new Vector3(9f, 0.15f, 0.15f), iron, default, false, bars);
        portal = Group("PortalPoint", new Vector3(0f, 1.5f, 8.8f), g);
        Bound(origin + new Vector3(0f, 6f, 14.5f), new Vector3(30f, 14f, 0.6f));
        Bound(origin + new Vector3(-13.3f, 6f, 10f), new Vector3(0.6f, 14f, 8f));
        Bound(origin + new Vector3(13.3f, 6f, 10f), new Vector3(0.6f, 14f, 8f));
        foreach (float s in new[] { -1f, 1f })
            Chain(origin + new Vector3(9f * s, 20f, 8.5f), origin + new Vector3(15f * s, 0.3f, -5f), 1.5f, 1f, iron);
        return bars;
    }

    // ================= ПОДЗЕМЕЛЬЕ 1: РУИНЫ НЕБЕСНЫХ ВРАТ =================
    // Каменная дорога-зигзаг по горному плато среди руин; вокруг равнина, скалы, парящие острова и далёкие горы.
    static void BuildDungeon1(U u)
    {
        NewScene(101);
        Lighting(Skybox("Sky_D1", new Color(0.3f, 0.36f, 0.52f), new Color(0.1f, 0.11f, 0.15f), 0.55f, 0.65f, 0.02f),
                 new Color(0.34f, 0.4f, 0.58f), new Color(0.2f, 0.22f, 0.3f), new Color(0.07f, 0.07f, 0.09f),
                 new Color(0.2f, 0.24f, 0.34f), 0.0045f, new Color(0.78f, 0.85f, 1f), 1.4f, new Vector3(42f, -30f, 0f));
        var prof = Profile("PP_D1", 1.2f, new Color(0.94f, 0.97f, 1.05f), 14f, -5f, 0.32f, Color.black);
        var tiles = LitMat("D1_Tiles", new Color(0.58f, 0.58f, 0.62f), 0.15f, 0f, texTiles, new Vector2(0.25f, 0.25f));
        var arenaTiles = LitMat("D1_ArenaTiles", new Color(0.55f, 0.55f, 0.6f), 0.15f, 0f, texTiles, new Vector2(11f, 11f));
        var stone = LitMat("D1_Stone", new Color(0.55f, 0.55f, 0.58f), 0.1f, 0f, texRock);
        var dark = LitMat("D1_DarkStone", new Color(0.3f, 0.31f, 0.35f), 0.1f, 0f, texRock);
        var rock = LitMat("D1_Rock", new Color(0.36f, 0.34f, 0.33f), 0.05f, 0f, texRock, new Vector2(2f, 2f));
        var ground = LitMat("D1_Ground", new Color(0.27f, 0.28f, 0.31f), 0.05f, 0f, texRock, new Vector2(110f, 110f));
        var mount = LitMat("D1_Mountain", new Color(0.22f, 0.24f, 0.3f), 0.05f, 0f, texRock, new Vector2(3f, 3f));
        var iron = LitMat("Iron", new Color(0.13f, 0.13f, 0.15f), 0.55f, 0.85f);
        var rune = Glow("D1_Rune", new Color(0.3f, 0.65f, 1f), 4f);
        Color fireC = new(1f, 0.5f, 0.15f);

        var path = new[] { V(0f, -8f), V(0f, 30f), V(-28f, 62f), V(-28f, 100f), V(8f, 135f), V(8f, 165f), V(-10f, 195f), V(-10f, 262f) };
        const float hw = 7f, AR = 23f;
        float[] waveAt = { 35f, 115f, 195f };
        SetPath(path, hw, AR);
        Vector3 ac = Last(path);
        float total = PathLength(path), roadEnd = total - AR + 0.5f;
        Vector3 mid = new(-10f, 0f, 127f);

        // земля (только вид) + дорога
        Box("Ground", mid + Vector3.down * 0.75f, new Vector3(760f, 1f, 760f), ground, default, false);
        PathFloor(path, hw, total, AR * 0.985f, tiles, stone);

        // руины у начала
        var st = Group("StartRuins", path[0] + Vector3.back * 5f);
        foreach (float s in new[] { -1f, 1f }) Box("ArchPillar", new Vector3(s * 5.5f, 4f, 0f), new Vector3(1.6f, 8f, 1.6f), stone, default, true, st);
        Box("ArchTop", new Vector3(0f, 8.6f, 0f), new Vector3(13f, 1.2f, 1.8f), stone, new Vector3(0f, 0f, 2.5f), false, st);
        RockCluster(path[0] + new Vector3(0f, 1.5f, -14f), 8f, rock, env, false);

        // обломки стен, колонны и жаровни вдоль дороги
        AlongPath(path, 2f, roadEnd - 3f, 6f, (p, t, r, i) =>
        {
            foreach (float sd in new[] { -1f, 1f })
            {
                if (rnd.NextDouble() < 0.45) continue;
                Vector3 q = p + r * sd * (hw + 1.2f) + t * R(-2f, 2f);
                if (!Free(q, 0.5f)) continue;
                float h = R(0.4f, 2.2f);
                Box("Wall", q + Vector3.up * h * 0.5f, new Vector3(0.9f, h, R(1.5f, 4f)), stone, new Vector3(0f, Yaw(t) + R(-6f, 6f), 0f), false);
            }
        });
        AlongPath(path, 10f, roadEnd - 4f, 22f, (p, t, r, i) =>
        {
            Vector3 q = p + r * (i % 2 == 0 ? -1f : 1f) * (hw + 2.2f);
            if (Free(q, 1.2f)) BrokenPillar(q, R(3f, 9f), stone, dark);
        });
        AlongPath(path, 6f, roadEnd - 4f, 30f, (p, t, r, i) =>
        {
            Vector3 q = p + r * (i % 2 == 0 ? 1f : -1f) * (hw + 1.5f);
            if (Free(q, 0.8f)) Brazier(q, fireC, 1f, dark, iron);
        });

        // рунные круги на местах волн
        foreach (float wd in waveAt)
        {
            Vector3 c0 = PathPoint(path, wd + 15f, out _);
            for (int k = 0; k < 16; k++)
            {
                float a = k / 16f * Mathf.PI * 2f;
                Box("RuneStone", c0 + new Vector3(Mathf.Cos(a) * 5.5f, 0.03f, Mathf.Sin(a) * 5.5f), new Vector3(0.25f, 0.06f, 0.9f), rune, new Vector3(0f, -a * Mathf.Rad2Deg, 0f), false);
            }
        }

        // арена
        Cyl("ArenaFloor", ac + Vector3.down * 0.99f, AR, 2f, arenaTiles);
        foreach (float r in new[] { 10f, 18f })
            for (int k = 0; k < 28; k++)
            {
                float a = k / 28f * Mathf.PI * 2f;
                Box("RuneStone", ac + new Vector3(Mathf.Cos(a) * r, 0.04f, Mathf.Sin(a) * r), new Vector3(0.3f, 0.06f, 1.1f), rune, new Vector3(0f, -a * Mathf.Rad2Deg, 0f), false);
            }
        for (int k = 0; k < 32; k++)
        {
            float deg = k / 32f * 360f;
            if (Mathf.Abs(Mathf.DeltaAngle(deg, 180f)) < 25f || Mathf.Abs(Mathf.DeltaAngle(deg, 0f)) < 28f) continue;
            float a = deg * Mathf.Deg2Rad;
            if (k % 3 == 0) BrokenPillar(ac + new Vector3(Mathf.Sin(a) * 23.5f, 0f, Mathf.Cos(a) * 23.5f), R(3f, 9f), stone, dark);
            else Box("ArenaWall", ac + new Vector3(Mathf.Sin(a) * 23.2f, 0.6f, Mathf.Cos(a) * 23.2f), new Vector3(4f, R(0.6f, 1.8f), 0.9f), stone, new Vector3(0f, deg, 0f), false);
        }
        var bars = Gate(ac + new Vector3(0f, 0f, 11f), stone, dark, iron, rune, out var portal);

        // ---- всё дальше — недоступный пейзаж (без коллайдеров) ----
        noCol = true;
        Scatter(55, mid, 190f, 3f, q =>
        {
            float roll = R(0f, 1f);
            if (roll < 0.35f) BrokenPillar(q, R(2f, 11f), stone, dark);
            else if (roll < 0.6f) RockCluster(q + Vector3.up * R(0.5f, 2f), R(2f, 7f), rock, env, false);
            else
            {
                float yaw = R(0f, 180f);
                for (int k = 0; k < rnd.Next(2, 5); k++)
                {
                    float h = R(1f, 5f);
                    Box("RuinWall", q + Quaternion.Euler(0f, yaw, 0f) * new Vector3(k * 3.2f, h * 0.5f, 0f), new Vector3(3f, h, 0.9f), stone, new Vector3(0f, yaw + R(-5f, 5f), R(-4f, 4f)), false);
                }
            }
        }, 70f);
        Scatter(22, mid, 200f, 30f, q => RockCluster(q + Vector3.up * R(1f, 5f), R(10f, 24f), rock, env, false));
        for (int i = 0; i < 12; i++)
        {
            Vector3 q = mid + new Vector3(Sign() * R(60f, 170f), 0f, R(-150f, 150f));
            if (!Free(q, 40f)) continue;
            float h = R(40f, 110f);
            Cyl("FarTower", q + Vector3.up * h * 0.5f, R(3f, 8f), h, dark, default, false);
            Box("FarTowerTop", q + Vector3.up * h, new Vector3(R(8f, 16f), 3f, R(8f, 16f)), dark, new Vector3(0f, R(0f, 90f), R(-6f, 6f)), false);
        }
        MountainRing(mid, 28, 215f, 290f, 70f, 170f, mount);
        // парящие острова в небе, как на референсе
        for (int i = 0; i < 34; i++)
        {
            Vector3 q = mid + new Vector3(R(-170f, 170f), R(22f, 75f), R(-190f, 190f));
            var rk = RockCluster(q, R(3f, 12f), rock, env, true);
            if (rnd.NextDouble() < 0.3) BrokenPillar(new Vector3(0f, 0.3f, 0f), R(2f, 5f), stone, dark, rk);
            if (rnd.NextDouble() < 0.3) Chain(rk.position, rk.position + new Vector3(R(-2f, 2f), -R(6f, 14f), R(-2f, 2f)), 0.1f, 0.7f, iron, rk);
        }
        // цепи от островов к дороге
        AlongPath(path, 8f, roadEnd - 10f, 34f, (p, t, r, i) =>
        {
            float sd = i % 2 == 0 ? -1f : 1f;
            Vector3 stake = p + r * sd * (hw + 0.9f);
            if (!Free(stake, 0.3f)) return;
            var anchor = RockCluster(p + r * sd * R(18f, 24f) + Vector3.up * R(14f, 22f), R(5f, 8f), rock, env, false);
            Chain(anchor.position + Vector3.down * 2f, stake + Vector3.up * 0.4f, 2f, 0.9f, iron);
            Box("Stake", stake + Vector3.up * 0.4f, new Vector3(0.7f, 0.8f, 0.7f), iron, default, false);
        });
        Scatter(8, mid, 120f, 3f, q => Fire(q + Vector3.down * 0.2f, fireC, R(1.2f, 2f)), 25f);
        noCol = false;

        var storm = Group("Storm", mid);
        var sam = storm.gameObject.AddComponent<AmbientMotion>();
        sam.mode = AmbientMotion.Mode.Lightning; sam.color = new Color(0.6f, 0.75f, 1f); sam.area = new Vector3(360f, 90f, 400f);
        var dust = Group("Dust", mid + Vector3.up * 6f);
        var dam = dust.gameObject.AddComponent<AmbientMotion>();
        dam.mode = AmbientMotion.Mode.Embers; dam.color = new Color(0.6f, 0.75f, 1f, 0.6f); dam.area = new Vector3(70f, 14f, 290f);

        Gameplay(u.player, prof, new Vector3(0f, 0.1f, -4f), new[]
        {
            W(waveAt[0], u.ghoul, u.ghoul, u.ghoul, u.ghoul),
            W(waveAt[1], u.ghoul, u.ghoul, u.ghoul, u.ghoul, u.ghoul, u.sentinel),
            W(waveAt[2], u.ghoul, u.ghoul, u.ghoul, u.ghoul, u.sentinel, u.sentinel),
        }, d =>
        {
            d.dungeonIndex = 0; d.dungeonName = "Руины Небесных Врат"; d.nextScene = "Dungeon2"; d.music = "music_d1";
            d.difficulty = 1f; d.themeColor = new Color(0.55f, 0.75f, 1f);
            d.path = path; d.pathHalfWidth = hw; d.arenaRadius = AR;
            d.boss = u.knight; d.bossSpawn = Group("BossSpawn", ac + Vector3.forward);
            d.portalPoint = portal; d.gateBars = bars;
        });
        Save("Dungeon1");
    }

    // ================= ПОДЗЕМЕЛЬЕ 2: ТРОННЫЙ ЗАЛ ДЕМОНОВ =================
    // Огромный тёмный зал-лес колонн: ковровая дорога зигзагом, далёкие стены с окнами, в конце — тронный зал.
    static void BuildDungeon2(U u)
    {
        NewScene(202);
        Lighting(Skybox("Sky_D2", new Color(0.1f, 0.08f, 0.12f), new Color(0.02f, 0.02f, 0.03f), 1f, 0.15f),
                 new Color(1.5f, 1.15f, 1.5f), new Color(1.3f, 0.82f, 0.75f), new Color(0.55f, 0.38f, 0.36f),
                 new Color(0.26f, 0.12f, 0.09f), 0.013f, Color.white, 0f, Vector3.zero);
        var prof = Profile("PP_D2", 1.7f, new Color(1.05f, 0.96f, 0.95f), 18f, 0f, 0.42f, Color.black);
        var floor = LitMat("D2_Floor", new Color(0.46f, 0.42f, 0.45f), 0.35f, 0f, texTiles, new Vector2(0.25f, 0.25f));
        var hallFloor = LitMat("D2_HallFloor", new Color(0.32f, 0.28f, 0.3f), 0.45f, 0f, texTiles, new Vector2(28f, 55f));
        var arenaFloor = LitMat("D2_ArenaFloor", new Color(0.3f, 0.27f, 0.3f), 0.35f, 0f, texTiles, new Vector2(10f, 14f));
        var wall = LitMat("D2_Wall", new Color(0.25f, 0.23f, 0.25f), 0.1f, 0f, texTiles, new Vector2(30f, 7f));
        var stone = LitMat("D2_Stone", new Color(0.36f, 0.33f, 0.36f), 0.15f, 0f, texRock);
        var statue = LitMat("D2_Statue", new Color(0.28f, 0.27f, 0.3f), 0.25f, 0.2f, texRock);
        var iron = LitMat("Iron", new Color(0.13f, 0.13f, 0.15f), 0.55f, 0.85f);
        var carpet = LitMat("D2_Carpet", new Color(0.28f, 0.03f, 0.04f), 0.05f);
        var beam = Glow("D2_LightBeam", new Color(1f, 0.45f, 0.1f), 6f);
        var cyan = Glow("D2_Cyan", new Color(0.2f, 0.85f, 1f), 3f);
        var eyes = Glow("D2_StatueEyes", new Color(1f, 0.2f, 0.1f), 6f);
        var winGlow = Glow("D2_HallWindow", new Color(1f, 0.4f, 0.12f), 2.2f);
        Color fireC = new(1f, 0.5f, 0.15f);

        var path = new[] { V(0f, -8f), V(0f, 28f), V(24f, 52f), V(24f, 88f), V(-14f, 120f), V(-14f, 150f), V(6f, 175f), V(6f, 228f) };
        const float hw = 6f, AR = 19f;
        float[] waveAt = { 25f, 112f, 180f };
        SetPath(path, hw, AR);
        Vector3 ac = Last(path);
        float total = PathLength(path), roadEnd = total - AR + 0.5f;

        // зал: X −50…62, Z −22…200, потолок на 26 м
        const float hx = 6f, hz = 89f, HW = 56f, HL = 111f, HH = 26f;
        Box("HallFloor", new Vector3(hx, -0.75f, hz), new Vector3(HW * 2f, 1f, HL * 2f), hallFloor, default, false);
        Box("HallCeiling", new Vector3(hx, HH + 0.5f, hz), new Vector3(HW * 2f + 4f, 1f, HL * 2f + 4f), stone, default, false);
        Box("HallWallL", new Vector3(hx - HW - 1f, HH * 0.5f, hz), new Vector3(2f, HH + 2f, HL * 2f + 4f), wall, default, false);
        Box("HallWallR", new Vector3(hx + HW + 1f, HH * 0.5f, hz), new Vector3(2f, HH + 2f, HL * 2f + 4f), wall, default, false);
        Box("HallWallFront", new Vector3(hx, HH * 0.5f, hz - HL - 1f), new Vector3(HW * 2f + 4f, HH + 2f, 2f), wall, default, false);
        float backZ = hz + HL + 1f, leftW = (ac.x - 10f) - (hx - HW - 2f), rightW = (hx + HW + 2f) - (ac.x + 10f);
        Box("HallWallBackL", new Vector3(hx - HW - 2f + leftW * 0.5f, HH * 0.5f, backZ), new Vector3(leftW, HH + 2f, 2f), wall, default, false);
        Box("HallWallBackR", new Vector3(ac.x + 10f + rightW * 0.5f, HH * 0.5f, backZ), new Vector3(rightW, HH + 2f, 2f), wall, default, false);
        Box("HallWallBackTop", new Vector3(ac.x, 22.5f, backZ), new Vector3(20f, 9f, 2f), wall, default, false);

        PathFloor(path, hw, total - 28f, 0f, floor, iron);
        // ковёр по центру дороги
        Strip("Carpet", path, -2f, 2f, total - 20f, 0f, 0.04f, 0f, carpet, false);

        // лес колонн по всему залу (ближние — с коллайдером, чтобы камера не проходила сквозь)
        for (float x = hx - HW + 8f; x < hx + HW - 4f; x += 15f)
            for (float z = hz - HL + 8f; z < hz + HL - 4f; z += 15f)
            {
                Vector3 q = new(x + R(-1.5f, 1.5f), 0f, z + R(-1.5f, 1.5f));
                if (!Free(q, 2.5f)) continue;
                float dp = DistToPath(path, q);
                noCol = dp > 14f;
                var pg = Group("Pillar", q);
                Box("Base", new Vector3(0f, 0.6f, 0f), new Vector3(3.6f, 1.2f, 3.6f), stone, default, true, pg);
                Box("Shaft", new Vector3(0f, HH * 0.5f, 0f), new Vector3(2.6f, HH, 2.6f), stone, default, true, pg);
                Box("Band", new Vector3(0f, 4f, 0f), new Vector3(2.85f, 0.4f, 2.85f), iron, default, false, pg);
                Box("Band", new Vector3(0f, 17f, 0f), new Vector3(2.85f, 0.4f, 2.85f), iron, default, false, pg);
                for (int k = 0; k < 4; k++)
                    Box("Spike", new Vector3(k % 2 == 0 ? -1.1f : 1.1f, 18f, k < 2 ? -1.1f : 1.1f), new Vector3(0.3f, 1.2f, 0.3f), iron, new Vector3(k < 2 ? -20f : 20f, 0f, k % 2 == 0 ? 20f : -20f), false, pg);
                if (dp < 13f && rnd.NextDouble() < 0.6)
                {
                    Vector3 toPath = (ClosestOnPath(path, q) - Flat(q)).normalized;
                    Box("Bracket", toPath * 1.5f + Vector3.up * 5f, new Vector3(0.3f, 0.3f, 0.3f), iron, default, false, pg);
                    Fire(toPath * 1.6f + Vector3.up * 5.2f, fireC, 0.5f, pg);
                }
            }
        noCol = false;

        // световые столбы и свет вдоль дороги
        AlongPath(path, 6f, roadEnd - 4f, 17f, (p, t, r, i) =>
        {
            Vector3 q = p + r * (i % 2 == 0 ? -1f : 1f) * (hw + 1.4f);
            if (!Free(q, 0.6f)) return;
            Box("LightBeam", q + Vector3.up * HH * 0.5f, new Vector3(0.22f, HH, 0.22f), beam, default, false);
            Box("BeamBase", q + Vector3.up * 0.2f, new Vector3(0.8f, 0.4f, 0.8f), iron, default, false);
            var l = Group("BeamLight", q - r * (i % 2 == 0 ? -1f : 1f) * 0.7f + Vector3.up * 3.5f).gameObject.AddComponent<Light>();
            l.type = LightType.Point; l.color = fireC; l.range = 16f; l.intensity = 14f;
        });
        // статуи демонов на местах волн
        foreach (float wd in waveAt)
        {
            Vector3 c0 = PathPoint(path, wd + 15f, out _);
            PathPoint(path, wd + 15f, out var t0);
            Vector3 r0 = Vector3.Cross(Vector3.up, t0);
            foreach (float sd in new[] { -1f, 1f })
            {
                Vector3 q = c0 + r0 * sd * (hw + 2.4f);
                if (Free(q, 1.2f)) DemonStatue(q, Yaw(-r0 * sd), 1.15f, statue, eyes);
            }
        }

        // дальние стены: окна, гигантские статуи, цепи, лучи света из-под потолка
        noCol = true;
        for (float z = hz - HL + 12f; z < hz + HL - 8f; z += 22f)
            foreach (float sd in new[] { -1f, 1f })
            {
                float x = hx + sd * (HW - 0.05f);
                Box("HallWindow", new Vector3(x, 12f, z), new Vector3(0.2f, 10f, 3.2f), winGlow, default, false);
                Box("HallWindowArch", new Vector3(x - sd * 0.1f, 17.6f, z), new Vector3(0.4f, 1.2f, 4.4f), stone, default, false);
                if (rnd.NextDouble() < 0.4) DemonStatue(new Vector3(hx + sd * (HW - 5f), 0f, z + 11f), sd > 0 ? -90f : 90f, R(3f, 4f), statue, eyes);
            }
        for (int i = 0; i < 26; i++)
        {
            Vector3 q = new(R(hx - HW + 4f, hx + HW - 4f), 0f, R(hz - HL + 4f, hz + HL - 4f));
            if (!Free(q, 3f)) continue;
            Chain(new Vector3(q.x, HH, q.z), new Vector3(q.x + R(-1f, 1f), R(6f, 15f), q.z + R(-1f, 1f)), 0f, 0.9f, iron);
        }
        for (int i = 0; i < 10; i++)
        {
            Vector3 q = new(R(hx - HW + 6f, hx + HW - 6f), 0f, R(hz - HL + 6f, hz + HL - 6f));
            if (!Free(q, 8f)) continue;
            Box("FarBeam", q + Vector3.up * HH * 0.5f, new Vector3(0.5f, HH, 0.5f), beam, new Vector3(R(-4f, 4f), 0f, R(-4f, 4f)), false);
            Cyl("FarBeamPool", q + Vector3.up * 0.02f, R(1.2f, 2f), 0.02f, beam, default, false);
        }
        noCol = false;

        // ---- тронный зал (арена) за аркой в задней стене ----
        Box("ArenaFloor", ac + new Vector3(0f, -0.49f, 0f), new Vector3(40f, 1f, 56f), arenaFloor);
        Box("ArenaWallL", ac + new Vector3(-21f, 12f, 0f), new Vector3(2f, 24f, 56f), wall);
        Box("ArenaWallR", ac + new Vector3(21f, 12f, 0f), new Vector3(2f, 24f, 56f), wall);
        Box("ArenaBack", ac + new Vector3(0f, 12f, 28f), new Vector3(44f, 24f, 2f), wall);
        Box("ArenaCeiling", ac + new Vector3(0f, 24.5f, 0f), new Vector3(44f, 1f, 58f), stone);
        for (int k = 0; k < 4; k++)
            foreach (float s in new[] { -1f, 1f })
            {
                float z = -20f + k * 12f;
                Box("ArenaPillar", ac + new Vector3(s * 17f, 11.5f, z), new Vector3(2.2f, 23f, 2.2f), stone);
                Box("ArenaBeam", ac + new Vector3(s * 14.5f, 9f, z + 6f), new Vector3(0.3f, 18f, 0.3f), beam);
                var l = Group("BeamLight", ac + new Vector3(s * 13.8f, 4f, z + 6f)).gameObject.AddComponent<Light>();
                l.type = LightType.Point; l.color = fireC; l.range = 18f; l.intensity = 16f;
            }
        Box("ThronePlatform", ac + new Vector3(0f, 1f, 21f), new Vector3(16f, 2f, 10f), stone);
        for (int i = 0; i < 4; i++) Box("ThroneStep", ac + new Vector3(0f, (i + 1) * 0.25f, 12.5f + i * 0.9f), new Vector3(10f, (i + 1) * 0.5f, 0.9f), stone);
        var th = Group("Throne", ac + new Vector3(0f, 2f, 22f));
        Box("Seat", new Vector3(0f, 0.6f, 0f), new Vector3(3.2f, 1.2f, 2.6f), stone, default, true, th);
        Box("Back", new Vector3(0f, 4f, 1.1f), new Vector3(3.6f, 7f, 0.8f), stone, default, true, th);
        Box("Inlay", new Vector3(0f, 4f, 0.68f), new Vector3(0.3f, 5.5f, 0.05f), cyan, default, false, th);
        Box("InlayH", new Vector3(0f, 5.6f, 0.68f), new Vector3(2.4f, 0.25f, 0.05f), cyan, default, false, th);
        foreach (float s in new[] { -1f, 1f })
        {
            Box("Arm", new Vector3(s * 1.7f, 1.5f, -0.1f), new Vector3(0.5f, 0.6f, 2.6f), stone, default, true, th);
            Box("BackSpike", new Vector3(s * 1.4f, 8f, 1.1f), new Vector3(0.35f, 2.4f, 0.35f), iron, new Vector3(0f, 0f, -s * 15f), false, th);
        }
        Box("CenterSpike", new Vector3(0f, 8.6f, 1.1f), new Vector3(0.4f, 3f, 0.4f), iron, default, false, th);
        Box("Window", ac + new Vector3(0f, 11f, 26.9f), new Vector3(9f, 15f, 0.2f), Glow("D2_Window", new Color(0.25f, 0.85f, 1f), 2.5f), default, false);
        for (float x = -4f; x <= 4.01f; x += 1f) Box("WindowBar", ac + new Vector3(x, 11f, 26.6f), new Vector3(0.15f, 15f, 0.15f), iron, default, false);
        for (int k = 0; k < 6; k++) Box("WindowBarH", ac + new Vector3(0f, 4.5f + k * 2.6f, 26.6f), new Vector3(9f, 0.15f, 0.15f), iron, default, false);
        for (int i = 0; i <= 10; i++)
        {
            float a = i / 10f * Mathf.PI;
            Box("WindowArch", ac + new Vector3(Mathf.Cos(a) * 5.2f, 18.5f + Mathf.Sin(a) * 3f, 26.7f), new Vector3(1.4f, 0.8f, 0.8f), stone, new Vector3(0f, 0f, a * Mathf.Rad2Deg + 90f), false);
        }
        var wl = Group("WindowLight", ac + new Vector3(0f, 9f, 23f)).gameObject.AddComponent<Light>();
        wl.type = LightType.Point; wl.color = new Color(0.25f, 0.8f, 1f); wl.range = 28f; wl.intensity = 14f;
        DemonStatue(ac + new Vector3(-8f, 0f, 19f), 0f, 2.4f, statue, eyes);
        DemonStatue(ac + new Vector3(8f, 0f, 19f), 0f, 2.4f, statue, eyes);
        DemonStatue(ac + new Vector3(-18f, 0f, -10f), 90f, 1.8f, statue, eyes);
        DemonStatue(ac + new Vector3(18f, 0f, -10f), -90f, 1.8f, statue, eyes);
        Chain(ac + new Vector3(-20f, 23f, -18f), ac + new Vector3(20f, 23f, -12f), 7f, 1.1f, iron);
        Chain(ac + new Vector3(-20f, 23f, 6f), ac + new Vector3(20f, 23f, 2f), 6f, 1.1f, iron);
        Chain(ac + new Vector3(-12f, 23.5f, 18f), ac + new Vector3(12f, 23.5f, 18f), 5f, 1f, iron);

        var dust = Group("Dust", new Vector3(hx, 7f, hz));
        var dam = dust.gameObject.AddComponent<AmbientMotion>();
        dam.mode = AmbientMotion.Mode.Embers; dam.color = new Color(1f, 0.55f, 0.2f, 0.7f); dam.area = new Vector3(70f, 16f, 230f);
        var smoke = Group("Haze", new Vector3(hx, 2f, hz));
        var hm = smoke.gameObject.AddComponent<AmbientMotion>();
        hm.mode = AmbientMotion.Mode.Dust; hm.color = new Color(0.08f, 0.05f, 0.06f, 0.25f); hm.area = new Vector3(70f, 3f, 230f);

        Gameplay(u.player, prof, new Vector3(0f, 0.1f, -4f), new[]
        {
            W(waveAt[0], u.imp, u.imp, u.imp, u.imp, u.imp, u.caster),
            W(waveAt[1], u.imp, u.imp, u.imp, u.imp, u.caster, u.caster, u.warden),
            W(waveAt[2], u.imp, u.imp, u.imp, u.caster, u.caster, u.warden, u.warden),
        }, d =>
        {
            d.dungeonIndex = 1; d.dungeonName = "Тронный Зал Демонов"; d.nextScene = "Dungeon3"; d.music = "music_d2";
            d.difficulty = 1.15f; d.themeColor = new Color(1f, 0.55f, 0.25f);
            d.path = path; d.pathHalfWidth = hw; d.arenaRadius = AR;
            d.boss = u.shaman; d.bossSpawn = Group("BossSpawn", ac + new Vector3(0f, 0f, 4f));
            d.portalPoint = Group("PortalPoint", ac + new Vector3(0f, 0f, 8f));
        });
        Save("Dungeon2");
    }

    // ================= ПОДЗЕМЕЛЬЕ 3: АДСКАЯ ЦИТАДЕЛЬ =================
    // Базальтовая дорога-зигзаг через лавовую пустошь (реки лавы проходят под дорогой), скалы, вулканы на горизонте.
    static void BuildDungeon3(U u)
    {
        NewScene(303);
        Lighting(GradientSky("Sky_D3", new Color(0.18f, 0.02f, 0.02f), new Color(1f, 0.22f, 0.06f), new Color(0.12f, 0.02f, 0.01f), new Color(0.22f, 0.03f, 0.02f), 1.1f),
                 new Color(0.9f, 0.32f, 0.2f), new Color(0.55f, 0.17f, 0.1f), new Color(0.18f, 0.05f, 0.03f),
                 new Color(0.5f, 0.16f, 0.08f), 0.0045f, new Color(1f, 0.5f, 0.32f), 1.35f, new Vector3(28f, 15f, 0f));
        var prof = Profile("PP_D3", 1.5f, new Color(1.08f, 0.92f, 0.88f), 16f, 6f, 0.36f, new Color(0.15f, 0f, 0f));
        var ground = LitMat("D3_Ground", new Color(0.55f, 0.4f, 0.36f), 0.2f, 0f, texLava, new Vector2(120f, 120f), new Color(1f, 0.32f, 0.06f) * 2.5f, texLavaEmit);
        var road = LitMat("D3_Road", new Color(0.4f, 0.24f, 0.2f), 0.25f, 0f, texTiles, new Vector2(0.22f, 0.22f));
        var arenaMat = LitMat("D3_Arena", new Color(0.24f, 0.13f, 0.1f), 0.25f, 0f, texTiles, new Vector2(10f, 10f));
        var rock = LitMat("D3_Rock", new Color(0.24f, 0.13f, 0.1f), 0.1f, 0f, texRock, new Vector2(2f, 2f));
        var mount = LitMat("D3_Mountain", new Color(0.16f, 0.07f, 0.05f), 0.08f, 0f, texRock, new Vector2(3f, 3f));
        var fort = LitMat("D3_Fortress", new Color(0.3f, 0.12f, 0.09f), 0.15f, 0f, texTiles, new Vector2(8f, 5f));
        var fortDark = LitMat("D3_FortressDark", new Color(0.12f, 0.05f, 0.04f), 0.2f, 0f, texRock);
        var iron = LitMat("Iron", new Color(0.13f, 0.13f, 0.15f), 0.55f, 0.85f);
        var steel = LitMat("D3_Steel", new Color(0.5f, 0.5f, 0.52f), 0.7f, 0.9f);
        var lava = Glow("D3_Lava", new Color(1f, 0.38f, 0.05f), 5f);
        var seal = Glow("D3_Seal", new Color(1f, 0.12f, 0.04f), 3.5f);
        var windows = Glow("D3_Window", new Color(1f, 0.45f, 0.1f), 4f);
        Color fireC = new(1f, 0.42f, 0.1f);

        var path = new[] { V(0f, -8f), V(0f, 30f), V(-30f, 60f), V(-30f, 95f), V(10f, 130f), V(10f, 160f), V(-8f, 185f), V(-8f, 232f) };
        const float hw = 9f, AR = 22f;
        float[] waveAt = { 30f, 120f, 196f };
        SetPath(path, hw, AR);
        Vector3 ac = Last(path);
        float total = PathLength(path), roadEnd = total - AR + 0.5f;
        Vector3 mid = new(-10f, 0f, 120f);

        Box("Ground", mid + Vector3.down * 0.75f, new Vector3(760f, 1f, 760f), ground, default, false);
        PathFloor(path, hw, total, AR * 0.985f, road, fortDark);
        Cyl("ArenaFloor", ac + Vector3.down * 0.99f, AR, 2f, arenaMat);
        for (int k = 0; k < 24; k++)
        {
            float a = k / 24f * Mathf.PI * 2f;
            Box("ArenaRune", ac + new Vector3(Mathf.Cos(a) * 15f, 0.04f, Mathf.Sin(a) * 15f), new Vector3(0.35f, 0.06f, 1.4f), seal, new Vector3(0f, -a * Mathf.Rad2Deg, 0f), false);
        }

        // у начала — обломки ворот
        foreach (float s in new[] { -1f, 1f })
            Box("StartSpire", path[0] + new Vector3(s * 7f, 5f, -6f), new Vector3(2.5f, 10f, 2.5f), fortDark, new Vector3(R(-6f, 6f), R(0f, 90f), s * 8f));

        // вдоль дороги: жаровни, обломки мечей, гигантские цепи с неба
        AlongPath(path, 8f, roadEnd - 4f, 26f, (p, t, r, i) =>
        {
            Vector3 q = p + r * (i % 2 == 0 ? 1f : -1f) * (hw + 1.6f);
            if (Free(q, 0.8f)) Brazier(q, fireC, 1.3f, fortDark, iron);
        });
        AlongPath(path, 3f, roadEnd - 2f, 9f, (p, t, r, i) =>
        {
            Vector3 q = p + r * Sign() * R(hw + 0.8f, hw + 4f) + t * R(-3f, 3f);
            if (!Free(q, 0.5f)) return;
            var sw = Group("BrokenSword", q, null, new Vector3(R(-25f, 25f), R(0f, 360f), R(-25f, 25f)));
            Box("Blade", new Vector3(0f, 0.6f, 0f), new Vector3(0.12f, 1.4f, 0.025f), steel, default, false, sw);
            Box("Guard", new Vector3(0f, 1.32f, 0f), new Vector3(0.42f, 0.06f, 0.08f), iron, default, false, sw);
            Box("Grip", new Vector3(0f, 1.55f, 0f), new Vector3(0.05f, 0.4f, 0.05f), iron, default, false, sw);
        });
        AlongPath(path, 20f, roadEnd - 6f, 40f, (p, t, r, i) =>
        {
            float sd = i % 2 == 0 ? -1f : 1f;
            Vector3 b = p + r * sd * (hw + 1.2f);
            if (!Free(b, 0.5f)) return;
            Chain(p + r * sd * 42f + Vector3.up * 70f + t * 18f, b + Vector3.up * 0.4f, 3f, 1.6f, iron);
            Box("Anchor", b + Vector3.up * 0.4f, new Vector3(1.4f, 1.4f, 1.4f), iron, new Vector3(0f, 45f, 0f), false);
        });

        // ---- лавовая пустошь вокруг (без коллайдеров) ----
        noCol = true;
        for (int i = 0; i < 10; i++)
        {
            Vector3 c0 = mid + new Vector3(R(-200f, 200f), 0f, R(-220f, 220f));
            float yaw = R(0f, 180f), len = R(70f, 180f), w = R(3f, 9f);
            Box("LavaRiver", c0 + Vector3.down * 0.2f, new Vector3(w, 0.1f, len), lava, new Vector3(0f, yaw, 0f), false);
            Box("LavaRiverGlow", c0 + Vector3.down * 0.22f, new Vector3(w * 2.2f, 0.08f, len + 4f), Glow("D3_LavaDim", new Color(0.8f, 0.18f, 0.03f), 1.2f), new Vector3(0f, yaw, 0f), false);
        }
        Scatter(30, mid, 200f, 3f, q =>
        {
            var pool = Cyl("LavaPool", q + Vector3.down * 0.2f, R(1.5f, 6f), 0.1f, lava, default, false);
            if (rnd.NextDouble() < 0.35) Fire(pool.transform.position + Vector3.up * 0.1f, fireC, R(0.8f, 1.6f));
        });
        Scatter(70, mid, 200f, 4f, q =>
        {
            float h = R(4f, 26f);
            Box("Spire", q + Vector3.up * h * 0.4f, new Vector3(R(2f, 7f), h, R(2f, 7f)), rock, new Vector3(R(-12f, 12f), R(0f, 90f), R(-12f, 12f)), false);
            if (rnd.NextDouble() < 0.4) Box("Shard", q + new Vector3(R(-3f, 3f), R(1f, 3f), R(-3f, 3f)), new Vector3(0.8f, R(2f, 6f), 0.8f), rock, new Vector3(R(-30f, 30f), R(0f, 90f), R(-30f, 30f)), false);
        }, 120f);
        Scatter(18, mid, 210f, 35f, q => RockCluster(q + Vector3.up * R(2f, 6f), R(12f, 26f), rock, env, false));
        for (int i = 0; i < 16; i++)
        {
            Vector3 q = mid + new Vector3(Sign() * R(70f, 170f), 0f, R(-150f, 170f));
            if (!Free(q, 40f)) continue;
            float h = R(50f, 130f);
            Box("FarSpire", q + Vector3.up * h * 0.3f, new Vector3(R(10f, 25f), h, R(10f, 25f)), rock, new Vector3(R(-5f, 5f), R(0f, 90f), R(-5f, 5f)), false);
        }
        int volcano = 0;
        MountainRing(mid, 26, 215f, 290f, 70f, 180f, mount, (p, h) =>
        {
            if (volcano++ % 5 != 2) return;
            Cyl("VolcanoLava", p + Vector3.up * h * 0.86f, h * 0.12f, 1f, lava, default, false);
            Fire(p + Vector3.up * h * 0.9f, fireC, 6f);
        });
        noCol = false;

        // цитадель за ареной
        var f = Group("Citadel", ac + new Vector3(0f, 0f, 14f));
        for (int i = 0; i < 8; i++) Box("Step", new Vector3(0f, (i + 1) * 0.15f, i + 0.5f), new Vector3(30f, (i + 1) * 0.3f, 1f), fortDark, default, true, f);
        Box("Platform", new Vector3(0f, 1.2f, 13f), new Vector3(44f, 2.4f, 10f), fortDark, default, true, f);
        Box("Facade", new Vector3(0f, 15.4f, 22f), new Vector3(44f, 26f, 8f), fort, default, true, f);
        Box("GatePanel", new Vector3(0f, 11.4f, 17.9f), new Vector3(14f, 18f, 0.3f), fortDark, default, false, f);
        Cyl("SealOuter", new Vector3(0f, 11.4f, 17.6f), 5.6f, 0.3f, seal, new Vector3(90f, 0f, 0f), false, f);
        Cyl("SealDark", new Vector3(0f, 11.4f, 17.45f), 4.6f, 0.3f, fortDark, new Vector3(90f, 0f, 0f), false, f);
        Cyl("SealCore", new Vector3(0f, 11.4f, 17.3f), 2.8f, 0.3f, seal, new Vector3(90f, 0f, 0f), false, f);
        for (int k = 0; k < 4; k++)
            Box("SealBar", new Vector3(0f, 11.4f, 17.2f), new Vector3(9f, 0.35f, 0.1f), seal, new Vector3(0f, 0f, k * 45f), false, f);
        var runes = Group("SealRunes", new Vector3(0f, 11.4f, 17.4f), f);
        runes.gameObject.AddComponent<AmbientMotion>().Configure(AmbientMotion.Mode.Spin, 12f, Vector3.forward);
        for (int k = 0; k < 16; k++)
        {
            float a = k / 16f * Mathf.PI * 2f;
            Box("Rune", new Vector3(Mathf.Cos(a) * 6.4f, Mathf.Sin(a) * 6.4f, 0f), new Vector3(0.5f, 0.9f, 0.1f), seal, new Vector3(0f, 0f, a * Mathf.Rad2Deg), false, runes);
        }
        var sl = Group("SealLight", new Vector3(0f, 11f, 14f), f).gameObject.AddComponent<Light>();
        sl.type = LightType.Point; sl.color = new Color(1f, 0.2f, 0.05f); sl.range = 30f; sl.intensity = 12f;
        foreach (float s in new[] { -1f, 1f })
        {
            foreach (float x in new[] { 9.5f, 15.5f })
            {
                Cyl("Column", new Vector3(s * x, 13.4f, 17.2f), 1.2f, 22f, fortDark, default, true, f);
                Box("ColumnCap", new Vector3(s * x, 24.8f, 17.2f), new Vector3(3f, 1f, 3f), fort, default, false, f);
            }
            Box("Tower", new Vector3(s * 26f, 19.4f, 23f), new Vector3(9f, 38f, 12f), fort, default, true, f);
            Box("TowerTop", new Vector3(s * 26f, 39f, 23f), new Vector3(10f, 1.5f, 13f), fortDark, default, false, f);
            Fire(new Vector3(s * 26f, 40f, 23f), fireC, 3f, f);
            Brazier(new Vector3(s * 12f, 2.4f, 10f), fireC, 2.2f, fortDark, iron, f);
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 2; c++)
                    Box("Window", new Vector3(s * (24.5f + c * 3f), 12f + r * 8f, 16.9f), new Vector3(0.9f, 2.4f, 0.1f), windows, default, false, f);
        }
        for (float x = -21f; x <= 21.1f; x += 3f) Box("Merlon", new Vector3(x, 29.4f, 18.6f), new Vector3(1.6f, 2f, 1.6f), fort, default, false, f);
        for (int r = 0; r < 2; r++)
            for (int c = -2; c <= 2; c++)
                if (c != 0) Box("Window", new Vector3(c * 4.2f, 22f + r * 4f, 17.9f), new Vector3(0.9f, 2.2f, 0.1f), windows, default, false, f);

        var embers = Group("Embers", mid + Vector3.up * 8f);
        var em = embers.gameObject.AddComponent<AmbientMotion>();
        em.mode = AmbientMotion.Mode.Embers; em.color = new Color(1f, 0.45f, 0.1f); em.area = new Vector3(90f, 20f, 300f);
        var ash = Group("Ash", mid + Vector3.up * 3f);
        var am = ash.gameObject.AddComponent<AmbientMotion>();
        am.mode = AmbientMotion.Mode.Dust; am.color = new Color(0.2f, 0.06f, 0.04f, 0.3f); am.area = new Vector3(80f, 5f, 300f);

        Gameplay(u.player, prof, new Vector3(0f, 0.1f, -4f), new[]
        {
            W(waveAt[0], u.soldier, u.soldier, u.soldier, u.soldier, u.caster, u.caster),
            W(waveAt[1], u.soldier, u.soldier, u.soldier, u.soldier, u.caster, u.caster, u.brute),
            W(waveAt[2], u.soldier, u.soldier, u.soldier, u.caster, u.caster, u.brute, u.brute),
        }, d =>
        {
            d.dungeonIndex = 2; d.dungeonName = "Адская Цитадель"; d.nextScene = "MainMenu"; d.music = "music_d3";
            d.difficulty = 1.3f; d.themeColor = new Color(1f, 0.35f, 0.15f);
            d.path = path; d.pathHalfWidth = hw; d.arenaRadius = AR;
            d.boss = u.colossus; d.bossSpawn = Group("BossSpawn", ac + new Vector3(0f, 0f, 2f));
        });
        Save("Dungeon3");
    }

    // ================= ГЛАВНОЕ МЕНЮ =================
    static void BuildMenu(U u)
    {
        NewScene(404);
        Lighting(Skybox("Sky_Menu", new Color(0.32f, 0.3f, 0.58f), new Color(0.08f, 0.06f, 0.12f), 0.55f, 0.6f, 0.02f),
                 new Color(0.5f, 0.48f, 0.8f), new Color(0.28f, 0.24f, 0.42f), new Color(0.08f, 0.06f, 0.1f),
                 new Color(0.14f, 0.12f, 0.24f), 0.012f, new Color(0.7f, 0.7f, 1f), 1.1f, new Vector3(35f, 160f, 0f));
        var prof = Profile("PP_Menu", 1.6f, new Color(0.95f, 0.92f, 1.08f), 16f, -8f, 0.45f, Color.black);
        var tiles = LitMat("D1_ArenaTiles", new Color(0.55f, 0.55f, 0.6f), 0.15f, 0f, texTiles, new Vector2(11f, 11f));
        var stone = LitMat("D1_Stone", new Color(0.55f, 0.55f, 0.58f), 0.1f, 0f, texRock);
        var dark = LitMat("D1_DarkStone", new Color(0.3f, 0.31f, 0.35f), 0.1f, 0f, texRock);
        var rock = LitMat("D1_Rock", new Color(0.36f, 0.34f, 0.33f), 0.05f, 0f, texRock, new Vector2(2f, 2f));
        var iron = LitMat("Iron", new Color(0.13f, 0.13f, 0.15f), 0.55f, 0.85f);
        var rune = Glow("Menu_Rune", new Color(0.55f, 0.35f, 1f), 4f);

        Cyl("Platform", new Vector3(0f, -1f, 2f), 16f, 2f, tiles);
        Box("Under", new Vector3(0f, -6f, 2f), new Vector3(22f, 8f, 22f), rock, new Vector3(0f, 20f, 0f), false);
        Box("Spike", new Vector3(0f, -13f, 2f), Vector3.one * 12f, rock, new Vector3(45f, 10f, 45f), false);
        for (int k = 0; k < 24; k++)
        {
            float a = k / 24f * Mathf.PI * 2f;
            Box("RuneStone", new Vector3(Mathf.Cos(a) * 7f, 0.03f, 1f + Mathf.Sin(a) * 7f), new Vector3(0.3f, 0.06f, 1f), rune, new Vector3(0f, -a * Mathf.Rad2Deg, 0f), false);
        }
        Gate(new Vector3(0f, 0f, 4f), stone, dark, iron, rune, out _);
        BrokenPillar(new Vector3(-12f, 0f, -2f), 7f, stone, dark);
        BrokenPillar(new Vector3(12f, 0f, 0f), 3f, stone, dark);
        for (int i = 0; i < 30; i++) RockCluster(new Vector3(Sign() * R(14f, 60f), R(-20f, 25f), R(-30f, 80f)), R(2f, 8f), rock, env, true);
        for (int i = 0; i < 8; i++) Cyl("FarTower", new Vector3(Sign() * R(50f, 120f), 0f, R(30f, 200f)), R(3f, 8f), R(80f, 140f), dark, default, false);
        Fire(new Vector3(-7f, 0f, -3f), new Color(0.6f, 0.35f, 1f), 1.2f);
        Fire(new Vector3(7f, 0f, -3f), new Color(0.6f, 0.35f, 1f), 1.2f);
        var storm = Group("Storm", new Vector3(0f, 0f, 40f));
        var sam = storm.gameObject.AddComponent<AmbientMotion>();
        sam.mode = AmbientMotion.Mode.Lightning; sam.color = new Color(0.65f, 0.55f, 1f); sam.area = new Vector3(160f, 80f, 120f);
        var dust = Group("Embers", new Vector3(0f, 5f, 0f));
        var dam = dust.gameObject.AddComponent<AmbientMotion>();
        dam.mode = AmbientMotion.Mode.Embers; dam.color = new Color(0.6f, 0.45f, 1f); dam.area = new Vector3(40f, 14f, 40f);

        var cam = MakeCamera(new Vector3(-2f, 3.5f, -13f));
        MakeVolume(prof);
        var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
        menu.heroDef = u.player;
        menu.heroSpot = Group("HeroSpot", new Vector3(0f, 0f, -1f), null, new Vector3(0f, 180f, 0f));
        menu.orbitCenter = Group("OrbitCenter", new Vector3(0f, 0f, 0f));
        menu.shadowDefs = new[] { u.sentinel, u.warden, u.soldier, u.ghoul, u.knight, u.shaman, u.colossus };
        var spots = new List<Transform>();
        Vector3[] pos = { new(-2.6f, 0f, 1.2f), new(2.6f, 0f, 1.2f), new(-4.6f, 0f, 2.2f), new(4.6f, 0f, 2.2f), new(-6.5f, 0f, 4.5f), new(6.5f, 0f, 4.5f), new(0f, 0f, 5f) };
        foreach (var p in pos) spots.Add(Group("ShadowSpot", p, null, new Vector3(0f, 180f, 0f)));
        menu.shadowSpots = spots.ToArray();
        Save("MainMenu");
    }
}
