using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// Процедурная модель персонажа + процедурные анимации (ходьба, атаки, удар, смерть, появление, поклон).
/// Строится из UnitDef — одинаково для игрока, врагов, боссов и теней.
public class CharacterRig : MonoBehaviour
{
    public Transform Model { get; private set; }
    public Transform HandR => handR ? handR : transform;
    [HideInInspector] public float speed;
    [HideInInspector] public float lunge;       // выпад вперёд при ударе (в локальных метрах), только у врагов
    [HideInInspector] public bool lookAround;   // враг на патруле остановился и осматривается

    Transform hips, torso, head, armL, armR, foreL, foreR, legL, legR, shinL, shinR, cape, coat, wingL, wingR, handR;
    TrailRenderer trailR, trailL;
    Renderer[] rends;
    MaterialPropertyBlock mpb;
    float scale = 1f;
    float phase, attackT = -1f, attackDur = 0.5f, hitT = 1f, alertT = 1f, flashT = -1f, deathT = -1f, spawnT = 1f, kneelW, kneelUntil;
    int variant, deathStyle;
    bool dual, orcLook;
    public Color GlowColor { get; private set; }
    public bool IsAttacking => attackT >= 0f;
    public bool IsSpawning => spawnT < 1f;
    public float Scale => scale;

    static Mesh cube, sphere, capsule, cylinder;
    static Mesh Prim(PrimitiveType t)
    {
        var go = GameObject.CreatePrimitive(t);
        var m = go.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(go);
        return m;
    }

