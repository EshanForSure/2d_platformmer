using System;
using System.Collections.Generic;
using UnityEngine;

// Sound for Great Preceptor Radamés. Every action has its own sound id. The defaults are synthesised in code
// (no audio files needed). To use real recordings, add an entry to "overrides", pick the sound and drop a clip on it.
[DisallowMultipleComponent]
public class RadamesAudio : MonoBehaviour
{
    public enum Id
    {
        IntroRumble, Step, Turn,
        SwingHeavy, SwingFast, SlamImpact, GroundPound,
        CrystalWave, CrystalPop, CrystalShards,
        RockCast, RockImpact,
        ChargeWarn, ChargeDash, WallCrash,
        PillarWarn, PillarRise,
        OrbCast, OrbThrow,
        PhaseChange, Hit, Death
    }

    [Serializable]
    public class Override
    {
        public Id sound;
        public AudioClip clip;
        [Range(0f, 2f)] public float volume = 1f;
    }

    [Range(0f, 1f)] public float master = 0.8f;
    public List<Override> overrides = new List<Override>();

    private const int SR = 44100;
    private static readonly System.Random rng = new System.Random(4242);

    private readonly Dictionary<Id, AudioClip> clips = new Dictionary<Id, AudioClip>();
    private readonly Dictionary<Id, float> vols = new Dictionary<Id, float>();
    private readonly Dictionary<Id, Override> over = new Dictionary<Id, Override>();
    private readonly Dictionary<Id, float> lastPlay = new Dictionary<Id, float>();
    private AudioSource[] sources;
    private int rr;

