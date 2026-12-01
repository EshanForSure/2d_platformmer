#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the Great Preceptor Radamés arena (dark cave, bone mound, pillars with gates, light shafts) in the open scene,
// clears the old level, and places the Penitent and the boss. All art is generated procedurally.
public static class RadamesArenaBuilder
{
    const string Dir = "Assets/Bosses/Radames/Arena";
    const float GroundY = -2.25f;
    static System.Random rng;

    // ------------------------------------------------------------------ noise helpers
    static float Fbm(float x, float y, int oct = 4)
    {
        float v = 0f, a = 0.5f, f = 1f;
        for (int i = 0; i < oct; i++) { v += a * Mathf.PerlinNoise(x * f + 31.7f * i, y * f + 17.3f * i); a *= 0.5f; f *= 2f; }
        return v;
    }
    static float R() { return (float)rng.NextDouble(); }
    static float Hash(int x, int y)
    {
        unchecked { int h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
    }

    // ------------------------------------------------------------------ sprite saving
    static Sprite Save(Color[] px, int w, int h, string name, float ppu, Vector2 pivot)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        Directory.CreateDirectory(Dir);
        string path = Dir + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        imp.filterMode = FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        var s = new TextureImporterSettings();
        imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom;
        s.spritePivot = pivot;
        imp.SetTextureSettings(s);
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static Color[] Blank(int w, int h, Color c)
    {
        var a = new Color[w * h];
        for (int i = 0; i < a.Length; i++) a[i] = c;
        return a;
    }

    static void Disc(Color[] b, int w, int h, float cx, float cy, float r, Color c)
    {
        int x0 = Mathf.Max(0, (int)(cx - r - 1)), x1 = Mathf.Min(w - 1, (int)(cx + r + 1));
        int y0 = Mathf.Max(0, (int)(cy - r - 1)), y1 = Mathf.Min(h - 1, (int)(cy + r + 1));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                float a = Mathf.Clamp01(r - d + 0.5f) * c.a;
                if (a <= 0f) continue;
                var o = b[y * w + x];
                b[y * w + x] = new Color(Mathf.Lerp(o.r, c.r, a), Mathf.Lerp(o.g, c.g, a), Mathf.Lerp(o.b, c.b, a), Mathf.Max(o.a, a));
            }
    }

    static void Line(Color[] b, int w, int h, float x0, float y0, float x1, float y1, float th, Color c)
    {
        float len = Vector2.Distance(new Vector2(x0, y0), new Vector2(x1, y1));
        int n = Mathf.Max(1, (int)(len * 1.5f));
        for (int i = 0; i <= n; i++) { float t = i / (float)n; Disc(b, w, h, Mathf.Lerp(x0, x1, t), Mathf.Lerp(y0, y1, t), th * 0.5f, c); }
    }

    static void Ring(Color[] b, int w, int h, float cx, float cy, float r, float th, Color c, float a0 = 0f, float a1 = 360f)
    {
        int n = Mathf.Max(12, (int)(r * 6.28f * 1.5f * (a1 - a0) / 360f));
        for (int i = 0; i <= n; i++)
        {
            float a = Mathf.Lerp(a0, a1, i / (float)n) * Mathf.Deg2Rad;
            Disc(b, w, h, cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r, th * 0.5f, c);
        }
    }