    // ================= ПОСТРОЕНИЕ =================
    public void Build(UnitDef d, bool asShadow)
    {
        if (!cube) { cube = Prim(PrimitiveType.Cube); sphere = Prim(PrimitiveType.Sphere); capsule = Prim(PrimitiveType.Capsule); cylinder = Prim(PrimitiveType.Cylinder); }
        if (Model) Destroy(Model.gameObject);

        scale = d.scale * (asShadow && d.isBoss ? 0.75f : 1f);
        Color body = d.bodyColor, armor = d.armorColor, skin = d.hair ? new Color(0.78f, 0.66f, 0.58f) : d.bodyColor;
        GlowColor = d.glowColor;
        Material mBody, mArmor, mSkin, mMetal, mGlow;
        if (asShadow)
        {
            GlowColor = new Color(0.35f, 0.55f, 1f);
            // Чёрное тело + едва заметное синее свечение брони (пост-эффекты сильно усиливают эмиссию)
            mBody = FX.Lit(new Color(0.012f, 0.012f, 0.025f), 0.7f, 0f, Color.black);
            mArmor = FX.Lit(new Color(0.025f, 0.03f, 0.06f), 0.85f, 0.3f, new Color(0.004f, 0.008f, 0.032f));
            mSkin = mBody; mMetal = mArmor;
        }
        else
        {
            mBody = FX.Lit(body, 0.25f);
            mArmor = FX.Lit(armor, 0.55f, 0.4f);
            mSkin = FX.Lit(skin, 0.3f);
            mMetal = FX.Lit(new Color(0.55f, 0.56f, 0.6f), 0.85f, 0.9f);
        }
        mGlow = FX.Glow(GlowColor, 5f);
        float b = d.bulk;

        Model = new GameObject("Model").transform;
        Model.SetParent(transform, false);
        Model.localScale = Vector3.one * scale;

        hips = Node("Hips", Model, new Vector3(0f, 0.95f, 0f));
        Part(cube, hips, new Vector3(0f, -0.04f, 0f), new Vector3(0.42f * b, 0.22f, 0.25f * b), mBody);
        torso = Node("Torso", hips, new Vector3(0f, 0.06f, 0f));
        Part(cube, torso, new Vector3(0f, 0.3f, 0f), new Vector3(0.44f * b, 0.56f, 0.26f * b), mBody);
        Part(cube, torso, new Vector3(0f, 0.43f, 0.01f), new Vector3(0.5f * b, 0.32f, 0.3f * b), mArmor);
        Part(cube, torso, new Vector3(0f, 0.04f, 0f), new Vector3(0.47f * b, 0.08f, 0.29f * b), mArmor);
        Part(cylinder, torso, new Vector3(0f, 0.64f, 0f), new Vector3(0.12f, 0.06f, 0.12f), mSkin);

        // голова
        head = Node("Head", torso, new Vector3(0f, 0.7f, 0f));
        Part(sphere, head, new Vector3(0f, 0.1f, 0f), new Vector3(0.25f, 0.28f, 0.26f), mSkin);
        Part(sphere, head, new Vector3(0.055f, 0.12f, 0.115f), new Vector3(0.055f, 0.03f, 0.03f), mGlow);
        Part(sphere, head, new Vector3(-0.055f, 0.12f, 0.115f), new Vector3(0.055f, 0.03f, 0.03f), mGlow);
        if (d.hair)
        {
            Part(sphere, head, new Vector3(0f, 0.18f, -0.025f), new Vector3(0.28f, 0.2f, 0.29f), mBody);
            for (int i = -1; i <= 1; i++)
                Part(cube, head, new Vector3(i * 0.07f, 0.2f, 0.1f), new Vector3(0.06f, 0.05f, 0.14f), mBody, new Vector3(25f, i * 12f, 0f));
            Part(cube, head, new Vector3(0f, 0.12f, -0.12f), new Vector3(0.22f, 0.2f, 0.06f), mBody);
        }
        if (d.helmet)
        {
            Part(cube, head, new Vector3(0f, 0.12f, 0f), new Vector3(0.31f, 0.32f, 0.31f), mArmor);
            Part(cube, head, new Vector3(0f, 0.13f, 0.158f), new Vector3(0.22f, 0.035f, 0.01f), mGlow);
            Part(cube, head, new Vector3(0f, 0.3f, 0f), new Vector3(0.04f, 0.08f, 0.3f), mArmor);
        }
        if (d.horns)
        {
            Part(capsule, head, new Vector3(0.14f, 0.3f, 0f), new Vector3(0.06f, 0.14f, 0.06f), mArmor, new Vector3(0f, 0f, -35f));
            Part(capsule, head, new Vector3(-0.14f, 0.3f, 0f), new Vector3(0.06f, 0.14f, 0.06f), mArmor, new Vector3(0f, 0f, 35f));
            Part(capsule, head, new Vector3(0.22f, 0.45f, 0.02f), new Vector3(0.04f, 0.08f, 0.04f), mArmor, new Vector3(20f, 0f, -10f));
            Part(capsule, head, new Vector3(-0.22f, 0.45f, 0.02f), new Vector3(0.04f, 0.08f, 0.04f), mArmor, new Vector3(20f, 0f, 10f));
        }

        if (d.orc) BuildOrcShaman(d, asShadow, b, mBody, mArmor, mSkin, mGlow);

        // руки
        armL = Node("ArmL", torso, new Vector3(-0.3f * b, 0.56f, 0f));
        armR = Node("ArmR", torso, new Vector3(0.3f * b, 0.56f, 0f));
        foreL = BuildArm(armL, -1f, d, mBody, mArmor, mSkin);
        foreR = BuildArm(armR, 1f, d, mBody, mArmor, mSkin);

        // ноги
        legL = Node("LegL", hips, new Vector3(-0.12f * b, -0.05f, 0f));
        legR = Node("LegR", hips, new Vector3(0.12f * b, -0.05f, 0f));
        shinL = BuildLeg(legL, b, mBody, mArmor);
        shinR = BuildLeg(legR, b, mBody, mArmor);

        if (d.coat)
        {
            coat = Node("Coat", hips, new Vector3(0f, 0.02f, -0.12f * b));
            Part(cube, coat, new Vector3(0f, -0.3f, 0f), new Vector3(0.48f * b, 0.62f, 0.03f), mBody);
            Part(cube, hips, new Vector3(0.2f * b, -0.25f, 0.06f), new Vector3(0.08f, 0.5f, 0.2f * b), mBody, new Vector3(0f, 0f, 6f));
            Part(cube, hips, new Vector3(-0.2f * b, -0.25f, 0.06f), new Vector3(0.08f, 0.5f, 0.2f * b), mBody, new Vector3(0f, 0f, -6f));
            Part(cube, torso, new Vector3(0f, 0.62f, -0.06f), new Vector3(0.4f * b, 0.14f, 0.2f * b), mBody, new Vector3(-10f, 0f, 0f));
        }
        if (d.cape)
        {
            cape = Node("Cape", torso, new Vector3(0f, 0.6f, -0.16f * b));
            var capeMat = asShadow ? mArmor : FX.Lit(Color.Lerp(armor, GlowColor * 0.3f, 0.35f), 0.2f);
            Part(cube, cape, new Vector3(0f, -0.55f, 0f), new Vector3(0.55f * b, 1.1f, 0.03f), capeMat);
        }
        if (d.wings)
        {
            wingL = Node("WingL", torso, new Vector3(-0.12f, 0.45f, -0.16f * b));
            wingR = Node("WingR", torso, new Vector3(0.12f, 0.45f, -0.16f * b));
            foreach (var (w, s) in new[] { (wingL, -1f), (wingR, 1f) })
            {
                Part(cube, w, new Vector3(0.45f * s, 0.35f, -0.1f), new Vector3(0.9f, 0.05f, 0.05f), mArmor, new Vector3(0f, 0f, 30f * s));
                Part(cube, w, new Vector3(0.5f * s, 0.05f, -0.1f), new Vector3(0.85f, 0.7f, 0.02f), FX.Lit(armor * 0.7f, 0.2f), new Vector3(0f, 0f, 15f * s));
            }
        }

        // оружие
        dual = d.weapon == WeaponType.Daggers || d.weapon == WeaponType.Claws;
        orcLook = d.orc;
        handR = Node("HandR", foreR, new Vector3(0f, -0.32f, 0f));
        var handL = Node("HandL", foreL, new Vector3(0f, -0.32f, 0f));
        Transform tipR = BuildWeapon(handR, d.weapon, mMetal, mArmor, mGlow);
        Transform tipL = dual ? BuildWeapon(handL, d.weapon, mMetal, mArmor, mGlow) : null;
        if (tipR) trailR = MakeTrail(tipR);
        if (tipL) trailL = MakeTrail(tipL);

        rends = Model.GetComponentsInChildren<Renderer>();
        mpb = new MaterialPropertyBlock();
        if (asShadow) AddShadowAura();
    }