    // ------------------------------------------------------------------ playback
    private void Awake()
    {
        sources = new AudioSource[12];
        for (int i = 0; i < sources.Length; i++)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            sources[i] = s;
        }
        foreach (var o in overrides) if (o != null && o.clip != null) over[o.sound] = o;
        Build();
    }

    public void Play(Id id, float worldX, float vol = 1f, float pitch = 1f)
    {
        if (sources == null) return;
        float now = Time.unscaledTime;
        if (lastPlay.TryGetValue(id, out float lt) && now - lt < 0.06f) return;
        lastPlay[id] = now;

        AudioClip clip; float v;
        if (over.TryGetValue(id, out var o)) { clip = o.clip; v = o.volume; }
        else if (clips.TryGetValue(id, out clip)) v = vols[id];
        else return;

        float pan = 0f;
        var cam = Camera.main;
        if (cam != null) pan = Mathf.Clamp((worldX - cam.transform.position.x) / 12f, -0.8f, 0.8f);

        var src = NextSource();
        src.clip = clip;
        src.panStereo = pan;
        src.pitch = pitch;
        src.volume = Mathf.Clamp01(v * vol * master);
        src.Play();
    }

    private AudioSource NextSource()
    {
        for (int i = 0; i < sources.Length; i++)
            if (!sources[i].isPlaying) return sources[i];
        rr = (rr + 1) % sources.Length;
        return sources[rr];
    }

    // ------------------------------------------------------------------ sound design
    private void Reg(Id id, float[] data, float vol)
    {
        clips[id] = Make(id.ToString(), data);
        vols[id] = vol;
    }

    private void Build()
    {
        float[] d;

        d = Alloc(2.0f); Add(d, Rumble(2.0f, 0.03f, 5f), 1f); Add(d, Thump(130, 40, 1f, 5f), 1.2f, 0.5f); Add(d, Thump(120, 38, 1f, 5f), 1.4f, 1.0f);
        Reg(Id.IntroRumble, d, 0.9f);

        Reg(Id.Step, Thump(95, 48, 0.28f, 22f, 0.5f, 0.2f), 0.55f);
        Reg(Id.Turn, Whoosh(0.4f, 120f, 650f, 0.5f), 0.45f);
        Reg(Id.SwingHeavy, Whoosh(0.6f, 110f, 1300f, 0.6f), 0.8f);
        Reg(Id.SwingFast, Whoosh(0.28f, 300f, 2800f, 0.45f, 1f, 0.25f), 0.7f);

        d = Alloc(1.1f); Add(d, Thump(140, 36, 1.1f, 5.5f, 0.5f, 0.2f), 1f); Add(d, Rumble(1.1f, 0.02f, 5f), 0.5f); Add(d, Shatter(0.3f, 10, 800f, 3000f, 0.3f), 0.3f);
        Reg(Id.SlamImpact, d, 1f);

        d = Alloc(0.8f); Add(d, Thump(120, 38, 0.8f, 6.5f, 0.5f, 0.2f), 1f); Add(d, Rumble(0.8f, 0.025f, 6f), 0.4f);
        Reg(Id.GroundPound, d, 0.9f);

        d = Alloc(1.3f); Add(d, Shatter(1.3f, 60, 2200f, 8500f, 0.35f), 1f); Add(d, Rumble(1.3f, 0.04f, 9f), 0.35f);
        Reg(Id.CrystalWave, d, 0.8f);

        d = Alloc(0.35f); Add(d, Shatter(0.35f, 16, 3000f, 9500f, 0.6f), 1f); Add(d, Thump(260, 120, 0.15f, 30f, 0.3f, 0.3f), 0.5f);
        Reg(Id.CrystalPop, d, 0.6f);

        Reg(Id.CrystalShards, Shatter(0.55f, 28, 2500f, 9000f, 0.5f), 0.7f);

        d = Alloc(1.4f); Add(d, Rumble(1.4f, 0.025f, 5f), 1f); Add(d, Whoosh(1.0f, 80f, 500f, 0.7f), 0.6f);
        Reg(Id.RockCast, d, 0.8f);

        d = Alloc(0.6f); Add(d, Thump(95, 32, 0.6f, 9f, 0.9f, 0.3f), 1f); Add(d, Shatter(0.35f, 14, 500f, 2200f, 0.4f), 0.5f);
        Reg(Id.RockImpact, d, 0.85f);

        Reg(Id.ChargeWarn, Drone(0.6f, 150f, 560f, true), 0.8f);

        d = Alloc(0.8f); Add(d, Whoosh(0.8f, 250f, 2400f, 0.35f, 1f, 0.3f), 1f); Add(d, Thump(110, 45, 0.5f, 8f), 0.8f);
        Reg(Id.ChargeDash, d, 1f);

        d = Alloc(0.9f); Add(d, Thump(100, 32, 0.9f, 6f, 0.8f, 0.25f), 1f); Add(d, Shatter(0.5f, 30, 600f, 3500f, 0.5f), 0.6f); Add(d, Rumble(0.9f, 0.03f, 6f), 0.5f);
        Reg(Id.WallCrash, d, 1f);

        Reg(Id.PillarWarn, PulseTone(0.7f, 620f, 13f), 0.5f);

        d = Alloc(0.9f); Add(d, Rumble(0.9f, 0.03f, 8f), 0.8f); Add(d, Whoosh(0.6f, 200f, 1800f, 0.45f), 0.5f); Add(d, Shatter(0.7f, 34, 2000f, 8000f, 0.4f), 0.7f, 0.1f);
        Reg(Id.PillarRise, d, 0.9f);

        d = Alloc(0.9f); Add(d, Orb(0.9f, 170f), 1f); Add(d, Whoosh(0.8f, 150f, 900f, 0.6f), 0.4f);
        Reg(Id.OrbCast, d, 0.6f);

        d = Alloc(0.6f); Add(d, Whoosh(0.45f, 400f, 1500f, 0.35f), 1f); Add(d, Orb(0.6f, 230f), 0.7f);
        Reg(Id.OrbThrow, d, 0.75f);

        d = Alloc(3.0f); Add(d, Drone(3f, 210f, 55f, false), 0.7f); Add(d, Rumble(3f, 0.03f, 4f), 0.9f);
        Add(d, Thump(120, 34, 1.2f, 4f, 0.5f, 0.2f), 1.2f, 0.4f); Add(d, Shatter(1.5f, 70, 1500f, 8000f, 0.5f), 0.8f, 1.2f);
        Reg(Id.PhaseChange, d, 1f);

        d = Alloc(0.25f); Add(d, Thump(240, 80, 0.22f, 22f, 0.6f, 0.4f), 1f); Add(d, Shatter(0.2f, 6, 3000f, 8000f, 0.7f), 0.6f);
        Reg(Id.Hit, d, 0.8f);

        d = Alloc(3.6f); Add(d, Drone(3.4f, 140f, 30f, false), 0.8f); Add(d, Rumble(3.6f, 0.02f, 3f), 0.8f);
        Add(d, Thump(110, 30, 1.4f, 4f), 1.2f, 1.5f); Add(d, Shatter(2.0f, 80, 1200f, 7500f, 0.5f), 0.8f, 1.5f); Add(d, Thump(150, 45, 0.6f, 7f), 0.8f, 0.1f);
        Reg(Id.Death, d, 1f);
    }

    // ------------------------------------------------------------------ synth primitives
    private static float[] Alloc(float sec) { return new float[Mathf.Max(1, (int)(SR * sec))]; }

    private static float Noise() { return (float)(rng.NextDouble() * 2.0 - 1.0); }

    private static void Add(float[] dst, float[] src, float gain, float delaySec = 0f)
    {
        int off = (int)(delaySec * SR);
        for (int i = 0; i < src.Length && off + i < dst.Length; i++) dst[off + i] += src[i] * gain;
    }

    private static AudioClip Make(string name, float[] d)
    {
        float peak = 0f;
        for (int i = 0; i < d.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
        float g = peak > 0.0001f ? 0.9f / peak : 1f;
        int fade = Mathf.Min(d.Length, (int)(SR * 0.01f));
        for (int i = 0; i < d.Length; i++)
        {
            d[i] *= g;
            int fromEnd = d.Length - 1 - i;
            if (fromEnd < fade) d[i] *= fromEnd / (float)fade;
        }
        var c = AudioClip.Create("Radames_" + name, d.Length, 1, SR, false);
        c.SetData(d, 0);
        return c;
    }

    // Falling sine with a noise click: body of an impact.
    private static float[] Thump(float f0, float f1, float dur, float decay, float noiseAmt = 0.3f, float noiseLp = 0.15f)
    {
        var d = Alloc(dur);
        float ph = 0f, lp = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float f = f1 + (f0 - f1) * Mathf.Exp(-t * 18f);
            ph += 2f * Mathf.PI * f / SR;
            lp += noiseLp * (Noise() - lp);
            d[i] = Mathf.Sin(ph) * Mathf.Exp(-t * decay) + lp * noiseAmt * 3f * Mathf.Exp(-t * decay * 1.8f);
        }
        return d;
    }

    // Band-passed noise whose centre frequency sweeps up and down: a swing or a rush of air.
    private static float[] Whoosh(float dur, float lo, float hi, float peak, float gain = 1f, float q = 0.35f)
    {
        var d = Alloc(dur);
        float low = 0f, band = 0f;
        float k = Mathf.Log(0.5f) / Mathf.Log(Mathf.Clamp(peak, 0.05f, 0.95f));
        for (int i = 0; i < d.Length; i++)
        {
            float u = i / (float)d.Length;
            float bell = Mathf.Sin(Mathf.PI * Mathf.Pow(u, k));
            float env = Mathf.Pow(Mathf.Max(0f, bell), 1.6f);
            float fc = Mathf.Lerp(lo, hi, Mathf.Max(0f, bell));
            float f = 2f * Mathf.Sin(Mathf.PI * fc / SR);
            low += f * band;
            float high = Noise() - low - q * band;
            band += f * high;
            d[i] = band * env * gain * 0.6f;
        }
        return d;
    }

    // Crack of high noise plus many short ringing pings: breaking glass or crystal.
    private static float[] Shatter(float dur, int pings, float fLo, float fHi, float crack)
    {
        var d = Alloc(dur);
        float prev = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float n = Noise();
            d[i] = (n - prev) * crack * Mathf.Exp(-t * 22f);
            prev = n;
        }
        int len = (int)(SR * 0.2f);
        for (int p = 0; p < pings; p++)
        {
            float t0 = (float)rng.NextDouble() * dur * 0.7f;
            float f = Mathf.Lerp(fLo, fHi, (float)rng.NextDouble());
            float dec = 40f + (float)rng.NextDouble() * 70f;
            float a = 0.2f + (float)rng.NextDouble() * 0.8f;
            int s0 = (int)(t0 * SR);
            for (int j = 0; j < len && s0 + j < d.Length; j++)
            {
                float tt = j / (float)SR;
                d[s0 + j] += Mathf.Sin(2f * Mathf.PI * f * tt) * Mathf.Exp(-tt * dec) * a * 0.35f;
            }
        }
        return d;
    }

    // Heavily low-passed noise with a slow tremolo and a swell: distant rumble.
    private static float[] Rumble(float dur, float lpA, float trem)
    {
        var d = Alloc(dur);
        float lp = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR, u = i / (float)d.Length;
            lp += lpA * (Noise() - lp);
            float env = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.7f);
            d[i] = lp * (0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * trem * t)) * env * 6f;
        }
        return d;
    }

    // Gliding growl made of a few harmonics. rise = builds up then cuts (a warning); otherwise swells in and fades (a groan).
    private static float[] Drone(float dur, float f0, float f1, bool rise)
    {
        var d = Alloc(dur);
        float ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR, u = i / (float)d.Length;
            ph += 2f * Mathf.PI * Mathf.Lerp(f0, f1, u) / SR;
            float s = Mathf.Sin(ph) + 0.5f * Mathf.Sin(2f * ph) + 0.3f * Mathf.Sin(3f * ph) + Noise() * 0.08f;
            float trem = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 24f * t);
            float env = rise ? Mathf.Pow(u, 1.5f) * (u < 0.95f ? 1f : (1f - u) / 0.05f)
                             : Mathf.Min(1f, u * 10f) * Mathf.Pow(1f - u, 0.7f);
            d[i] = s * trem * env;
        }
        return d;
    }

    // Pulsing glassy tone: a magical warning.
    private static float[] PulseTone(float dur, float f, float pulseHz)
    {
        var d = Alloc(dur);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR, u = i / (float)d.Length;
            float s = Mathf.Sin(2f * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * f * 1.5f * t);
            float pulse = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * pulseHz * t);
            d[i] = s * pulse * Mathf.Sin(Mathf.PI * u);
        }
        return d;
    }

    // Wobbling, swelling hum: the purple guilt orb.
    private static float[] Orb(float dur, float f)
    {
        var d = Alloc(dur);
        float ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR, u = i / (float)d.Length;
            ph += 2f * Mathf.PI * (f + 40f * Mathf.Sin(2f * Mathf.PI * 9f * t)) / SR;
            float s = Mathf.Sin(ph) + 0.4f * Mathf.Sin(ph * 1.5f) + Noise() * 0.05f;
            float env = u < 0.3f ? u / 0.3f : Mathf.Exp(-(u - 0.3f) * 2.5f);
            d[i] = s * env;
        }
        return d;
    }
}
