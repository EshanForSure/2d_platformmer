using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Impact, telegraph, dust, spark and screen effects for Eviterno's attacks.
// Every visible effect is a sprite sheet from Blasphemous itself (baked by EviternoSlicer into
// Assets/Bosses/Eviterno/Baked): lightning, rocks, dust, ground sparks, blood, slashes, shockwave.
// Only the soft glow and the screen flash are drawn in code.

public class EviternoFxPart : MonoBehaviour
{
    public Vector2 vel;
    public float gravity;
    public float drag;
    public float life = 0.5f;
    public float spin;
    public Vector3 scale0 = Vector3.one, scale1 = Vector3.one;
    public Color c0 = Color.white, c1 = new Color(1f, 1f, 1f, 0f);
    public bool pulse;
    public float fade;
    public Sprite[] frames;
    public float fps = 20f;
    public int fixedFrame = -1;

    private SpriteRenderer sr;
    private float t;

    public static EviternoFxPart Make(Sprite s, Vector3 pos, int order)
    {
        var go = new GameObject("EviternoFxPart");
        go.transform.position = pos;
        var p = go.AddComponent<EviternoFxPart>();
        p.sr = go.AddComponent<SpriteRenderer>();
        p.sr.sprite = s;
        p.sr.sortingOrder = order;
        p.sr.color = new Color(1f, 1f, 1f, 0f);
        return p;
    }

    private void Start() { Apply(0f); }

    private void Update()
    {
        float dt = Time.deltaTime;
        t += dt;
        if (t >= life) { Destroy(gameObject); return; }
        vel.y -= gravity * dt;
        if (drag > 0f) vel *= Mathf.Max(0f, 1f - drag * dt);
        transform.position += (Vector3)(vel * dt);
        if (spin != 0f) transform.Rotate(0f, 0f, spin * dt);
        Apply(t / life);
    }

    private void Apply(float u)
    {
        if (sr == null) return;
        if (frames != null && frames.Length > 0)
        {
            int f = fixedFrame >= 0 ? Mathf.Min(fixedFrame, frames.Length - 1) : Mathf.Min(frames.Length - 1, Mathf.FloorToInt(t * fps));
            sr.sprite = frames[f];
        }
        var c = Color.Lerp(c0, c1, u);
        if (fade > 0f && u > 1f - fade) c.a *= Mathf.Clamp01((1f - u) / fade);
        if (pulse) c.a *= 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 16f));
        sr.color = c;
        transform.localScale = Vector3.Lerp(scale0, scale1, u);
    }
}

public class EviternoFxRunner : MonoBehaviour
{
    private float savedScale = 1f;
    private bool stopping;

    public void HitStop(float seconds)
    {
        if (stopping || Time.timeScale < 0.5f) return;
        StartCoroutine(HitStopRoutine(seconds));
    }

    private IEnumerator HitStopRoutine(float seconds)
    {
        stopping = true;
        savedScale = Time.timeScale;
        Time.timeScale = 0.06f;
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        Time.timeScale = savedScale;
        stopping = false;
    }

    public void Flash(Color color, float peak, float duration)
    {
        StartCoroutine(FlashRoutine(color, peak, duration));
    }

    private IEnumerator FlashRoutine(Color color, float peak, float duration)
    {
        var cam = Camera.main;
        var go = new GameObject("EviternoScreenFlash");
        if (cam != null) go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, 5f);
        go.transform.localScale = new Vector3(80f, 50f, 1f);
        var r = go.AddComponent<SpriteRenderer>();
        r.sprite = EviternoFx.White();
        r.sortingOrder = 60;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float u = t / duration;
            float a = u < 0.12f ? u / 0.12f : 1f - (u - 0.12f) / 0.88f;
            r.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(a) * peak);
            yield return null;
        }
        Destroy(go);
    }

    private void OnDestroy()
    {
        if (stopping) Time.timeScale = savedScale;
    }
}