    /// Орк-шаман: тяжёлая челюсть с клыками, надбровья, острые уши, корона из перьев,
    /// меховая накидка, ожерелье из костей и длинная мантия. Тень получает тот же силуэт в чёрном.
    void BuildOrcShaman(UnitDef d, bool asShadow, float b, Material mBody, Material mArmor, Material mSkin, Material mGlow)
    {
        Material bone = asShadow ? mArmor : FX.Lit(new Color(0.86f, 0.82f, 0.7f), 0.35f);
        Material fur = asShadow ? mBody : FX.Lit(new Color(0.22f, 0.16f, 0.12f), 0.05f);
        Material feather = asShadow ? mArmor : FX.Lit(d.accentColor, 0.2f);
        Material feather2 = asShadow ? mBody : FX.Lit(Color.Lerp(d.accentColor, Color.black, 0.55f), 0.2f);
        Material robe = asShadow ? mBody : FX.Lit(d.armorColor, 0.15f);
        Material trim = asShadow ? mArmor : FX.Lit(Color.Lerp(d.accentColor, new Color(0.9f, 0.7f, 0.3f), 0.6f), 0.5f, 0.6f);

        // лицо
        Part(sphere, head, new Vector3(0f, 0.02f, 0.06f), new Vector3(0.27f, 0.17f, 0.22f), mSkin);          // массивная челюсть
        Part(cube, head, new Vector3(0f, 0.17f, 0.115f), new Vector3(0.24f, 0.045f, 0.06f), mSkin, new Vector3(-12f, 0f, 0f)); // надбровья
        Part(sphere, head, new Vector3(0f, 0.09f, 0.14f), new Vector3(0.07f, 0.06f, 0.07f), mSkin);          // приплюснутый нос
        foreach (float s in new[] { -1f, 1f })
        {
            Part(capsule, head, new Vector3(0.065f * s, 0.02f, 0.15f), new Vector3(0.028f, 0.05f, 0.028f), bone, new Vector3(-10f, 0f, -12f * s)); // клыки
            Part(cube, head, new Vector3(0.15f * s, 0.12f, -0.01f), new Vector3(0.12f, 0.035f, 0.05f), mSkin, new Vector3(0f, -20f * s, 25f * s)); // уши
        }

        // корона из перьев
        var crown = Node("FeatherCrown", head, new Vector3(0f, 0.2f, -0.02f));
        Part(cylinder, crown, Vector3.zero, new Vector3(0.3f, 0.03f, 0.3f), trim);
        for (int i = 0; i < 11; i++)
        {
            float a = Mathf.Lerp(-80f, 80f, i / 10f);
            float len = 0.32f + 0.12f * (1f - Mathf.Abs(a) / 80f);
            var f = Node("Feather", crown, Vector3.zero);
            f.localRotation = Quaternion.Euler(-18f, 0f, a);
            Part(cube, f, new Vector3(0f, len * 0.5f + 0.05f, -0.06f), new Vector3(0.05f, len, 0.012f), i % 2 == 0 ? feather : feather2);
            Part(cube, f, new Vector3(0f, len + 0.04f, -0.06f), new Vector3(0.03f, 0.05f, 0.014f), mGlow);
        }
        Part(sphere, crown, new Vector3(0f, 0.02f, 0.15f), new Vector3(0.06f, 0.06f, 0.03f), mGlow); // самоцвет во лбу

        // меховая накидка и ожерелье из костей
        foreach (float s in new[] { -1f, 1f })
            Part(sphere, torso, new Vector3(0.22f * s * b, 0.6f, -0.01f), new Vector3(0.28f * b, 0.18f, 0.34f * b), fur);
        Part(sphere, torso, new Vector3(0f, 0.63f, -0.08f), new Vector3(0.42f * b, 0.16f, 0.24f * b), fur);
        for (int i = 0; i < 9; i++)
        {
            float a = Mathf.Lerp(-70f, 70f, i / 8f) * Mathf.Deg2Rad;
            Vector3 p = new(Mathf.Sin(a) * 0.2f * b, 0.5f - Mathf.Cos(a) * 0.06f, 0.15f * b + Mathf.Cos(a) * 0.02f);
            if (i == 4) Part(sphere, torso, p + Vector3.down * 0.04f, new Vector3(0.09f, 0.1f, 0.06f), bone); // черепок
            else Part(capsule, torso, p, new Vector3(0.025f, 0.045f, 0.025f), bone);
        }

        // длинная мантия до щиколоток
        var skirt = Node("Robe", hips, new Vector3(0f, -0.02f, 0f));
        Part(cube, skirt, new Vector3(0f, -0.38f, 0f), new Vector3(0.5f * b, 0.72f, 0.34f * b), robe);
        Part(cube, skirt, new Vector3(0f, -0.74f, 0f), new Vector3(0.56f * b, 0.06f, 0.38f * b), trim);
        Part(cube, skirt, new Vector3(0f, -0.38f, 0.172f * b), new Vector3(0.1f, 0.72f, 0.01f), trim);
        Part(cube, torso, new Vector3(0f, 0.04f, 0f), new Vector3(0.5f * b, 0.07f, 0.32f * b), trim); // пояс
        coat = skirt; // развевается при ходьбе как плащ
    }