    // ------------------------------------------------------------------ art generators
    static Sprite MakeBackdrop()
    {
        int w = 512, h = 288;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y / (float)(h - 1), u = x / (float)(w - 1);
                float g = v < 0.55f ? Mathf.Lerp(0.028f, 0.048f, v / 0.55f) : Mathf.Lerp(0.048f, 0.008f, (v - 0.55f) / 0.45f);
                float dx = (u - 0.5f) * 2f, dy = (v - 0.4f) * 2f;
                g += 0.02f * Mathf.Exp(-(dx * dx * 1.6f + dy * dy * 3f));       // faint glow behind the mound
                g *= 1f - 0.55f * Mathf.Pow(Mathf.Abs(dx), 2.2f);                  // darker toward the cave walls
                g += (Fbm(x * 0.02f, y * 0.03f, 4) - 0.5f) * 0.03f;               // rock mottling
                g += (Fbm(x * 0.06f + 40f, y * 0.004f, 3) - 0.5f) * 0.018f;       // vertical streaks
                g = Mathf.Max(0.006f, g);
                px[y * w + x] = new Color(g * 0.95f, g * 0.98f, g * 1.18f, 1f);
            }
        return Save(px, w, h, "arena_backdrop", 12.8f, new Vector2(0.5f, 0.5f));
    }

    static float MoundProfile(float u)
    {
        float a = Mathf.Abs(u);
        float h = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Pow(a, 1.05f)), 1.25f);
        return h * (0.93f + 0.07f * Mathf.Sin(u * 11f));
    }

    static Sprite MakeMound(out int W, out int H)
    {
        W = 576; H = 260;
        int w = W, h = H;
        var px = new Color[w * h];
        var top = new float[w];
        for (int x = 0; x < w; x++)
        {
            float u = x / (float)(w - 1) * 2f - 1f;
            float prof = MoundProfile(u);
            top[x] = prof * (h - 14) + (Fbm(x * 0.035f, 3.3f, 3) - 0.5f) * 7f * (0.25f + prof);
            if (prof < 0.02f) top[x] = 0;
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float t = top[x];
                float cover = Mathf.Clamp01(t - y + 0.5f);
                if (cover <= 0f) { px[y * w + x] = new Color(0, 0, 0, 0); continue; }
                int xl = Mathf.Max(0, x - 4), xr = Mathf.Min(w - 1, x + 4);
                float slope = (top[xr] - top[xl]) / 8f;
                float n = Fbm(x * 0.022f, y * 0.04f, 4);
                float strata = 0.5f + 0.5f * Mathf.Sin(y * 0.42f + Fbm(x * 0.01f, y * 0.02f, 3) * 7f);
                float light = Mathf.Clamp01(0.5f - slope * 0.35f);
                float hf = y / (float)h;
                float v = Mathf.Lerp(0.06f, 0.27f, 0.15f + 0.55f * n + 0.35f * light) * (0.84f + 0.16f * strata);
                v *= Mathf.Lerp(0.78f, 1.12f, hf);
                float depth = t - y;
                if (depth < 3f) v *= 1.5f - depth * 0.1f;
                float cell = Hash(x / 5, y / 4);
                v *= 0.93f + 0.14f * cell;
                var c = new Color(v * 1.05f, v * 0.98f, v * 0.98f, cover);
                // bones and skull fragments
                float sp = Hash(x * 7 + 3, y * 13 + 5);
                if (sp > 0.9955f) c = new Color(0.34f, 0.31f, 0.26f, cover);
                else if (sp > 0.9925f) c = Color.Lerp(c, new Color(0.40f, 0.36f, 0.31f, cover), 0.7f);
                if (y < 10) c = Color.Lerp(c, new Color(0.03f, 0.03f, 0.04f, cover), (10 - y) / 10f * 0.8f);
                px[y * w + x] = c;
            }
        // a few big bone shapes
        for (int i = 0; i < 12; i++)
        {
            float bx = 40 + R() * (w - 80);
            int ix = Mathf.Clamp((int)bx, 0, w - 1);
            float by = R() * (top[ix] - 14);
            if (by < 6) continue;
            float ang = (R() - 0.5f) * 1.2f, len = 6 + R() * 12;
            Line(px, w, h, bx, by, bx + Mathf.Cos(ang) * len, by + Mathf.Sin(ang) * len, 2f, new Color(0.30f, 0.27f, 0.22f, 0.8f));
            
        }
        return Save(px, w, h, "arena_mound", 32f, new Vector2(0.5f, 0f));
    }

    static float[] MoundTopCache;

    static Sprite MakeGround()
    {
        int w = 1024, h = 128, surf = 108;
        var px = new Color[w * h];
        int cs = 26;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ytop = surf + (Fbm(x * 0.02f, 8.1f, 3) - 0.5f) * 10f;
                float cover = Mathf.Clamp01(ytop - y + 0.5f);
                if (cover <= 0f) { px[y * w + x] = new Color(0, 0, 0, 0); continue; }
                // worley cells for cobbles
                int cx = x / cs, cy = (y + 3) / (cs - 6);
                float f1 = 1e9f, f2 = 1e9f; int id = 0;
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        int gx = cx + i, gy = cy + j;
                        float fx = (gx + Hash(gx, gy)) * cs, fy = (gy + Hash(gy + 91, gx + 17)) * (cs - 6) - 3;
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(fx, fy));
                        if (d < f1) { f2 = f1; f1 = d; id = gx * 73 + gy * 31; } else if (d < f2) f2 = d;
                    }
                float cellShade = 0.82f + 0.3f * Hash(id, id + 5);
                float v = 0.23f * cellShade * (0.9f + 0.2f * Fbm(x * 0.05f, y * 0.05f, 3));
                float edge = f2 - f1;
                if (edge < 2.6f) v *= 0.45f + edge * 0.2f;
                float depth = ytop - y;
                if (depth < 6f) v *= 1.35f - depth * 0.04f;
                v *= Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(y / 95f));
                var c = new Color(v * 1.04f, v * 0.98f, v * 0.97f, cover);
                float sp = Hash(x * 5 + 1, y * 3 + 9);
                if (sp > 0.997f && depth < 40f) c = new Color(0.5f, 0.46f, 0.4f, cover);
                px[y * w + x] = c;
            }
        for (int i = 0; i < 40; i++)
        {
            float bx = R() * w, by = surf - 12 + R() * 8;
            Line(px, w, h, bx, by, bx + 5 + R() * 9, by + (R() - 0.5f) * 3f, 2.2f, new Color(0.5f, 0.46f, 0.39f, 0.9f));
        }
        return Save(px, w, h, "arena_ground", 32f, new Vector2(0.5f, surf / (float)h));
    }

    static Sprite MakePillar()
    {
        int w = 64, h = 704;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);
                float v = 0.08f + 0.09f * (1f - Mathf.Abs(u - 0.35f) * 1.6f);
                int block = y / 68;
                v *= 0.8f + 0.4f * Hash(block, 4);
                if (y % 68 < 2) v *= 0.35f;
                v *= 0.9f + 0.2f * Fbm(x * 0.15f, y * 0.04f, 3);
                if (x < 3 || x > w - 4) v *= 0.5f;
                if (y > h - 28) v *= 1.25f;
                px[y * w + x] = new Color(v, v * 0.97f, v * 1.08f, 1f);
            }
        return Save(px, w, h, "arena_pillar", 32f, new Vector2(0.5f, 0f));
    }

    static Sprite MakeGate()
    {
        int w = 112, h = 224;
        var px = new Color[w * h];
        var iron = new Color(0.26f, 0.27f, 0.33f, 0.9f);
        var dim = new Color(0.17f, 0.17f, 0.22f, 0.85f);
        Line(px, w, h, 6, 8, 6, h - 30, 3f, dim);
        Line(px, w, h, w - 7, 8, w - 7, h - 30, 3f, dim);
        Line(px, w, h, 6, 8, w - 7, 8, 3f, dim);
        Ring(px, w, h, w / 2f, h - 46, w / 2f - 7, 3f, dim, 0f, 180f);
        for (int x = 14; x < w - 8; x += 12)
        {
            float topY = h - 46 + Mathf.Sqrt(Mathf.Max(0f, (w / 2f - 7) * (w / 2f - 7) - (x - w / 2f) * (x - w / 2f)));
            Line(px, w, h, x, 8, x, topY, 2f, iron);
            Disc(px, w, h, x, topY + 3, 2.6f, iron);
        }
        Ring(px, w, h, w / 2f, 105, 25, 3f, iron);
        Ring(px, w, h, w / 2f, 105, 14, 2f, iron);
        for (int i = 0; i < 8; i++)
        {
            float a = i * 45f * Mathf.Deg2Rad;
            Line(px, w, h, w / 2f + Mathf.Cos(a) * 12, 105 + Mathf.Sin(a) * 12, w / 2f + Mathf.Cos(a) * 34, 105 + Mathf.Sin(a) * 34, 2f, iron);
        }
        Disc(px, w, h, w / 2f, 105, 5f, iron);
        Ring(px, w, h, w / 2f - 14, 165, 11, 2.2f, iron, 30f, 330f);
        Ring(px, w, h, w / 2f + 14, 165, 11, 2.2f, iron, 210f, 510f);
        Line(px, w, h, 8, 52, w - 8, 52, 2.5f, iron);
        return Save(px, w, h, "arena_gate", 32f, new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeShaft()
    {
        int w = 128, h = 512;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = Mathf.Abs(x / (float)(w - 1) * 2f - 1f);
                float across = Mathf.Pow(Mathf.Clamp01(1f - nx), 1.7f);
                float along = Mathf.Pow(y / (float)(h - 1), 0.75f);
                float streak = 0.8f + 0.4f * Mathf.PerlinNoise(x * 0.08f, y * 0.01f);
                px[y * w + x] = new Color(0.72f, 0.8f, 0.95f, across * along * streak);
            }
        return Save(px, w, h, "arena_shaft", 32f, new Vector2(0.5f, 1f));
    }

    static Sprite MakeStalactites()
    {
        int w = 1024, h = 160;
        var px = new Color[w * h];
        var depth = new float[w];
        for (int x = 0; x < w; x++) depth[x] = 8 + (Fbm(x * 0.012f, 5.5f, 3) - 0.5f) * 12f;
        for (int i = 0; i < 30; i++)
        {
            float cx = R() * w, hh = 10 + R() * 48, hw = 6 + R() * 16;
            for (int x = Mathf.Max(0, (int)(cx - hw)); x < Mathf.Min(w, (int)(cx + hw)); x++)
            {
                float k = 1f - Mathf.Abs(x - cx) / hw;
                depth[x] = Mathf.Max(depth[x], 8 + hh * Mathf.Pow(k, 1.4f));
            }
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float fromTop = h - 1 - y;
                float a = Mathf.Clamp01(depth[x] - fromTop + 0.5f);
                float v = 0.012f + 0.01f * Fbm(x * 0.05f, y * 0.05f, 2);
                px[y * w + x] = new Color(v, v, v * 1.4f, a);
            }
        return Save(px, w, h, "arena_stalactites", 32f, new Vector2(0.5f, 1f));
    }

    static Sprite MakeFigure()
    {
        int w = 16, h = 28;
        var px = new Color[w * h];
        var cloak = new Color(0.05f, 0.04f, 0.065f, 1f);
        for (int y = 0; y < 21; y++)
        {
            float half = Mathf.Lerp(6.2f, 2.4f, y / 20f);
            for (int x = 0; x < w; x++)
                if (Mathf.Abs(x + 0.5f - w / 2f) <= half) px[y * w + x] = cloak * (0.9f + 0.2f * Hash(x, y)); 
        }
        Disc(px, w, h, 8, 22, 4f, cloak);
        Disc(px, w, h, 8, 21.5f, 2.2f, new Color(0.6f, 0.55f, 0.48f, 1f));
        Line(px, w, h, 5, 12, 3, 6, 1.2f, new Color(0.09f, 0.07f, 0.1f, 1f));
        for (int i = 0; i < px.Length; i++) if (px[i].a > 0f) px[i].a = 1f;
        return Save(px, w, h, "arena_figure", 32f, new Vector2(0.5f, 0f));
    }

    static Sprite MakeDust()
    {
        int w = 16, h = 16;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(8, 8)) / 8f;
                px[y * w + x] = new Color(1, 1, 1, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d));
            }
        return Save(px, w, h, "arena_dust", 32f, new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeVignette()
    {
        int w = 256, h = 144;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x / (float)(w - 1) - 0.5f) * 2f, dy = (y / (float)(h - 1) - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx * 0.85f + dy * dy * 1.1f);
                float a = Mathf.SmoothStep(0.22f, 1.0f, r);
                px[y * w + x] = new Color(0.005f, 0.006f, 0.012f, a * 1.0f);
            }
        return Save(px, w, h, "arena_vignette", 8f, new Vector2(0.5f, 0.5f));
    }

    // ------------------------------------------------------------------ scene assembly
    static GameObject Sprite(string name, Sprite s, Vector3 pos, int order, Transform parent, float sx = 1f, float sy = 1f, float rot = 0f)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = new Vector3(sx, sy, 1f);
        go.transform.rotation = Quaternion.Euler(0, 0, rot);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.sortingOrder = order;
        return go;
    }

    static void RemoveRoot(string n)
    {
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (go != null && go.transform.parent == null && go.name == n) Object.DestroyImmediate(go);
    }

    public static string Build()
    {
        rng = new System.Random(1337);
        var log = new List<string>();

        foreach (var n in new[] { "Level", "LevelGenerator", "Flagellant", "__RadamesPreview", "__Prev", "__SheetPreview", "Arena", "Radames" })
            RemoveRoot(n);

        // --- art
        var backdrop = MakeBackdrop();
        int mw, mh;
        var mound = MakeMound(out mw, out mh);
        var ground = MakeGround();
        var pillar = MakePillar();
        var gate = MakeGate();
        var shaft = MakeShaft();
        var stal = MakeStalactites();
        var figure = MakeFigure();
        var dust = MakeDust();
        var vig = MakeVignette();
        log.Add("art generated");

        var root = new GameObject("Arena").transform;

        // --- camera framing
        var cam = Camera.main;
        float camY = 2.6f;
        cam.orthographic = true;
        cam.orthographicSize = 6.6f;
        cam.transform.position = new Vector3(0f, camY, -10f);
        cam.backgroundColor = new Color(0.012f, 0.014f, 0.022f);
        var follow = cam.GetComponent<CameraFollow>();
        if (follow != null)
        {
            var so = new SerializedObject(follow);
            so.FindProperty("levelMinX").floatValue = -12f;
            so.FindProperty("levelMaxX").floatValue = 12f;
            so.FindProperty("levelMinY").floatValue = -4.0f;
            so.FindProperty("lookAheadDistance").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // --- backdrop (40 x 22.5 units)
        Sprite("Backdrop", backdrop, new Vector3(0f, camY, 5f), -100, root);

        // --- mound
        var moundGo = Sprite("BoneMound", mound, new Vector3(0.4f, GroundY - 0.1f, 1f), -20, root);

        // hooded figures scattered over the mound and floor
        var figs = new GameObject("HoodedFigures").transform;
        figs.SetParent(root, false);
        float moundW = mw / 32f;
        for (int i = 0; i < 34; i++)
        {
            float u = (R() * 2f - 1f) * 0.92f;
            float prof = MoundProfile(u);
            bool onFloor = i % 4 == 0;
            float x = 0.4f + u * moundW * 0.5f;
            float y = onFloor ? GroundY + 0.02f : GroundY - 0.1f + prof * (mh - 14) / 32f - 0.12f;
            float s = 0.75f + R() * 0.45f;
            var f = Sprite("Figure", figure, new Vector3(x, y, 1f), onFloor ? -6 : -19, figs, (R() < 0.5f ? -s : s), s);
            f.GetComponent<SpriteRenderer>().color = new Color(1f, 1f, 1f, 1f);
        }

        // --- ground: art + collider on the Ground layer
        var groundGo = new GameObject("Ground");
        groundGo.transform.SetParent(root, false);
        groundGo.transform.position = new Vector3(0f, GroundY - 1.25f, 0f);
        groundGo.layer = LayerMask.NameToLayer("Ground");
        var gc = groundGo.AddComponent<BoxCollider2D>();
        gc.size = new Vector2(36f, 2.5f);
        Sprite("GroundArt", ground, new Vector3(0f, GroundY, 0f), -5, groundGo.transform);

        // invisible side walls
        for (int s = -1; s <= 1; s += 2)
        {
            var wall = new GameObject(s < 0 ? "Wall_L" : "Wall_R");
            wall.transform.SetParent(root, false);
            wall.transform.position = new Vector3(s * 12.1f, 5f, 0f);
            wall.layer = LayerMask.NameToLayer("Ground");
            wall.AddComponent<BoxCollider2D>().size = new Vector2(1f, 30f);
        }

        // --- pillars and gates at both edges
        for (int s = -1; s <= 1; s += 2)
        {
            float px = s * 11.95f;
            Sprite(s < 0 ? "Pillar_L" : "Pillar_R", pillar, new Vector3(px, -4.2f, 0f), -10, root, 1f, 1f);
            Sprite(s < 0 ? "Gate_L" : "Gate_R", gate, new Vector3(px - s * 0.55f, GroundY + 3.1f, 0f), -9, root, s < 0 ? 1f : -1f, 1f);
        }

        // --- stalactite fringe along the top
        Sprite("Stalactites", stal, new Vector3(0f, camY + 6.6f + 0.2f, 0f), 40, root);

        // --- light shafts
        var shafts = new List<SpriteRenderer>();
        var alphas = new List<float>();
        float[] sx = { -9.5f, -5.5f, -1.5f, 2.5f, 6.5f, 10.5f };
        float[] sw = { 1.3f, 2.1f, 1.6f, 2.4f, 1.5f, 1.9f };
        float[] sa = { 0.12f, 0.09f, 0.14f, 0.10f, 0.12f, 0.08f };
        for (int i = 0; i < sx.Length; i++)
        {
            var g = Sprite("LightShaft_" + i, shaft, new Vector3(sx[i], camY + 7.2f, 0f), 30, root, sw[i], 1.05f, 9f);
            var sr = g.GetComponent<SpriteRenderer>();
            sr.color = new Color(1, 1, 1, sa[i]);
            shafts.Add(sr); alphas.Add(sa[i]);
        }
        var amb = new GameObject("Ambience").AddComponent<ArenaAmbience>();
        amb.transform.SetParent(root, false);
        amb.shafts = shafts.ToArray();
        amb.baseAlpha = alphas.ToArray();
        amb.dustSprite = dust;
        amb.areaMin = new Vector2(-12f, GroundY);
        amb.areaMax = new Vector2(12f, camY + 6.6f);

        // --- vignette rides on the camera
        var v = Sprite("Vignette", vig, cam.transform.position + new Vector3(0, 0, 6f), 100, cam.transform, 4.6f, 3.1f);
        v.transform.localPosition = new Vector3(0f, 0f, 6f);

        // --- player
        var player = GameObject.Find("Player");
        if (player != null)
        {
            player.transform.position = new Vector3(-6.5f, GroundY + 0.05f, 0f);
            var prb = player.GetComponent<Rigidbody2D>();
            if (prb != null) prb.linearVelocity = Vector2.zero;
        }

        // --- the boss
        var boss = new GameObject("Radames");
        boss.transform.position = new Vector3(1.0f, GroundY + 0.02f, 0f);
        boss.AddComponent<Rigidbody2D>();
        boss.AddComponent<BoxCollider2D>();
        boss.AddComponent<SpriteRenderer>();
        var rb = boss.GetComponent<RadamesBoss>();
        if (rb == null) rb = boss.AddComponent<RadamesBoss>();
        RadamesSlicer.ClearCache();
        var clips = new List<RadamesBoss.Clip>();
        foreach (var k in RadamesSlicer.Sheets.Keys)
        {
            var fr = RadamesSlicer.Get(k, log);
            clips.Add(new RadamesBoss.Clip { name = k, frames = fr });
        }
        rb.clips = clips.ToArray();
        rb.groundY = GroundY;
        rb.arenaMinX = -11.6f;
        rb.arenaMaxX = 11.6f;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        return string.Join("\n", log);
    }

    [MenuItem("Tools/Bosses/Radames/Build Arena In Open Scene")]
    public static void BuildMenu() { Debug.Log(Build()); }
}
#endif