public static class EviternoFx
{
    // Set to false if the baked slash sheets turn out to face left.
    public static bool SlashSpritesFaceRight = true;

    private static Sprite soft, streak, white;
    private static EviternoFxRunner runner;
    private static Dictionary<string, Sprite[]> lib;
    private static Sprite[] boltFrames, pillarFrames;

    private static EviternoFxRunner Runner
    {
        get
        {
            if (runner == null)
            {
                var go = new GameObject("EviternoFxRunner");
                runner = go.AddComponent<EviternoFxRunner>();
            }
            return runner;
        }
    }

    // ---------------------------------------------------------------- library of the game's own sheets
    public static void SetLibrary(Dictionary<string, Sprite[]> l) { lib = l; boltFrames = null; pillarFrames = null; }

    public static Sprite[] Clip(string name)
    {
        if (lib != null && lib.TryGetValue(name, out var f) && f != null && f.Length > 0 && f[0] != null) return f;
        return null;
    }

    public static Sprite Single(string name)
    {
        var f = Clip(name);
        return f != null ? f[0] : null;
    }

    private static Sprite[] Pick(Sprite[] all, int[] idx)
    {
        if (all == null) return null;
        var l = new List<Sprite>();
        foreach (int i in idx) if (i < all.Length && all[i] != null) l.Add(all[i]);
        return l.Count > 0 ? l.ToArray() : all;
    }

    // The tall strike frames of the game's lightning sheet (red).
    public static Sprite[] BoltFrames()
    {
        if (boltFrames == null) boltFrames = Pick(Clip("fxBolt"), new[] { 54, 56, 57, 58, 59, 60, 61, 62 });
        return boltFrames;
    }

    // The same strike recoloured white: the Five Penances columns.
    public static Sprite[] PillarFrames()
    {
        if (pillarFrames == null) pillarFrames = Pick(Clip("fxPillar"), new[] { 54, 56, 57, 58, 59, 60, 61, 62 });
        return pillarFrames;
    }

    public static EviternoFxPart Play(string clip, Vector3 pos, float fps, float scale, Color tint, bool flip = false, int order = 14,
        float rotZ = 0f, Vector2 vel = default(Vector2), float gravity = 0f, float spin = 0f, float fade = 0.3f, float life = -1f)
    {
        var fr = Clip(clip);
        if (fr == null) return null;
        var p = EviternoFxPart.Make(fr[0], pos, order);
        p.frames = fr;
        p.fps = Mathf.Max(1f, fps);
        p.life = life > 0f ? life : fr.Length / p.fps;
        p.c0 = tint;
        p.c1 = tint;
        p.fade = fade;
        p.scale0 = p.scale1 = new Vector3(flip ? -scale : scale, scale, 1f);
        p.vel = vel;
        p.gravity = gravity;
        p.spin = spin;
        p.transform.rotation = Quaternion.Euler(0f, 0f, rotZ);
        return p;
    }

    // Eviterno's own ground-impact ring (sword ATK03 attack VFX); falls back to the generic shockwave.
    public static string RingClip() { return Clip("fxShock") != null ? "fxShock" : "sAtk3Vfx1"; }
    private static float Width(Sprite[] fr) { return fr != null && fr.Length > 0 && fr[0] != null ? Mathf.Max(0.1f, fr[fr.Length / 2].bounds.size.x) : 2.56f; }