    Transform BuildArm(Transform arm, float side, UnitDef d, Material mBody, Material mArmor, Material mSkin)
    {
        Part(capsule, arm, new Vector3(0f, -0.16f, 0f), new Vector3(0.13f, 0.17f, 0.13f), mBody);
        if (d.pads)
        {
            Part(cube, arm, new Vector3(0.03f * side, 0.03f, 0f), new Vector3(0.24f, 0.13f, 0.26f), mArmor, new Vector3(0f, 0f, -18f * side));
            Part(cube, arm, new Vector3(0.08f * side, 0.12f, 0f), new Vector3(0.05f, 0.12f, 0.05f), mArmor, new Vector3(0f, 0f, -25f * side));
        }
        var fore = Node("Fore", arm, new Vector3(0f, -0.32f, 0f));
        Part(capsule, fore, new Vector3(0f, -0.15f, 0f), new Vector3(0.11f, 0.15f, 0.11f), mBody);
        Part(cube, fore, new Vector3(0f, -0.2f, 0f), new Vector3(0.135f, 0.14f, 0.135f), mArmor);
        Part(sphere, fore, new Vector3(0f, -0.32f, 0f), new Vector3(0.1f, 0.1f, 0.1f), mSkin);
        return fore;
    }

    Transform BuildLeg(Transform leg, float b, Material mBody, Material mArmor)
    {
        Part(capsule, leg, new Vector3(0f, -0.21f, 0f), new Vector3(0.16f * b, 0.22f, 0.16f * b), mBody);
        var shin = Node("Shin", leg, new Vector3(0f, -0.43f, 0f));
        Part(capsule, shin, new Vector3(0f, -0.2f, 0f), new Vector3(0.13f * b, 0.2f, 0.13f * b), mBody);
        Part(cube, shin, new Vector3(0f, -0.14f, 0.03f), new Vector3(0.15f * b, 0.22f, 0.12f), mArmor);
        Part(cube, shin, new Vector3(0f, -0.43f, 0.04f), new Vector3(0.14f * b, 0.1f, 0.25f), mArmor);
        return shin;
    }

