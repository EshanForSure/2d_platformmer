#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds Assets/Scenes/IntroCoffin.unity, the level that comes before the tutorial: the Penitent One wakes in his coffin
// under a crack of light (see IntroSequence), then walks out of the crypt along a short passage that loads the tutorial.
// Art: the Starting Zone "coffin" sheet (painted crack, coffin and crowd), the Starting Zone floor tiles, and the
// Penitent's own TPO_RisingFromCoffinBreathingLoop frames. Rebuilds from scratch on every run.
public static class IntroLevelBuilder
{
    const string ScenePath = "Assets/Scenes/IntroCoffin.unity";
    const string SamplePath = "Assets/Scenes/SampleScene.unity";
    const string RadamesArt = "Assets/Bosses/Radames/Arena/";
    const float Left = -14f, Right = 44f;
    const float BgBottom = 0f;       // the painted crowd stops a little above the floor line
    // The floor's collider (and so the feet of the animation and of the real player) sits this far below the floor tiles' top edge,
    // so he stands IN the rubble instead of hovering over it.
    const float FloorDrop = 0.15f;

    static Dictionary<string, Sprite> art;
    static List<string> log;
    static System.Random rng;
    static int groundLayer;
    static Color backWall = new Color(0.10f, 0.125f, 0.15f);   // average colour of the back wall (filler_2), measured in Build()

    static readonly string[] TopTiles = { "floor_1", "floor_2", "floor_4", "floor_5", "floor_6", "floor_7", "floor_10", "floor_11" };

    static Sprite Sp(string k) { Sprite s; if (art.TryGetValue(k, out s)) return s; log.Add("missing piece " + k); return null; }
    static float W(Sprite s) { return s.rect.width / 32f; }
    static float H(Sprite s) { return s.rect.height / 32f; }

    static Transform Child(Transform p, string n) { var g = new GameObject(n); g.transform.SetParent(p, false); return g.transform; }

    static SpriteRenderer Put(Transform parent, string key, string name, float x, float y, int order, float sx = 1f, float sy = 1f, Color? tint = null)
    {
        Sprite s = Sp(key);
        if (s == null) return null;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, y, 0f);
        go.transform.localScale = new Vector3(sx, sy, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.sortingOrder = order;
        if (tint.HasValue) sr.color = tint.Value;
        return sr;
    }

    static GameObject MakeCollider(string name, Transform parent, Vector3 pos, Vector2 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.layer = groundLayer;
        go.AddComponent<BoxCollider2D>().size = size;
        return go;
    }

