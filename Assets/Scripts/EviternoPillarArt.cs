using UnityEngine;

// Pixel-art effects measured from the reference footage of the fight (Blasphemous 2, Eviterno):
//  - the double-bulb "bowling pin" column used by the Five Penances (white core, pink body, red edge)
//    and, recoloured, by the fire pillars after the big bomb;
//  - the pink ground / ceiling orbs of the red lightning;
//  - the regular red-pink zigzag lightning bolt.
// Everything is built once and cached; all sprites use point filtering to stay crisp.
public static class EviternoPillarArt
{
    public const float PillarHeightUnits = 5.3f;
    private const int PH = 132, PW = 40;   // pillar texture size (px)

    // Width / height of the column at 41 samples from base (0) to top (40), measured from the footage.
    private static readonly float[] Profile =
    {
        0.20f, 0.247f, 0.247f, 0.152f, 0.159f, 0.172f, 0.174f, 0.164f, 0.157f, 0.144f,
        0.129f, 0.114f, 0.098f, 0.076f, 0.068f, 0.068f, 0.061f, 0.058f, 0.058f, 0.068f,
        0.081f, 0.086f, 0.104f, 0.121f, 0.134f, 0.152f, 0.172f, 0.189f, 0.197f, 0.212f,
        0.212f, 0.212f, 0.212f, 0.212f, 0.212f, 0.197f, 0.182f, 0.212f, 0.197f, 0.106f, 0.045f
    };

    private static Sprite penance, fire, orbPink, orbFire;
    private static Sprite[] bolts;

    private static float Prof(float v)
    {
        float f = Mathf.Clamp01(v) * (Profile.Length - 1);
        int i = Mathf.Min(Profile.Length - 2, Mathf.FloorToInt(f));
        return Mathf.Lerp(Profile[i], Profile[i + 1], f - i);
    }

    private static Sprite Make(Color32[] px, int w, int h, Vector2 pivot, float ppu)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, ppu);
    }

    private static Color32 C(int r, int g, int b) { return new Color32((byte)r, (byte)g, (byte)b, 255); }

    public static Sprite Pillar(bool isFire)
    {
        if (isFire ? fire != null : penance != null) return isFire ? fire : penance;
        // outline, edge, body, light, core
        Color32[] pal = isFire
            ? new[] { C(168, 48, 10), C(236, 104, 20), C(255, 172, 52), C(255, 226, 142), C(255, 250, 226) }
            : new[] { C(212, 54, 64), C(240, 98, 100), C(249, 164, 163), C(252, 229, 228), C(255, 245, 245) };
        var px = new Color32[PW * PH];
        for (int y = 0; y < PH; y++)
        {
            float v = y / (float)(PH - 1);
            float hw = Prof(v) * PH * 0.5f;
            for (int x = 0; x < PW; x++)
            {
                float e = hw - Mathf.Abs(x + 0.5f - PW * 0.5f);
                if (e <= 0f) continue;
                int b = e < 1.2f ? 0 : e < 2.4f ? 1 : e < 3.6f ? 2 : e < 5.4f ? 3 : 4;
                px[y * PW + x] = pal[b];
            }
        }
        var s = Make(px, PW, PH, new Vector2(0.5f, 0f), PH / PillarHeightUnits);
        if (isFire) fire = s; else penance = s;
        return s;
    }

    public static Sprite Orb(bool isFire)
    {
        if (isFire ? orbFire != null : orbPink != null) return isFire ? orbFire : orbPink;
        Color32[] pal = isFire
            ? new[] { C(200, 70, 10), C(255, 140, 30), C(255, 214, 110), C(255, 250, 230) }
            : new[] { C(214, 56, 66), C(248, 130, 134), C(252, 190, 192), C(255, 245, 245) };
        int n = 28;
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - n * 0.5f) * (x + 0.5f - n * 0.5f) + (y + 0.5f - n * 0.5f) * (y + 0.5f - n * 0.5f)) / (n * 0.5f);
                if (d > 1f) continue;
                px[y * n + x] = pal[d > 0.86f ? 0 : d > 0.62f ? 1 : d > 0.3f ? 2 : 3];
            }
        var s = Make(px, n, n, new Vector2(0.5f, 0.5f), 32f);
        if (isFire) orbFire = s; else orbPink = s;
        return s;
    }

    private static void Disc(Color32[] px, int w, int h, float cx, float cy, float r, Color32 c)
    {
        for (int y = Mathf.Max(0, (int)(cy - r - 1)); y <= Mathf.Min(h - 1, (int)(cy + r + 1)); y++)
            for (int x = Mathf.Max(0, (int)(cx - r - 1)); x <= Mathf.Min(w - 1, (int)(cx + r + 1)); x++)
                if ((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy) <= r * r) px[y * w + x] = c;
    }

    private static void Line(Color32[] px, int w, int h, Vector2 a, Vector2 b, float th, Color32 c)
    {
        int n = Mathf.Max(2, (int)(Vector2.Distance(a, b) * 1.5f));
        for (int i = 0; i <= n; i++) { var p = Vector2.Lerp(a, b, i / (float)n); Disc(px, w, h, p.x, p.y, th * 0.5f, c); }
    }

    // Three flicker variants of the thin zigzag bolt, 18.75 units tall, pivot at the base.
    public static Sprite[] Bolts()
    {
        if (bolts != null) return bolts;
        bolts = new Sprite[3];
        int w = 40, h = 600;
        for (int v = 0; v < 3; v++)
        {
            var px = new Color32[w * h];
            var rnd = new System.Random(11 + v * 7);
            var pts = new System.Collections.Generic.List<Vector2> { new Vector2(w * 0.5f, 0f) };
            int i = 0;
            for (float y = 34f; y < h - 10f; y += 34f, i++)
                pts.Add(new Vector2(w * 0.5f + ((i % 2 == 0) ? -1f : 1f) * (5f + (float)rnd.NextDouble() * 3f), y));
            pts.Add(new Vector2(w * 0.5f, h - 1f));
            for (int k = 0; k < pts.Count - 1; k++) Line(px, w, h, pts[k], pts[k + 1], 3f, C(255, 124, 130));
            for (int k = 0; k < pts.Count - 1; k++) Line(px, w, h, pts[k], pts[k + 1], 1.2f, C(255, 226, 228));
            // short side twigs
            for (int k = 2; k < pts.Count - 2; k += 3)
            {
                var p = pts[k];
                float dir = (k + v) % 2 == 0 ? 1f : -1f;
                Line(px, w, h, p, p + new Vector2(dir * 5f, -9f), 1.6f, C(255, 124, 130));
            }
            bolts[v] = Make(px, w, h, new Vector2(0.5f, 0f), 32f);
        }
        return bolts;
    }
}