    Transform BuildWeapon(Transform hand, WeaponType w, Material metal, Material armor, Material glow)
    {
        Transform tip = Node("Tip", hand, Vector3.zero);
        switch (w)
        {
            case WeaponType.Sword:
            case WeaponType.Greatsword:
                float L = w == WeaponType.Greatsword ? 1.5f : 0.9f, W = w == WeaponType.Greatsword ? 0.13f : 0.07f;
                Part(cylinder, hand, new Vector3(0f, 0f, 0f), new Vector3(0.045f, 0.1f, 0.045f), armor, new Vector3(90f, 0f, 0f));
                Part(cube, hand, new Vector3(0f, 0f, 0.1f), new Vector3(W * 3.2f, 0.045f, 0.05f), armor);
                Part(cube, hand, new Vector3(0f, 0f, 0.12f + L * 0.5f), new Vector3(W, 0.018f, L), metal);
                Part(cube, hand, new Vector3(0f, 0.012f, 0.12f + L * 0.5f), new Vector3(W * 0.25f, 0.01f, L * 0.95f), glow);
                tip.localPosition = new Vector3(0f, 0f, 0.12f + L);
                break;
            case WeaponType.Axe:
                Part(cylinder, hand, new Vector3(0f, 0f, 0.35f), new Vector3(0.05f, 0.55f, 0.05f), armor, new Vector3(90f, 0f, 0f));
                Part(cube, hand, new Vector3(0f, 0.15f, 0.8f), new Vector3(0.04f, 0.35f, 0.28f), metal);
                Part(cube, hand, new Vector3(0f, 0.32f, 0.8f), new Vector3(0.045f, 0.03f, 0.3f), glow);
                tip.localPosition = new Vector3(0f, 0.2f, 0.85f);
                break;
            case WeaponType.Claws:
                for (int i = -1; i <= 1; i++)
                    Part(cube, hand, new Vector3(i * 0.035f, 0f, 0.16f), new Vector3(0.018f, 0.018f, 0.3f), glow, new Vector3(0f, i * 8f, 0f));
                tip.localPosition = new Vector3(0f, 0f, 0.3f);
                break;
            case WeaponType.Staff:
                Part(cylinder, hand, new Vector3(0f, 0f, 0.35f), new Vector3(0.04f, 0.8f, 0.04f), armor, new Vector3(90f, 0f, 0f));
                Part(sphere, hand, new Vector3(0f, 0f, 1.2f), new Vector3(0.18f, 0.18f, 0.18f), glow);
                if (orcLook)
                {
                    // посох шамана: черепок с рогами и обмотка
                    Part(sphere, hand, new Vector3(0f, 0.02f, 1.02f), new Vector3(0.17f, 0.15f, 0.17f), armor);
                    Part(capsule, hand, new Vector3(0.12f, 0.08f, 1.08f), new Vector3(0.04f, 0.12f, 0.04f), armor, new Vector3(30f, 0f, -50f));
                    Part(capsule, hand, new Vector3(-0.12f, 0.08f, 1.08f), new Vector3(0.04f, 0.12f, 0.04f), armor, new Vector3(30f, 0f, 50f));
                    for (int i = 0; i < 3; i++) Part(cylinder, hand, new Vector3(0f, 0f, 0.55f + i * 0.12f), new Vector3(0.055f, 0.02f, 0.055f), metal, new Vector3(90f, 0f, 0f));
                }
                tip.localPosition = new Vector3(0f, 0f, 1.2f);
                break;
            case WeaponType.Daggers:
                Part(cylinder, hand, Vector3.zero, new Vector3(0.035f, 0.07f, 0.035f), armor, new Vector3(90f, 0f, 0f));
                Part(cube, hand, new Vector3(0f, 0f, 0.07f), new Vector3(0.12f, 0.03f, 0.03f), armor);
                Part(cube, hand, new Vector3(0f, 0f, 0.3f), new Vector3(0.05f, 0.012f, 0.45f), metal);
                Part(cube, hand, new Vector3(0f, 0.008f, 0.3f), new Vector3(0.012f, 0.008f, 0.43f), glow);
                tip.localPosition = new Vector3(0f, 0f, 0.53f);
                break;
            default:
                return null;
        }
        return tip;
    }