    // colDrop: the collider's top sits this far below the tiles' top edge (the tiles and fill are drawn where topY says).
    static void Ground(Transform artRoot, Transform cols, string name, float x0, float x1, float topY, float depth, Color tint, float colDrop = 0f)
    {
        float colTop = topY - colDrop, colBottom = topY - depth;
        MakeCollider(name, cols, new Vector3((x0 + x1) * 0.5f, (colTop + colBottom) * 0.5f, 0f), new Vector2(x1 - x0, colTop - colBottom));
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 1.98f));
        float tw = (x1 - x0) / n;
        int pick = rng.Next(TopTiles.Length);
        for (int i = 0; i < n; i++)
        {
            pick = (pick + 1 + rng.Next(3)) % TopTiles.Length;
            Sprite s = Sp(TopTiles[pick]);
            if (s == null) continue;
            var go = new GameObject(name + "_Tile" + i);
            go.transform.SetParent(artRoot, false);
            go.transform.position = new Vector3(x0 + tw * (i + 0.5f), topY + 0.07f - H(s) * 0.5f, 0f);
            go.transform.localScale = new Vector3((tw + 0.05f) / W(s), 1f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sortingOrder = -5;
            sr.color = tint;
        }
        float fillH = depth - 1.9f;
        if (fillH > 0.2f) Put(artRoot, "filler_1", name + "_Fill", (x0 + x1) * 0.5f, topY - 1.9f - fillH * 0.5f, -6, (x1 - x0) + 0.05f, fillH);
    }

    // ------------------------------------------------------------------ reading and baking pixels
    // The pixels of a sprite (straight alpha, sRGB), bottom row first.
    static Color[] ReadPixels(Sprite s, out int w, out int h)
    {
        var tex = s.texture;
        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        w = (int)s.rect.width;
        h = (int)s.rect.height;
        var px = new Texture2D(w, h, TextureFormat.RGBA32, false);
        px.ReadPixels(new Rect(s.rect.x, s.rect.y, w, h), 0, 0);
        px.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var c = px.GetPixels();
        Object.DestroyImmediate(px);
        return c;
    }

    static Color AverageColor(Sprite s)
    {
        if (s == null) return backWall;
        int w, h;
        var c = ReadPixels(s, out w, out h);
        float r = 0f, g = 0f, b = 0f;
        foreach (var p in c) { r += p.r; g += p.g; b += p.b; }
        return new Color(r / c.Length, g / c.Length, b / c.Length, 1f);
    }

    // Edge colour of the painting for every pixel row (outer 6 columns, smoothed over 9 rows so no streaks appear).
    static Color[] EdgeColors(Sprite bg, bool left)
    {
        var tex = bg.texture;
        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        const int cols = 6;
        int h = (int)bg.rect.height;
        int x0 = left ? (int)bg.rect.x : (int)bg.rect.xMax - cols;
        var px = new Texture2D(cols, h, TextureFormat.RGBA32, false);
        px.ReadPixels(new Rect(x0, bg.rect.y, cols, h), 0, 0);
        px.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var src = px.GetPixels();
        Object.DestroyImmediate(px);
        var raw = new Color[h];
        for (int y = 0; y < h; y++)
        {
            Color c = Color.black;
            for (int i = 0; i < cols; i++) c += src[y * cols + i];
            raw[y] = c / cols;
        }
        var sm = new Color[h];
        for (int y = 0; y < h; y++)
        {
            Color c = Color.black; int n = 0;
            for (int d = -4; d <= 4; d++) { int yy = Mathf.Clamp(y + d, 0, h - 1); c += raw[yy]; n++; }
            sm[y] = c / n; sm[y].a = 1f;
        }
        return sm;
    }

    static Sprite SaveSprite(Texture2D t, string name)
    {
        string dir = "Assets/Scenes/Generated";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Scenes", "Generated");
        string path = dir + "/" + name + ".png";
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = 32;
        ti.filterMode = FilterMode.Bilinear;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // A softened copy of a sprite with the same size and centre pivot, so it drops in where the original was:
    //  - the silhouette is blurred (blur = radius in pixels), which removes the stair-stepped outline
    //  - fadeLeft / fadeRight (0..1 of the width) fade the alpha out towards that side, so the sprite has no straight cut-off there
    static Sprite BakeSoft(Sprite src, string name, int blur, float fadeLeft, float fadeRight)
    {
        if (src == null) return null;
        int w, h;
        var c = ReadPixels(src, out w, out h);
        var orig = (Color[])c.Clone();
        int r = Mathf.Max(1, blur);

        // 1. colour bleeds into the transparent pixels around the art, so the softened edge is not black
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color p = orig[y * w + x];
                if (p.a > 0.98f) continue;
                float sr = 0f, sg = 0f, sb = 0f, sw = 0f;
                for (int dy = -r; dy <= r; dy++)
                {
                    int yy = y + dy;
                    if (yy < 0 || yy >= h) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx;
                        if (xx < 0 || xx >= w) continue;
                        Color q = orig[yy * w + xx];
                        if (q.a < 0.5f) continue;
                        sr += q.r; sg += q.g; sb += q.b; sw += 1f;
                    }
                }
                if (sw > 0f) c[y * w + x] = new Color(sr / sw, sg / sw, sb / sw, p.a);
            }

        // 2. blur the alpha (box blur, edges clamped so tiling seams stay put)
        var a = new float[w * h];
        var t = new float[w * h];
        for (int i = 0; i < a.Length; i++) a[i] = orig[i].a;
        float norm = 1f / (2 * r + 1);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0f;
                for (int d = -r; d <= r; d++) s += a[y * w + Mathf.Clamp(x + d, 0, w - 1)];
                t[y * w + x] = s * norm;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0f;
                for (int d = -r; d <= r; d++) s += t[Mathf.Clamp(y + d, 0, h - 1) * w + x];
                a[y * w + x] = s * norm;
            }

        // 3. fade the sides and write
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float al = a[i];
                float u = (x + 0.5f) / w;
                if (fadeLeft > 0f && u < fadeLeft) al *= Mathf.SmoothStep(0f, 1f, u / fadeLeft);
                if (fadeRight > 0f && u > 1f - fadeRight) al *= Mathf.SmoothStep(0f, 1f, (1f - u) / fadeRight);
                Color col = c[i];
                col.a = al;
                c[i] = col;
            }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(c);
        tex.Apply();
        return SaveSprite(tex, name);
    }

    // Outside the painting: the edge colour of every row, stretched outwards. It darkens first, then drifts into the colour of the
    // back wall and fades to nothing at its far end, so nothing ends in a visible line (texture x = 0 is the painting's edge).
    static Sprite MakeEdge(Sprite bg, bool left, string name)
    {
        if (bg == null) return null;
        var ec = EdgeColors(bg, left);
        int h = ec.Length;
        const int Wd = 160;
        var arr = new Color[Wd * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < Wd; x++)
            {
                float k = x / (Wd - 1f);
                float f = Mathf.Lerp(1f, 0.05f, Mathf.Pow(k, 0.45f));
                Color dark = new Color(ec[y].r * f, ec[y].g * f, ec[y].b * f, 1f);
                float toWall = Mathf.SmoothStep(0f, 1f, (k - 0.25f) / 0.75f);
                Color col = Color.Lerp(dark, backWall, toWall);
                col.a = 1f - Mathf.SmoothStep(0f, 1f, (k - 0.65f) / 0.35f);
                arr[y * Wd + x] = col;
            }
        var t = new Texture2D(Wd, h, TextureFormat.RGBA32, false);
        t.SetPixels(arr);
        t.Apply();
        return SaveSprite(t, name);
    }

    // Inside the painting: the same edge colour, fully opaque at the edge and fading to nothing ~3.5 units inwards, so the painted
    // rock melts into the extension (texture x = 0 is the painting's edge).
    static Sprite MakeFeather(Sprite bg, bool left, string name)
    {
        if (bg == null) return null;
        var ec = EdgeColors(bg, left);
        int h = ec.Length;
        const int Fd = 112;
        var arr = new Color[Fd * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < Fd; x++)
            {
                float k = x / (Fd - 1f);
                float al = Mathf.Pow(1f - k, 1.6f);
                arr[y * Fd + x] = new Color(ec[y].r, ec[y].g, ec[y].b, al);
            }
        var t = new Texture2D(Fd, h, TextureFormat.RGBA32, false);
        t.SetPixels(arr);
        t.Apply();
        return SaveSprite(t, name);
    }

    static void Strip(Transform parent, Sprite s, string name, float edgeX, float width, bool left, float y, bool inward = false, int order = -121)
    {
        if (s == null) return;
        // outward strips grow away from the painting, feathers grow back into it
        float dir = (left ? -1f : 1f) * (inward ? -1f : 1f);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(edgeX + dir * width * 0.5f, y, 0f);
        go.transform.localScale = new Vector3(dir * width / W(s), 1f, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.sortingOrder = order;
    }

    static void RemoveRoots(params string[] names)
    {
        var set = new HashSet<string>(names);
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (set.Contains(go.name)) Object.DestroyImmediate(go);
    }

    public static string Build()
    {
        log = new List<string>();
        rng = new System.Random(11);
        groundLayer = LayerMask.NameToLayer("Ground");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ---- art
        art = new Dictionary<string, Sprite>();
        foreach (var kv in TutorialSlicer.SliceMain(log)) art[kv.Key.Replace("starting_zone_", "")] = kv.Value;
        foreach (var kv in TutorialSlicer.Slice("starting_zone_coffin_spritesheet", nm => nm.StartsWith("starting_zone_coffin") && !nm.EndsWith("_0"), log))
            art[kv.Key.Replace("starting_zone_", "")] = kv.Value;
        foreach (var kv in TutorialSlicer.Slice("starting_zone_boss_spritesheet", nm => nm.StartsWith("starting_zone_boss") && !nm.EndsWith("_0"), log))
            art[kv.Key.Replace("starting_zone_", "")] = kv.Value;
        var rise = TutorialSlicer.SliceFrames("_TEMP/TPO_RisingFromCoffinBreathingLoop.png", "rise", log);
        if (rise.Count < 46) log.Add("rise animation has only " + rise.Count + " frames");

        // ---- scene
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
        if (!AssetDatabase.CopyAsset(SamplePath, ScenePath)) return "could not copy " + SamplePath;
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        RemoveRoots("LevelGenerator", "Level", "Flagellant", "BossEntrance", "BossArena", "CollapseRoom", "EviternoZone", "CutsceneDirector", "TutorialMap", "IntroLevel");

        // ---- softened background pieces: the cave-mouth windows get a smooth outline and the first ruin fades in from the
        //      left, instead of starting with a straight vertical cut
        backWall = AverageColor(Sp("filler_2"));
        foreach (string k in new[] { "bg_2", "bg_3", "bg_4" })
            art[k + "_soft"] = BakeSoft(Sp(k), "window_soft_" + k, 3, 0f, 0f);
        art["ruins_first"] = BakeSoft(Sp("boss_bg_2"), "ruins_soft_first", 2, 0.6f, 0f);

        var cam = Camera.main;
        cam.orthographic = true;
        cam.orthographicSize = 6.5f;
        cam.backgroundColor = new Color(0.01f, 0.012f, 0.02f);
        foreach (var c in cam.transform.Cast<Transform>().Where(t => t.name.StartsWith("Approach")).ToList()) Object.DestroyImmediate(c.gameObject);
        Sprite vig = AssetDatabase.LoadAssetAtPath<Sprite>(RadamesArt + "arena_vignette.png");
        if (vig != null)
        {
            var v = new GameObject("Vignette");
            v.transform.SetParent(cam.transform, false);
            v.transform.localPosition = new Vector3(0f, 0f, 6f);
            v.transform.localScale = new Vector3(4.6f, 3.1f, 1f);
            var vs = v.AddComponent<SpriteRenderer>();
            vs.sprite = vig;
            vs.sortingOrder = 100;
        }
        var follow = cam.GetComponent<CameraFollow>();
        if (follow != null)
        {
            var so = new SerializedObject(follow);
            so.FindProperty("clampToLevel").boolValue = true;
            so.FindProperty("levelMinX").floatValue = Left;
            so.FindProperty("levelMaxX").floatValue = Right;
            so.FindProperty("levelMinY").floatValue = -6f;
            so.FindProperty("levelMaxY").floatValue = 10000f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // The coffin pose uses coffinPos (frame 0 sits in the painted coffin); the hop eases down to landPos, which is where his feet
        // really stand: on top of the floor collider, FloorDrop below the tiles' top edge. The real player is put on the same spot.
        var coffinPos = new Vector3(-0.7f, -0.3f, 0f);
        var landPos = new Vector3(-0.7f, -FloorDrop, 0f);
        var player = GameObject.Find("Player");
        if (player != null) player.transform.position = landPos; else log.Add("no Player in the scene");

        var root = new GameObject("IntroLevel").transform;
        var back = Child(root, "Background");
        var ground = Child(root, "Ground");
        var decor = Child(root, "Decor");
        var cols = Child(root, "Colliders");

        // ---- the painted crack of light, coffin and crowd (418 x 610 px) - the heart of the scene
        Sprite bg = Sp("coffin_bg");
        float bgCenterY = BgBottom + (bg != null ? H(bg) : 19f) * 0.5f;
        Put(back, "filler_2", "BackWall", (Left + Right) * 0.5f, 8f, -130, (Right - Left) + 60f, 60f);
        Put(back, "coffin_bg", "CoffinCrack", 0f, bgCenterY, -120);
        if (bg != null)
        {
            // outward strips dissolve into the back wall (colour and alpha); the feathers melt the painting's own edge into them
            Strip(back, MakeEdge(bg, true, "coffin_edge_L"), "CoffinEdgeL", -W(bg) * 0.5f, -Left + 2f, true, bgCenterY);
            Strip(back, MakeEdge(bg, false, "coffin_edge_R"), "CoffinEdgeR", W(bg) * 0.5f, 15f, false, bgCenterY);
            Strip(back, MakeFeather(bg, true, "coffin_feather_L"), "FeatherL", -W(bg) * 0.5f, 3.5f, true, bgCenterY, true, -119);
            Strip(back, MakeFeather(bg, false, "coffin_feather_R"), "FeatherR", W(bg) * 0.5f, 3.5f, false, bgCenterY, true, -119);
        }

        // ---- floor: grey rubble under the coffin, running out to the right (collider FloorDrop lower than the tiles' top edge)
        Ground(ground, cols, "Ground", Left, Right, 0f, 8f, new Color(0.72f, 0.72f, 0.8f), FloorDrop);
        MakeCollider("Wall_L", cols, new Vector3(Left - 0.5f, 5f, 0f), new Vector2(1f, 60f));
        MakeCollider("Wall_R", cols, new Vector3(Right + 0.5f, 5f, 0f), new Vector2(1f, 60f));

        // rubble heaps and plants around the coffin, then a few more along the passage
        foreach (float x in new[] { -4.2f, -2.6f, 3.6f, 5.2f })
        {
            string k = rng.Next(2) == 0 ? "stone_1" : "stone_3";
            Sprite s = Sp(k);
            if (s != null) Put(decor, k, "Rubble_" + x, x, H(s) * 1.4f * 0.5f - 0.15f, -7, (rng.Next(2) == 0 ? -1.4f : 1.4f), 1.4f, new Color(0.7f, 0.7f, 0.78f));
        }
        string[] kinds = { "stone_1", "stone_2", "stone_3", "grass_1", "grass_2", "grass_4", "plants_2", "plants_3", "plants_4", "plants_6" };
        for (float x = 8f; x < Right - 2f; x += 2.2f + (float)rng.NextDouble() * 3.3f)
        {
            string k = kinds[rng.Next(kinds.Length)];
            Sprite s = Sp(k);
            if (s != null) Put(decor, k, "Deco_" + k, x, H(s) * 0.5f - 0.12f, -7, rng.Next(2) == 0 ? -1f : 1f, 1f, new Color(0.82f, 0.82f, 0.88f));
        }

        // ---- the passage out: ruined skyline and cave-mouth light, the same look as the tutorial (softened versions)
        string[] windows = { "bg_2_soft", "bg_3_soft", "bg_4_soft", "bg_3_soft" };
        int wi = 0;
        for (float x = 15f; x < Right + 4f; x += 9f + rng.Next(0, 5))
        {
            float sc = 1.0f + (float)rng.NextDouble() * 0.35f;
            Put(back, windows[wi % windows.Length], "Window_" + wi, x, 4.8f, -110, sc, sc);
            wi++;
        }
        for (int i = 0; 20f + i * 16.6f < Right + 10f; i++)
            Put(back, i == 0 ? "ruins_first" : "boss_bg_2", "Ruins_" + i, 20f + i * 16.6f, 2.6f, -100, (i % 2 == 0 ? 1f : -1f), 1f, new Color(0.55f, 0.58f, 0.66f));

        // ---- dust drifting through the light
        var dust = AssetDatabase.LoadAssetAtPath<Sprite>(RadamesArt + "arena_dust.png");
        var amb = new GameObject("Ambience").AddComponent<ArenaAmbience>();
        amb.transform.SetParent(root, false);
        amb.shafts = new SpriteRenderer[0];
        amb.baseAlpha = new float[0];
        amb.dustSprite = dust;
        amb.dustCount = 220;
        amb.areaMin = new Vector2(-9f, -1f);
        amb.areaMax = new Vector2(10f, 18f);

        // ---- the sequence itself
        var seq = new GameObject("IntroSequence").AddComponent<IntroSequence>();
        seq.frames = rise.ToArray();
        seq.coffinPos = coffinPos;
        seq.landPos = landPos;
        seq.cameraX = 0f;
        seq.panStartY = BgBottom + (bg != null ? H(bg) : 19f) - 6.5f;   // top of the painting at the top of the screen
        seq.panEndY = 3f;
        seq.handoverTime = 0.6f;
        seq.startHealth = 0.5f;
        seq.nextScene = "TutorialMap";
        seq.exitX = 38f;

        // ---- build settings
        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath)) scenes.Insert(System.Math.Min(scenes.Count, scenes.FindIndex(x => x.path.EndsWith("MainMenu.unity")) + 1), new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();

        var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(active);
        EditorSceneManager.SaveScene(active);
        log.Add("intro level built, " + rise.Count + " animation frames, bg " + (bg != null ? bg.rect.size.ToString() : "MISSING"));
        return string.Join("\n", log);
    }

    [MenuItem("Tools/Tutorial/Build Intro Level (coffin)")]
    public static void BuildMenu() { Debug.Log("Intro level:\n" + Build()); }
}
#endif
