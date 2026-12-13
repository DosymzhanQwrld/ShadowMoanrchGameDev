using System;
using System.Collections.Generic;
using UnityEngine;

/// Процедурный звук: все SFX и музыка синтезируются в коде (никаких аудиофайлов не нужно).
/// Чтобы заменить звук на свой — положите AudioClip в Resources/Audio с тем же именем (например "hit").
public class SoundBank : MonoBehaviour
{
    const int SR = 22050;
    static SoundBank inst;
    static readonly Dictionary<string, AudioClip> clips = new();
    AudioSource[] pool;
    AudioSource musicA, musicB;
    int next;
    string currentMusic;

    static SoundBank I
    {
        get
        {
            if (!inst)
            {
                inst = new GameObject("[SoundBank]").AddComponent<SoundBank>();
                inst.Init();
            }
            return inst;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; clips.Clear(); }

    void Init()
    {
        pool = new AudioSource[16];
        for (int i = 0; i < pool.Length; i++) { pool[i] = gameObject.AddComponent<AudioSource>(); pool[i].playOnAwake = false; }
        musicA = gameObject.AddComponent<AudioSource>(); musicB = gameObject.AddComponent<AudioSource>();
        foreach (var m in new[] { musicA, musicB }) { m.loop = true; m.playOnAwake = false; m.volume = 0f; }
        AudioListener.volume = PlayerPrefs.GetFloat("SM_Volume", 0.8f);
    }

    public static void Play(string key, float volume = 1f, float pitch = 1f)
    {
        var clip = Get(key);
        if (!clip) return;
        var s = I.pool[I.next = (I.next + 1) % I.pool.Length];
        s.pitch = pitch * UnityEngine.Random.Range(0.96f, 1.04f);
        s.PlayOneShot(clip, volume);
    }

    public static void PlayMusic(string key, float volume = 0.45f)
    {
        if (I.currentMusic == key) return;
        I.currentMusic = key;
        var clip = Get(key);
        var (from, to) = I.musicA.isPlaying && I.musicA.volume > 0.01f ? (I.musicA, I.musicB) : (I.musicB, I.musicA);
        to.clip = clip; to.volume = 0f; to.Play();
        I.StopAllCoroutines();
        I.StartCoroutine(I.Crossfade(from, to, volume));
    }

    System.Collections.IEnumerator Crossfade(AudioSource from, AudioSource to, float vol)
    {
        float t = 0f, v0 = from.volume;
        while (t < 1.5f) { t += Time.unscaledDeltaTime; float k = t / 1.5f; from.volume = v0 * (1f - k); to.volume = vol * k; yield return null; }
        from.Stop();
    }

    static AudioClip Get(string key)
    {
        if (clips.TryGetValue(key, out var c)) return c;
        c = Resources.Load<AudioClip>("Audio/" + key);
        if (!c) c = Synth(key);
        clips[key] = c;
        return c;
    }

    // ================= СИНТЕЗ =================
    static uint rng = 12345;
    static float Noise() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng / (float)uint.MaxValue) * 2f - 1f; }
    static float Saw(float ph) => 2f * (ph - Mathf.Floor(ph + 0.5f));
    static float Sin(float ph) => Mathf.Sin(ph * Mathf.PI * 2f);

    static AudioClip Make(string name, float dur, Func<float, float> f, bool loop = false)
    {
        int n = Mathf.CeilToInt(dur * SR);
        var d = new float[n];
        float peak = 0.0001f;
        for (int i = 0; i < n; i++) { d[i] = f(i / (float)SR); peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
        float g = 0.9f / peak;
        for (int i = 0; i < n; i++) d[i] *= g;
        if (loop)
        {
            int fade = SR / 2; // сглаживаем шов лупа
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; d[i] = d[i] * k + d[n - fade + i] * (1f - k); }
            Array.Resize(ref d, n - fade);
            n -= fade;
        }
        var clip = AudioClip.Create(name, n, 1, SR, false);
        clip.SetData(d, 0);
        return clip;
    }

    static AudioClip Synth(string key)
    {
        float lp = 0f, lp2 = 0f, ph = 0f, ph2 = 0f;
        switch (key)
        {
            case "swing":
                return Make(key, 0.22f, t => { float e = Mathf.Sin(Mathf.PI * t / 0.22f); float a = 0.05f + 0.5f * t / 0.22f; lp += (Noise() - lp) * a; return lp * e * e; });
            case "dash":
                return Make(key, 0.35f, t => { float e = Mathf.Sin(Mathf.PI * t / 0.35f); lp += (Noise() - lp) * (0.3f - 0.25f * t / 0.35f); return lp * e; });
            case "hit":
                return Make(key, 0.25f, t => { ph += (60f + 140f * Mathf.Exp(-t * 25f)) / SR; return Sin(ph) * Mathf.Exp(-t * 16f) + Noise() * Mathf.Exp(-t * 55f) * 0.6f + Sin(t * 2300f) * Mathf.Exp(-t * 40f) * 0.15f; });
            case "heavy":
                return Make(key, 0.5f, t => { ph += (35f + 110f * Mathf.Exp(-t * 15f)) / SR; lp += (Noise() - lp) * 0.2f; return (float)Math.Tanh((Sin(ph) * Mathf.Exp(-t * 7f) + lp * Mathf.Exp(-t * 12f)) * 2.2f); });
            case "hurt":
                return Make(key, 0.3f, t => { ph += (90f + 60f * Mathf.Exp(-t * 10f)) / SR; return (float)Math.Tanh(Saw(ph) * 2f) * Mathf.Exp(-t * 10f) * 0.6f + Noise() * Mathf.Exp(-t * 30f) * 0.5f; });
            case "death":
                return Make(key, 0.75f, t => { ph += (50f + 160f * Mathf.Exp(-t * 4f)) / SR; lp += ((Saw(ph) + Noise() * 0.6f) - lp) * 0.15f; return lp * Mathf.Exp(-t * 4f); });
            case "spawn":
                return Make(key, 1.1f, t => { lp += (Noise() - lp) * 0.03f; ph += 38f / SR; float e = Mathf.Sin(Mathf.PI * t / 1.1f); return (lp * 3f + Sin(ph) * 0.6f) * e; });
            case "thunder":
                // глубокий раскат: шум через два фильтра низких частот + короткий мягкий удар в начале
                return Make(key, 2.6f, t => { lp += (Noise() - lp) * 0.03f; lp2 += (lp - lp2) * 0.06f; ph += (38f + 20f * Mathf.Exp(-t * 3f)) / SR; float e = Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 1.5f) * (0.75f + 0.25f * Mathf.Sin(t * 9f)); return lp2 * 6f * e + Sin(ph) * Mathf.Exp(-t * 4f) * 0.35f + lp * Mathf.Exp(-t * 14f) * 0.5f; });
            case "slam":
                return Make(key, 1.3f, t => { ph += (30f + 70f * Mathf.Exp(-t * 6f)) / SR; lp += (Noise() - lp) * 0.08f; return (float)Math.Tanh((Sin(ph) * Mathf.Exp(-t * 3f) + lp * 2f * Mathf.Exp(-t * 4f)) * 2f); });
            case "explode":
                return Make(key, 0.7f, t => { ph += (40f + 80f * Mathf.Exp(-t * 10f)) / SR; lp += (Noise() - lp) * 0.15f; return Sin(ph) * Mathf.Exp(-t * 6f) + lp * 1.5f * Mathf.Exp(-t * 5f); });
            case "cast":
                return Make(key, 0.5f, t => { ph += (300f + 900f * t) / SR; return Sin(ph) * Mathf.Sin(Mathf.PI * t / 0.5f) * 0.6f + Noise() * 0.25f * Mathf.Exp(-t * 6f); });
            case "roar":
                return Make(key, 1.7f, t => { ph += (62f + 8f * Mathf.Sin(t * 30f)) / SR; lp += (Noise() - lp) * (0.08f + 0.05f * Mathf.Sin(t * 13f)); float e = Mathf.Min(1f, t * 6f) * Mathf.Exp(-t * 1.4f); return (float)Math.Tanh((Saw(ph) + lp * 3f) * 2.5f) * e; });
            // --- голоса врагов ---
            case "growl":
                return Make(key, 0.55f, t => { ph += (85f - 30f * t + 7f * Mathf.Sin(t * 45f)) / SR; lp += (Noise() - lp) * 0.12f; float e = Mathf.Sin(Mathf.PI * t / 0.55f); return (float)Math.Tanh((Saw(ph) + lp * 1.6f) * 2f) * e; });
            case "enemy_hurt":
                return Make(key, 0.18f, t => { ph += (210f - 500f * t) / SR; lp += (Noise() - lp) * 0.35f; return (Saw(ph) * 0.6f + lp * 0.5f) * Mathf.Exp(-t * 18f); });
            case "charge_orb":
                return Make(key, 0.4f, t => { ph += (160f + 1400f * t) / SR; float e = t / 0.4f; return (Sin(ph) * 0.6f + Sin(ph * 1.5f) * 0.3f + Noise() * 0.12f) * e * Mathf.Min(1f, (0.4f - t) * 25f); });
            case "wave":
                return Make(key, 1.6f, t => { ph += 73.4f / SR; ph2 += 110f / SR; lp += ((Saw(ph) + Saw(ph2) * 0.7f) - lp) * 0.06f; float e = Mathf.Min(1f, t * 3f) * Mathf.Exp(-t * 1.2f); return lp * e; });
            case "clear":
                return Bell(key, new[] { 392f, 523.3f, 659.3f }, 0.12f, 1.6f);
            case "victory":
                return Bell(key, new[] { 261.6f, 329.6f, 392f, 523.3f, 659.3f, 784f }, 0.13f, 3.2f);
            case "summon":
                return Make(key, 1.0f, t => { ph += (55f + 30f * t) / SR; lp += (Noise() - lp) * 0.05f; float e = Mathf.Sin(Mathf.PI * t); return (Sin(ph) + lp * 2f + Sin(t * 880f) * 0.15f * Mathf.Exp(-t * 3f)) * e; });
            case "barrier":
                return Make(key, 0.8f, t => { ph += 220f / SR; ph2 += 331f / SR; return (Sin(ph) + Sin(ph2) * 0.7f) * Mathf.Exp(-t * 3f) * (0.7f + 0.3f * Sin(t * 12f)) + Noise() * 0.1f * Mathf.Exp(-t * 10f); });
            case "arise":
                return Make(key, 3.4f, t =>
                {
                    ph += (32f + 60f * Mathf.Exp(-t * 3f)) / SR;
                    float boom = (float)Math.Tanh(Sin(ph) * Mathf.Exp(-t * 1.5f) * 2f);
                    float sw = Mathf.Clamp01((t - 0.3f) / 1.5f) * Mathf.Clamp01((3.4f - t) / 0.8f);
                    float vib = 1f + 0.004f * Mathf.Sin(t * 33f);
                    float chord = (Saw(t * 110f * vib) + Saw(t * 164.8f * vib) * 0.8f + Saw(t * 220f * vib) * 0.6f + Saw(t * 261.6f * vib) * 0.5f);
                    lp += (chord - lp) * 0.05f;
                    lp2 += (Noise() - lp2) * 0.03f;
                    return boom * 1.2f + lp * sw * 0.7f + lp2 * Mathf.Exp(-t * 2f) * 1.5f + Sin(t * 1760f) * 0.05f * sw;
                });
            case "click":
                return Make(key, 0.06f, t => Sin(t * 1300f) * Mathf.Exp(-t * 70f));
            case "hover":
                return Make(key, 0.04f, t => Sin(t * 900f) * Mathf.Exp(-t * 90f) * 0.5f);
            case "music_menu": return Ambient(key, 55f, 0.6f);
            case "music_d1": return Ambient(key, 49f, 1f);
            case "music_d2": return Ambient(key, 43.65f, 0.8f);
            case "music_d3": return Ambient(key, 41.2f, 1.2f);
            case "music_battle": return Battle(key, 110f, 55f, 0.6f);
            case "music_boss": return Battle(key, 140f, 41.2f, 1f);
        }
        Debug.LogWarning("SoundBank: нет звука " + key);
        return null;
    }

    static AudioClip Bell(string key, float[] notes, float step, float dur) =>
        Make(key, dur, t =>
        {
            float s = 0f;
            for (int i = 0; i < notes.Length; i++)
            {
                float tt = t - i * step;
                if (tt < 0f) continue;
                float e = Mathf.Exp(-tt * 2.2f);
                s += (Sin(tt * notes[i]) + Sin(tt * notes[i] * 2f) * 0.4f + Sin(tt * notes[i] * 3.01f) * 0.15f) * e;
            }
            return s + Sin(t * notes[0] * 0.5f) * 0.3f * Mathf.Sin(Mathf.PI * t / dur);
        });

    // Мрачный эмбиент: аккорды-пэды (i–VI–III–VII в миноре), мягкий бас и редкие колокольчики.
    // Все периоды кратны длине лупа (24 с), поэтому шов не слышен. Шума нет — только тональные звуки.
    static readonly int[][] AmbChords = { new[] { 0, 3, 7 }, new[] { -4, 0, 3 }, new[] { 3, 7, 10 }, new[] { -2, 2, 5 } };
    static readonly int[] BellPattern = { 0, 2, 1, 2, 0, 1, 2, 1 };
    static readonly bool[] BellMask = { true, false, true, false, true, true, false, false };

    static float Semi(float f, int s) => f * Mathf.Pow(2f, s / 12f);

    static float Pad(float t, float f) =>
        Sin(t * f) + Sin(t * f * 1.004f) * 0.8f + Sin(t * f * 0.996f) * 0.8f + Sin(t * f * 2f) * 0.18f;

    static float ChordPad(float t, int chord, float f0)
    {
        float s = 0f;
        foreach (int n in AmbChords[chord]) s += Pad(t, Semi(f0, n));
        return s;
    }

    static float BellTone(float tt, float f) => tt < 0f ? 0f :
        (Sin(tt * f) + Sin(tt * f * 2.76f) * 0.25f + Sin(tt * f * 5.4f) * 0.08f) * Mathf.Exp(-tt * 2.8f) * Mathf.Min(1f, tt * 200f);

    static AudioClip Ambient(string key, float root, float intensity)
    {
        const float CH = 6f, LOOP = CH * 4f, STEP = 0.75f, XF = 2f;
        float padF = root * 4f, bassF = root * 2f, bellF = root * 8f;
        return Make(key, LOOP + 0.5f, t =>
        {
            float lt = t % LOOP;
            int c = Mathf.FloorToInt(lt / CH) % 4, cn = (c + 1) % 4;
            float inChord = lt % CH;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((inChord - (CH - XF)) / XF));

            // пэд с медленным «дыханием»
            float breath = 0.8f + 0.2f * Mathf.Sin(t * Mathf.PI * 2f / CH);
            float pad = (ChordPad(t, c, padF) * (1f - w) + ChordPad(t, cn, padF) * w) * breath;

            // бас: корень аккорда + октава (чтобы было слышно на ноутбуке)
            float bc = Semi(bassF, AmbChords[c][0]), bn = Semi(bassF, AmbChords[cn][0]);
            float bass = (Sin(t * bc) + Sin(t * bc * 2f) * 0.35f) * (1f - w) + (Sin(t * bn) + Sin(t * bn * 2f) * 0.35f) * w;

            // колокольчики по нотам текущего аккорда (+хвост предыдущего удара)
            float bell = 0f;
            int step = Mathf.FloorToInt(lt / STEP);
            for (int k = 0; k < 3; k++)
            {
                int s = step - k;
                int ss = ((s % 32) + 32) % 32;
                if (!BellMask[ss % 8]) continue;
                int sc = (ss / 8) % 4; // 8 ударов на аккорд
                float f = Semi(bellF, AmbChords[sc][BellPattern[ss % 8]]);
                bell += BellTone(lt - s * STEP, f); // s<0 — хвосты ударов из конца лупа
            }

            return pad * 0.16f + bass * 0.32f * intensity + bell * 0.12f;
        }, true);
    }

    static AudioClip Battle(string key, float bpm, float root, float intensity)
    {
        float beat = 60f / bpm;
        float bar = beat * 4f;
        float dur = bar * 4f + 0.5f;
        float lp = 0f, ph = 0f;
        int[] bass = { 0, 0, 3, 0, 0, 0, 5, 3, 0, 0, 3, 0, 7, 5, 3, 2 };
        return Make(key, dur, t =>
        {
            float bt = t % beat;
            float kick = Sin((50f * bt + 90f * (1f - Mathf.Exp(-bt * 30f)) / 30f)) * Mathf.Exp(-bt * 9f);
            float half = (t + beat * 0.5f) % beat;
            float hat = Noise() * Mathf.Exp(-half * 60f) * 0.25f * intensity;
            int idx = Mathf.FloorToInt(t / beat) % 16;
            float tom = (idx % 4 == 3) ? Sin(bt * 110f) * Mathf.Exp(-bt * 12f) * 0.5f * intensity : 0f;
            float note = root * Mathf.Pow(2f, bass[idx] / 12f);
            ph += note / SR;
            lp += (Saw(ph) - lp) * 0.04f;
            float drone = Sin(t * root * 0.5f) * 0.4f;
            return kick * 1.1f + hat + tom + lp * 0.8f + drone;
        }, true);
    }
}