    // ---------------------------------------------------------------- generated helpers (glow, line, screen flash)
    private static Sprite Build(int w, int h, Func<int, int, Color> f, Vector2 pivot, float ppu)
    {
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) px[y * w + x] = f(x, y);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, ppu);
    }

    public static Sprite White()
    {
        if (white == null) white = Build(2, 2, (x, y) => Color.white, new Vector2(0.5f, 0.5f), 2f);
        return white;
    }

    private static Sprite Soft()
    {
        if (soft == null)
            soft = Build(64, 64, (x, y) =>
            {
                float d = Mathf.Sqrt((x + 0.5f - 32f) * (x + 0.5f - 32f) + (y + 0.5f - 32f) * (y + 0.5f - 32f)) / 32f;
                float a = Mathf.Clamp01(1f - d);
                return new Color(1f, 1f, 1f, a * a);
            }, new Vector2(0.5f, 0.5f), 32f);
        return soft;
    }

    // Horizontal streak that starts at its left edge and fades out toward the right.
    private static Sprite Streak()
    {
        if (streak == null)
            streak = Build(128, 16, (x, y) =>
            {
                float v = 1f - Mathf.Abs((y + 0.5f - 8f) / 8f);
                float h = Mathf.Clamp01((x + 1f) / 6f) * Mathf.Clamp01(1f - (x / 128f - 0.7f) / 0.3f);
                return new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(v), 1.4f) * h);
            }, new Vector2(0f, 0.5f), 16f);
        return streak;
    }

    private static float R(float a, float b) { return UnityEngine.Random.Range(a, b); }

    // ---------------------------------------------------------------- particles (all game sheets)
    public static void Dust(Vector3 pos, int n, Color c, float spread, float up)
    {
        int k = Mathf.Clamp(n / 3, 2, 5);
        var tint = new Color(Mathf.Lerp(1f, c.r, 0.4f), Mathf.Lerp(1f, c.g, 0.4f), Mathf.Lerp(1f, c.b, 0.4f), Mathf.Clamp01(c.a + 0.1f));
        for (int i = 0; i < k; i++)
        {
            string clip = R(0f, 1f) < 0.5f ? "fxDustBig" : "fxDustSmall";
            Play(clip, pos + new Vector3(R(-spread, spread) * 0.5f, R(0.1f, 0.4f), 0f), 16f,
                R(0.8f, 1.3f) * Mathf.Clamp(spread / 1.6f, 0.7f, 1.6f), tint, R(0f, 1f) < 0.5f, 14, 0f,
                new Vector2(R(-1f, 1f) * spread * 0.8f, R(0.2f, 1f) * up * 0.4f), 0f, 0f, 0.35f);
        }
    }

    public static void Sparks(Vector3 pos, float dir, int n, Color c, float speed)
    {
        var tint = new Color(c.r, c.g, c.b, 1f);
        int k = Mathf.Clamp(n / 4, 1, 3);
        for (int i = 0; i < k; i++)
        {
            float s = R(0.9f, 1.4f);
            if (dir == 0f)
            {
                Play("fxSparks", pos, 26f, s, tint, false, 15, R(-20f, 20f));
                Play("fxSparks", pos, 26f, s, tint, true, 15, R(-20f, 20f));
            }
            else
                Play("fxSparks", pos, 26f, s, tint, dir > 0f, 15, R(-15f, 25f));
        }
    }

    public static void Embers(Vector3 pos, int n, float size)
    {
        int k = Mathf.Clamp(n / 4, 1, 3);
        for (int i = 0; i < k; i++)
            Play("fxSparks", pos + new Vector3(R(-1f, 1f) * size, 0f, 0f), 20f, R(0.6f, 0.9f), new Color(1f, 0.6f, 0.25f, 1f),
                R(0f, 1f) < 0.5f, 15, R(60f, 120f), new Vector2(R(-0.5f, 0.5f), R(2f, 4f) * size), 0f, 0f, 0.4f);
    }

    public static void Blood(Vector3 pos, float dir, int n)
    {
        int k = Mathf.Clamp(n / 4 + 1, 1, 4);
        var tint = new Color(0.62f, 0.03f, 0.07f, 1f);
        for (int i = 0; i < k; i++)
            Play("fxBlood", pos + new Vector3(R(-0.3f, 0.3f), R(-0.2f, 0.4f), 0f), 26f, R(0.8f, 1.2f), tint,
                (dir == 0f ? R(0f, 1f) < 0.5f : dir < 0f), 15, R(-25f, 25f), new Vector2((dir == 0f ? R(-1f, 1f) : dir) * R(0.5f, 2f), R(0f, 1.5f)), 6f, 0f, 0.3f);
    }

    // Rock chunks (Radames' rocks) thrown up by slams, waves and pillars.
    public static void Rocks(Vector3 pos, int n, float power)
    {
        var fr = Clip("fxRocks");
        if (fr == null) return;
        int usable = Mathf.Min(7, fr.Length);
        for (int i = 0; i < n; i++)
        {
            var p = EviternoFxPart.Make(fr[UnityEngine.Random.Range(0, usable)], pos + new Vector3(R(-0.6f, 0.6f), 0f, 0f), 14);
            p.frames = fr;
            p.fixedFrame = UnityEngine.Random.Range(0, usable);
            p.vel = new Vector2(R(-1f, 1f) * power * 0.6f, R(0.6f, 1f) * power);
            p.gravity = 28f;
            p.spin = R(-540f, 540f);
            p.life = R(0.7f, 1.1f);
            float s = R(0.1f, 0.2f);
            p.scale0 = p.scale1 = new Vector3(s, s, 1f);
            p.c0 = Color.white;
            p.c1 = Color.white;
            p.fade = 0.3f;
        }
    }

    // Sparks sucked in toward a point: the wind-up before a cast.
    public static void Converge(Vector3 pos, Color c, int n, float radius, float life)
    {
        life = Mathf.Max(0.1f, life);
        var tint = new Color(c.r, c.g, c.b, 1f);
        int k = Mathf.Clamp(n / 2, 3, 8);
        for (int i = 0; i < k; i++)
        {
            float a = R(0f, 360f) * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Play("fxSparks", pos + (Vector3)(dir * radius * R(0.7f, 1f)), 12f / life, R(0.5f, 0.8f), tint, false, 15,
                a * Mathf.Rad2Deg, -dir * radius / life, 0f, 0f, 0.3f, life);
        }
    }

    // Red slash rising out of the floor.
    public static void Claw(Vector3 pos, bool faceRight, Color c, float scale, float life)
    {
        string clip = Clip("sAtk3Ant") != null ? "sAtk3Ant" : "fxSlashRed";
        var fr = Clip(clip);
        if (fr == null) return;
        life = Mathf.Max(0.12f, life);
        Play(clip, pos + new Vector3(0f, 1.2f * scale, 0f), fr.Length / life, scale * 0.7f, Color.white, !faceRight, 14,
            faceRight ? 80f : -80f, new Vector2(0f, 1.5f), 0f, 0f, 0.3f, life);
    }

    // Speed lines trailing behind a dash or lunge.
    public static void Streaks(Vector3 pos, float dir, int n, Color c)
    {
        int k = Mathf.Clamp(n / 3, 2, 4);
        for (int i = 0; i < k; i++)
            Play(Clip("sTrail") != null ? "sTrail" : "fxStreak", pos + new Vector3(-dir * R(0f, 0.8f), R(-0.9f, 0.9f), 0f), 30f, R(0.7f, 1.0f),
                new Color(c.r, c.g, c.b, 1f), dir < 0f, 12, 0f, new Vector2(-dir * R(3f, 7f), 0f), 0f, 0f, 0.4f);
    }

    // ---------------------------------------------------------------- shapes
    public static void Flash(Vector3 pos, Color c, float scale, float life, int order = 15)
    {
        var fr = Clip("bombSmall");
        if (fr != null)
        {
            float w = Width(fr);
            var b = EviternoFxPart.Make(fr[0], pos, order);
            b.frames = fr;
            b.fps = fr.Length / Mathf.Max(0.1f, life);
            b.life = life;
            b.scale0 = new Vector3(scale * 0.4f / w, scale * 0.4f / w, 1f);
            b.scale1 = new Vector3(scale * 0.9f / w, scale * 0.9f / w, 1f);
            b.c0 = new Color(Mathf.Lerp(c.r, 1f, 0.35f), Mathf.Lerp(c.g, 1f, 0.35f), Mathf.Lerp(c.b, 1f, 0.35f), 0.95f);
            b.c1 = new Color(c.r, c.g, c.b, 0f);
            return;
        }
        var p = EviternoFxPart.Make(Soft(), pos, order);
        p.life = life;
        p.scale0 = new Vector3(scale * 0.5f, scale * 0.5f, 1f);
        p.scale1 = new Vector3(scale * 1.3f, scale * 1.3f, 1f);
        p.c0 = c;
        p.c1 = new Color(c.r, c.g, c.b, 0f);
    }

    // Flat expanding shockwave on the floor (the game's own shockwave sheet).
    public static void Shock(Vector3 pos, Color c, float s0, float s1, float life)
    {
        string clip = RingClip();
        var fr = Clip(clip);
        if (fr == null) return;
        life = Mathf.Max(0.1f, life);
        float w = Width(fr);
        var p = Play(clip, pos, fr.Length / life, 1f, new Color(c.r, c.g, c.b, Mathf.Max(0.85f, c.a)), false, 13, 0f, default(Vector2), 0f, 0f, 0.35f, life);
        if (p == null) return;
        p.scale0 = new Vector3(s0 / w, s0 / w, 1f);
        p.scale1 = new Vector3(s1 / w, s1 / w, 1f);
    }

    public static void Slash(Vector3 pos, bool faceRight, Color c, float scale, float life, float rotZ)
    {
        string clip = c.r > c.b + 0.2f ? "fxSlashRed" : "fxSlashCyan";
        var fr = Clip(clip);
        if (fr == null) return;
        life = Mathf.Max(0.12f, life);
        float sx = faceRight ? 1f : -1f;
        Play(clip, pos + new Vector3(sx * 0.4f, 0f, 0f), fr.Length / life, scale * 0.75f, new Color(1f, 1f, 1f, Mathf.Clamp01(c.a + 0.1f)),
            faceRight != SlashSpritesFaceRight, 14, faceRight ? rotZ * 0.6f : -rotZ * 0.6f, new Vector2(sx * 2.5f, 0f), 0f, 0f, 0.3f, life);
    }

    public static void HitSpark(Vector3 pos, float dir)
    {
        Play("fxHit", pos, 26f, 1.3f, Color.white, dir < 0f, 16);
        Sparks(pos, dir, 8, new Color(1f, 0.4f, 0.35f, 1f), 8f);
        Blood(pos, dir, 5);
    }

    // The red crystal burst at the base of a lightning strike (Radames' crystal pillar, recoloured).
    public static void Crystal(float x, float groundY)
    {
        if (Clip("sSprintVfx") != null)
        {
            Play("fxCrystal", new Vector3(x, groundY, 0f), 20f, 1.5f, Color.white, false, 15);
            Play("sSprintVfx", new Vector3(x - 0.6f, groundY, 0f), 16f, 1.1f, Color.white, false, 14);
            Play("sSprintVfx", new Vector3(x, groundY, 0f), 16f, 1.1f, Color.white, true, 15);
            return;
        }
        Play("fxCrystal", new Vector3(x, groundY, 0f), 20f, 1.5f, Color.white, false, 15);
    }

    // ---------------------------------------------------------------- telegraphs
    // Pulsing shockwave ring where a lobbed bomb is going to land.
    public static void Marker(Vector3 pos, float life, float size)
    {
        var fr = Clip(RingClip());
        if (fr == null) return;
        float w = Width(fr);
        var p = EviternoFxPart.Make(fr[Mathf.Min(1, fr.Length - 1)], pos, 12);
        p.life = Mathf.Max(0.2f, life);
        p.pulse = true;
        p.scale0 = new Vector3(size * 1.4f / w, size * 1.4f / w, 1f);
        p.scale1 = new Vector3(size / w, size / w, 1f);
        p.c0 = new Color(1f, 0.3f, 0.25f, 0.3f);
        p.c1 = new Color(1f, 0.35f, 0.25f, 0.95f);
    }

    // Thin red column that grows brighter until the bolt lands.
    public static void TelegraphColumn(float x, float y0, float y1, float life)
    {
        float h = y1 - y0;
        var energy = Clip("redEnergy");
        if (energy != null)
        {
            var e = EviternoFxPart.Make(energy[0], new Vector3(x, y0, 0f), 12);
            e.frames = energy;
            e.fps = energy.Length / Mathf.Max(0.1f, life);
            e.life = life;
            e.scale0 = new Vector3(1.2f, 1.2f, 1f);
            e.scale1 = new Vector3(1.6f, 2.4f, 1f);
            e.c0 = new Color(1f, 1f, 1f, 0.35f);
            e.c1 = Color.white;
            DrawThinColumn(x, y0, y1, life);
            return;
        }
        var core = EviternoFxPart.Make(White(), new Vector3(x, y0 + h * 0.5f, 0f), 12);
        core.life = life;
        core.scale0 = new Vector3(0.04f, h, 1f);
        core.scale1 = new Vector3(0.16f, h, 1f);
        core.c0 = new Color(1f, 0.3f, 0.35f, 0.05f);
        core.c1 = new Color(1f, 0.55f, 0.6f, 0.9f);
        var glow = EviternoFxPart.Make(Soft(), new Vector3(x, y0 + h * 0.5f, 0f), 11);
        glow.life = life;
        glow.scale0 = new Vector3(0.3f, h * 0.5f, 1f);
        glow.scale1 = new Vector3(1.1f, h * 0.5f, 1f);
        glow.c0 = new Color(1f, 0.1f, 0.2f, 0.03f);
        glow.c1 = new Color(1f, 0.15f, 0.25f, 0.4f);
    }

    private static void DrawThinColumn(float x, float y0, float y1, float life)
    {
        float h = y1 - y0;
        var core = EviternoFxPart.Make(White(), new Vector3(x, y0 + h * 0.5f, 0f), 12);
        core.life = life;
        core.scale0 = new Vector3(0.04f, h, 1f);
        core.scale1 = new Vector3(0.14f, h, 1f);
        core.c0 = new Color(1f, 0.3f, 0.35f, 0.05f);
        core.c1 = new Color(1f, 0.55f, 0.6f, 0.9f);
    }

    // Streak along the floor showing where a dash will go.
    public static void TelegraphLine(Vector3 pos, float dir, float length, float life)
    {
        var cr = Clip("sSprintVfx");
        if (cr != null)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(length / 2.5f), 1, 5);
            for (int i = 0; i < n; i++)
            {
                var c2 = EviternoFxPart.Make(cr[0], pos + new Vector3(dir * (i + 0.5f) * length / n, 0f, 0f), 12);
                c2.frames = cr;
                c2.fps = cr.Length / Mathf.Max(0.1f, life);
                c2.life = life;
                c2.scale0 = c2.scale1 = new Vector3(dir < 0f ? -1f : 1f, 1f, 1f);
                c2.c0 = new Color(1f, 1f, 1f, 0.2f);
                c2.c1 = Color.white;
            }
            return;
        }
        var p = EviternoFxPart.Make(Streak(), pos, 12);
        p.life = life;
        p.scale0 = new Vector3(dir * length / 8f * 0.3f, 0.5f, 1f);
        p.scale1 = new Vector3(dir * length / 8f, 0.9f, 1f);
        p.c0 = new Color(1f, 0.55f, 0.25f, 0.05f);
        p.c1 = new Color(1f, 0.8f, 0.4f, 0.85f);
    }

    // ---------------------------------------------------------------- screen
    public static void ScreenFlash(Color c, float peak, float duration) { Runner.Flash(c, peak, duration); }
    public static void HitStop(float seconds) { Runner.HitStop(seconds); }
}