    TrailRenderer MakeTrail(Transform tip)
    {
        var tr = tip.gameObject.AddComponent<TrailRenderer>();
        tr.time = 0.16f;
        tr.minVertexDistance = 0.05f;
        tr.widthMultiplier = 0.35f * scale;
        tr.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        tr.sharedMaterial = FX.FXMat(true, FX.Tex.Beam, 3f);
        var c = GlowColor; c.a = 0.9f;
        var c2 = GlowColor; c2.a = 0f;
        tr.startColor = c; tr.endColor = c2;
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.emitting = false;
        return tr;
    }

    void AddShadowAura()
    {
        var smoke = FX.MakePS("Aura", hips.position, Quaternion.Euler(-90f, 0f, 0f), hips, FX.FXMat(false, FX.Tex.Smoke), true);
        var m = smoke.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.4f * scale, 0.9f * scale); m.startColor = new Color(0.02f, 0.01f, 0.06f, 0.55f);
        var sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 15f; sh.radius = 0.3f * scale;
        var em = smoke.emission; em.rateOverTime = 14f;
        smoke.Play();
        var sparks = FX.MakePS("AuraSparks", hips.position, Quaternion.Euler(-90f, 0f, 0f), hips, FX.FXMat(true, FX.Tex.Dot, 3f), true);
        m = sparks.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.04f * scale, 0.1f * scale); m.startColor = GlowColor;
        sh = sparks.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 20f; sh.radius = 0.35f * scale;
        em = sparks.emission; em.rateOverTime = 12f;
        sparks.Play();
    }

    static Transform Node(string n, Transform parent, Vector3 pos)
    {
        var t = new GameObject(n).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        return t;
    }

    static void Part(Mesh mesh, Transform parent, Vector3 pos, Vector3 size, Material mat, Vector3 euler = default)
    {
        var go = new GameObject(mesh.name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    // ================= УПРАВЛЕНИЕ =================
    public void PlayAttack(int v, float duration)
    {
        variant = v; attackDur = Mathf.Max(0.1f, duration); attackT = 0f;
    }
    public void Hit() { hitT = 0f; Flash(); }
    public void Flash() { flashT = 0.09f; }
    public void PlaySpawn() { spawnT = 0f; if (Model) Model.localPosition = Vector3.down * 2.2f * scale; }
    /// style: 0 — падает на спину, 1 — лицом вперёд, 2 — на бок.
    public void PlayDeath(int style = 0) { deathStyle = style; deathT = 0f; attackT = -1f; SetTrails(false); foreach (var ps in GetComponentsInChildren<ParticleSystem>()) ps.Stop(); }
    /// Отмена позы смерти (воскрешение): персонаж поднимается из земли, как при появлении.
    public void PlayRevive() { deathT = -1f; Model.localRotation = Quaternion.identity; spawnT = 0f; foreach (var ps in GetComponentsInChildren<ParticleSystem>()) ps.Play(); }
    /// Поза «заметил врага»: корпус назад, руки в стороны.
    public void PlayAlert() { alertT = 0f; }
    public void Kneel(float seconds) { kneelUntil = Time.time + seconds; }

    public void SinkAndDestroy(float delay, float sinkTime = 1.5f) => StartCoroutine(Sink(delay, sinkTime));
    IEnumerator Sink(float delay, float sinkTime)
    {
        yield return new WaitForSeconds(delay);
        float t = 0f;
        Vector3 p0 = Model ? Model.localPosition : Vector3.zero;
        while (t < sinkTime && Model) { t += Time.deltaTime; Model.localPosition = p0 + Vector3.down * (t / sinkTime) * 1.2f * scale; yield return null; }
        Destroy(gameObject);
    }

    void SetTrails(bool on)
    {
        if (trailR) trailR.emitting = on && !(dual && variant == 1);
        if (trailL) trailL.emitting = on && variant != 0;
    }

    static float EaseOut(float k) => 1f - (1f - k) * (1f - k);
    static float EaseIn(float k) => k * k;

    // ================= АНИМАЦИЯ =================
    void Update()
    {
        if (!Model) return;
        float dt = Time.deltaTime, t = Time.time;

        if (flashT > 0f)
        {
            flashT -= dt;
            mpb.SetColor("_EmissionColor", flashT > 0f ? new Color(2.5f, 2.5f, 2.5f) : Color.black);
            foreach (var r in rends) if (r) { if (flashT > 0f) r.SetPropertyBlock(mpb); else r.SetPropertyBlock(null); }
        }

        if (spawnT < 1f)
        {
            spawnT = Mathf.Min(1f, spawnT + dt / 0.9f);
            Model.localPosition = new Vector3(0f, Mathf.Lerp(-2.2f * scale, 0f, EaseOut(spawnT)), 0f);
        }

        if (deathT >= 0f)
        {
            deathT += dt;
            float k = EaseIn(Mathf.Clamp01(deathT / 0.75f));
            Model.localRotation = deathStyle == 1 ? Quaternion.Euler(84f * k, 0f, 0f)
                                : deathStyle == 2 ? Quaternion.Euler(-12f * k, 0f, 86f * k)
                                : Quaternion.Euler(-82f * k, 0f, 0f);
            float armX = deathStyle == 1 ? -60f : -150f;   // падая вперёд, руки выставлены перед собой
            armL.localRotation = Quaternion.Slerp(armL.localRotation, Quaternion.Euler(armX, 0f, -30f), dt * 5f);
            armR.localRotation = Quaternion.Slerp(armR.localRotation, Quaternion.Euler(armX, 0f, 30f), dt * 5f);
            legL.localRotation = Quaternion.Slerp(legL.localRotation, Quaternion.Euler(-15f, 0f, -8f), dt * 5f);
            legR.localRotation = Quaternion.Slerp(legR.localRotation, Quaternion.Euler(-5f, 0f, 8f), dt * 5f);
            return;
        }

        // --- локомоция ---
        float a = Mathf.Clamp(speed / (4f * scale), 0f, 1.3f);
        phase += dt * (speed / scale) * 2.3f;
        float sn = Mathf.Sin(phase), cs = Mathf.Cos(phase);
        float breathe = Mathf.Sin(t * 2.2f) * (1f - Mathf.Min(1f, a));

        Quaternion qLegL = Quaternion.Euler(-sn * 38f * a, 0f, 0f);
        Quaternion qLegR = Quaternion.Euler(sn * 38f * a, 0f, 0f);
        Quaternion qShinL = Quaternion.Euler(Mathf.Max(0f, cs) * 55f * a + 4f, 0f, 0f);
        Quaternion qShinR = Quaternion.Euler(Mathf.Max(0f, -cs) * 55f * a + 4f, 0f, 0f);
        Quaternion qArmL = Quaternion.Euler(sn * 35f * a, 0f, -7f - 3f * breathe);
        Quaternion qArmR = Quaternion.Euler(-sn * 35f * a, 0f, 7f + 3f * breathe);
        Quaternion qForeL = Quaternion.Euler(-20f - 30f * a, 0f, 0f);
        Quaternion qForeR = Quaternion.Euler(-20f - 30f * a, 0f, 0f);
        float hipY = 0.95f + Mathf.Abs(cs) * 0.05f * a + breathe * 0.008f;
        float torsoPitch = 9f * a + breathe * 1.5f, torsoYaw = sn * 7f * a;

        // --- атака ---
        if (attackT >= 0f)
        {
            attackT += dt / attackDur;
            float p = attackT;
            if (p >= 1f) { attackT = -1f; SetTrails(false); }
            else
            {
                float ang = p < 0.4f ? Mathf.Lerp(0f, -200f, EaseOut(p / 0.4f))
                          : p < 0.6f ? Mathf.Lerp(-200f, -45f, EaseIn((p - 0.4f) / 0.2f))
                          : Mathf.Lerp(-45f, 0f, (p - 0.6f) / 0.4f);
                float twist = p < 0.4f ? Mathf.Lerp(0f, 30f, p / 0.4f) : p < 0.6f ? Mathf.Lerp(30f, -30f, (p - 0.4f) / 0.2f) : Mathf.Lerp(-30f, 0f, (p - 0.6f) / 0.4f);
                SetTrails(p > 0.36f && p < 0.7f);
                bool left = dual && variant == 1;
                if (variant == 2)
                {
                    qArmL = Quaternion.Euler(ang, 0f, -12f);
                    qArmR = Quaternion.Euler(ang, 0f, 12f);
                    qForeL = qForeR = Quaternion.Euler(-15f, 0f, 0f);
                    torsoPitch += -ang * 0.08f;
                }
                else if (variant == 1 && !dual)
                {
                    float raise = Mathf.Clamp01(p / 0.3f) * (1f - Mathf.Clamp01((p - 0.7f) / 0.3f));
                    float yaw = p < 0.4f ? Mathf.Lerp(0f, 80f, EaseOut(p / 0.4f)) : p < 0.6f ? Mathf.Lerp(80f, -70f, EaseIn((p - 0.4f) / 0.2f)) : Mathf.Lerp(-70f, 0f, (p - 0.6f) / 0.4f);
                    qArmR = Quaternion.Euler(-85f * raise, yaw * raise, 0f);
                    qForeR = Quaternion.Euler(-10f, 0f, 0f);
                    torsoYaw += twist * 1.2f;
                }
                else if (left)
                {
                    qArmL = Quaternion.Euler(ang, 0f, -15f);
                    qForeL = Quaternion.Euler(-25f, 0f, 0f);
                    torsoYaw -= twist;
                }
                else
                {
                    qArmR = Quaternion.Euler(ang, 0f, 15f);
                    qForeR = Quaternion.Euler(-25f, 0f, 0f);
                    torsoYaw += twist;
                }
            }
        }

        // --- тревога ---
        if (alertT < 1f)
        {
            alertT += dt / 0.6f;
            float w = Mathf.Sin(Mathf.Clamp01(alertT) * Mathf.PI);
            qArmL = Quaternion.Slerp(qArmL, Quaternion.Euler(-40f, 0f, -70f), w);
            qArmR = Quaternion.Slerp(qArmR, Quaternion.Euler(-40f, 0f, 70f), w);
            torsoPitch -= 16f * w;
        }

        // выпад: чуть назад на замахе, вперёд на ударе и обратно
        if (spawnT >= 1f)
        {
            float z = 0f, p = attackT;
            if (p >= 0f && lunge > 0f)
                z = p < 0.4f ? -0.35f * (p / 0.4f) : p < 0.6f ? Mathf.Lerp(-0.35f, 1f, (p - 0.4f) / 0.2f) : Mathf.Lerp(1f, 0f, (p - 0.6f) / 0.4f);
            Model.localPosition = new Vector3(0f, 0f, z * lunge * scale);
        }

        // --- поклон (Arise) ---
        kneelW = Mathf.MoveTowards(kneelW, Time.time < kneelUntil ? 1f : 0f, dt * 3f);
        if (kneelW > 0f)
        {
            float w = kneelW;
            qLegL = Quaternion.Slerp(qLegL, Quaternion.Euler(-88f, 0f, -5f), w);
            qShinL = Quaternion.Slerp(qShinL, Quaternion.Euler(88f, 0f, 0f), w);
            qLegR = Quaternion.Slerp(qLegR, Quaternion.Euler(5f, 0f, 5f), w);
            qShinR = Quaternion.Slerp(qShinR, Quaternion.Euler(88f, 0f, 0f), w);
            qArmL = Quaternion.Slerp(qArmL, Quaternion.Euler(-50f, 0f, -10f), w);
            qArmR = Quaternion.Slerp(qArmR, Quaternion.Euler(-20f, 0f, 20f), w);
            hipY = Mathf.Lerp(hipY, 0.52f, w);
            torsoPitch = Mathf.Lerp(torsoPitch, 28f, w);
        }

        // --- реакция на удар ---
        if (hitT < 1f) { hitT += dt / 0.25f; torsoPitch -= 18f * (1f - hitT); }

        legL.localRotation = qLegL; legR.localRotation = qLegR;
        shinL.localRotation = qShinL; shinR.localRotation = qShinR;
        armL.localRotation = qArmL; armR.localRotation = qArmR;
        foreL.localRotation = qForeL; foreR.localRotation = qForeR;
        hips.localPosition = new Vector3(0f, hipY, 0f);
        torso.localRotation = Quaternion.Euler(torsoPitch, torsoYaw, 0f);
        // GetInstanceID сдвигает фазу, чтобы враги не крутили головой синхронно
        float headYaw = lookAround ? Mathf.Sin(t * 1.7f + (Mathf.Abs(GetHashCode()) % 100) * 0.3f) * 50f : 0f;
        head.localRotation = Quaternion.Euler(-torsoPitch * 0.4f + (kneelW * 20f), headYaw, 0f);
        if (cape) cape.localRotation = Quaternion.Euler(8f + a * 35f + Mathf.Sin(t * 7f) * 3f * (0.3f + a), 0f, 0f);
        if (coat) coat.localRotation = Quaternion.Euler(6f + a * 40f + Mathf.Sin(t * 9f) * 4f * a, 0f, 0f);
        if (wingL)
        {
            float flap = Mathf.Sin(t * 3f) * 12f;
            wingL.localRotation = Quaternion.Euler(0f, 25f, flap);
            wingR.localRotation = Quaternion.Euler(0f, -25f, -flap);
        }
    }
}
