#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Cuts the Blasphemous "Flying Buttress" sheet (the zone SampleScene is made of) into named pieces, makes a prefab of each
// one and lays them all out in SampleScene under "== BUILDING BLOCKS ==" so the map can be dressed by copying pieces.
//   Tools > Building Blocks > Place in SampleScene
//   Prefabs:   Assets/BuildingBlocks/Prefabs/<Category>/FB_<piece>.prefab
//   Sprites:   Assets/BuildingBlocks/Art/flying_buttress_blocks.png (sliced by the game's own json files)
// Floors, bridges and platforms come with a ready collider (layer Ground) on their walkable strip; everything else is
// decoration only. Pieces are drawn at the same 2.4x scale the existing level uses.
public static class BuildingBlocksBuilder
{
    const string SrcDir = "Assets/Export/blasphemos/Assets/#Art/Sprites/scenes/Flying Buttress/";
    const string Sheet = "flying_buttress_spritesheet";
    const string SkySheet = "Assets/Export/blasphemos/Assets/#Art/Sprites/scenes/Flying Buttress/flying_buttress_bg_red_sky_spritesheet.png";
    const string Root = "Assets/BuildingBlocks";
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string GroupName = "== BUILDING BLOCKS (copy pieces out - this group is removed on Play) ==";
    const float Scale = 2.4f;

    static readonly Regex RectRx = new Regex("\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([\\d.]+),\\s*\"m_Width\":\\s*([\\d.]+),\\s*\"m_X\":\\s*([\\d.]+),\\s*\"m_Y\":\\s*([\\d.]+)");

    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    // category order = row order in the scene
    static readonly string[] Categories = { "1 Floors and Platforms", "2 Bridges", "3 Slopes", "4 Walls", "5 Ceilings", "6 Fences and Ladders", "7 Plants and Rocks", "8 Backdrops" };

    static string CategoryOf(string n)
    {
        if (n.StartsWith("bg") || n.StartsWith("sky")) return null;       // other sheets
        if (n.StartsWith("floor") || n.StartsWith("platform")) return Categories[0];
        if (n.StartsWith("bridge")) return Categories[1];
        if (n.StartsWith("diagonal")) return Categories[2];
        if (n.StartsWith("wall") || n.StartsWith("front_wall") || n.StartsWith("frontwall") || n.StartsWith("fixer")) return Categories[3];
        if (n.StartsWith("ceiling")) return Categories[4];
        if (n.StartsWith("fence") || n.StartsWith("ladder") || n.StartsWith("tileable_ladder")) return Categories[5];
        if (n.StartsWith("branch") || n.StartsWith("leaves") || n.StartsWith("plants") || n.StartsWith("rocks") || n.StartsWith("broken_head")) return Categories[6];
        return Categories[6];
    }

    static int OrderOf(string cat)
    {
        switch (cat)
        {
            case "1 Floors and Platforms": case "2 Bridges": case "3 Slopes": return 4;   // same as the level's ground
            case "4 Walls": return 2;
            case "5 Ceilings": return 3;
            case "6 Fences and Ladders": return 5;
            case "7 Plants and Rocks": return 6;
            default: return -20;
        }
    }

    [MenuItem("Tools/Building Blocks/Place in SampleScene")]
    public static void Build()
    {
        var log = new List<string>();
        Directory.CreateDirectory(Root + "/Art");

        // ---- 1. slice the sheet by the game's json files
        string src = SrcDir + Sheet + ".png";
        string outPng = Root + "/Art/flying_buttress_blocks.png";
        File.Copy(src, outPng, true);
        AssetDatabase.ImportAsset(outPng, ImportAssetOptions.ForceUpdate);
        var srcImp = (TextureImporter)AssetImporter.GetAtPath(src);

        var metas = new List<SpriteMetaData>();
        var cats = new Dictionary<string, string>();   // piece -> category
        foreach (string jf in Directory.GetFiles(SrcDir, "*.json").OrderBy(x => x))
        {
            string nm = Path.GetFileNameWithoutExtension(jf);
            if (!nm.StartsWith("flying_buttress_")) continue;
            string piece = nm.Substring("flying_buttress_".Length).TrimEnd('_');
            string cat = CategoryOf(piece);
            if (cat == null) continue;
            Match r = RectRx.Match(File.ReadAllText(jf));
            if (!r.Success) continue;
            metas.Add(new SpriteMetaData
            {
                name = piece,
                rect = new Rect(F(r.Groups[3].Value), F(r.Groups[4].Value), F(r.Groups[2].Value), F(r.Groups[1].Value)),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, 0.5f),
            });
            cats[piece] = cat;
        }
        var imp = (TextureImporter)AssetImporter.GetAtPath(outPng);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 100f;                       // same as the sheet the level already uses
        imp.filterMode = srcImp != null ? srcImp.filterMode : FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 2048;
        imp.spritesheet = metas.ToArray();
        imp.SaveAndReimport();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(outPng).OfType<Sprite>().ToDictionary(s => s.name, s => s);
        log.Add("sliced " + sprites.Count + " pieces");

        // ---- 2. prefabs
        foreach (string c in Categories) Directory.CreateDirectory(Root + "/Prefabs/" + c);
        AssetDatabase.Refresh();
        var byCat = new Dictionary<string, List<GameObject>>();
        foreach (string c in Categories) byCat[c] = new List<GameObject>();
        int groundLayer = LayerMask.NameToLayer("Ground");

        foreach (var kv in cats.OrderBy(k => k.Key, new NaturalCompare()))
        {
            Sprite sp;
            if (!sprites.TryGetValue(kv.Key, out sp)) continue;
            string cat = kv.Value;
            var go = new GameObject("FB_" + kv.Key);
            go.transform.localScale = new Vector3(Scale, Scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = OrderOf(cat);

            // walkable strip of a floor / bridge / platform pair = the lower one of "x" and "x_0"
            bool strip = false;
            if (cat == Categories[0] || cat == Categories[1])
            {
                string partner = kv.Key.EndsWith("_0") ? kv.Key.Substring(0, kv.Key.Length - 2) : kv.Key + "_0";
                Sprite ps;
                if (sprites.TryGetValue(partner, out ps)) strip = sp.rect.height <= ps.rect.height;
                else strip = sp.rect.height <= 30f;
            }
            if (strip)
            {
                if (groundLayer >= 0) go.layer = groundLayer;
                var box = go.AddComponent<BoxCollider2D>();
                float h = Mathf.Min(sp.bounds.size.y, 0.3f);              // a thin walkable top, like the level's own platforms
                box.size = new Vector2(sp.bounds.size.x, h);
                box.offset = new Vector2(0f, (sp.bounds.size.y - h) * 0.5f);
                if (kv.Key.StartsWith("platform"))
                {
                    box.usedByEffector = true;                              // one-way, like PitStonePlatform
                    var eff = go.AddComponent<PlatformEffector2D>();
                    eff.useOneWay = true;
                    eff.surfaceArc = 160f;
                }
            }
            string path = Root + "/Prefabs/" + cat + "/FB_" + kv.Key + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            byCat[cat].Add(prefab);
        }

        // backdrops: the red-sky pieces the level's parallax already uses (drawn at its 4.4x)
        foreach (var sp in AssetDatabase.LoadAllAssetsAtPath(SkySheet).OfType<Sprite>().OrderBy(s => s.name, new NaturalCompare()).Take(6))
        {
            var go = new GameObject("FB_" + sp.name.Replace("flying_buttress_", ""));
            go.transform.localScale = new Vector3(4.4f, 4.4f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = -20;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Root + "/Prefabs/" + Categories[7] + "/" + go.name + ".prefab");
            Object.DestroyImmediate(go);
            byCat[Categories[7]].Add(prefab);
        }
        AssetDatabase.SaveAssets();
        log.Add("prefabs: " + byCat.Sum(k => k.Value.Count));

        // ---- 3. lay them out in SampleScene
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (var g in scene.GetRootGameObjects()) if (g.name.StartsWith("== BUILDING BLOCKS")) Object.DestroyImmediate(g);
        var group = new GameObject(GroupName);
        group.transform.position = new Vector3(-122f, 10f, 0f);   // open space left of the level
        group.AddComponent<BuildingBlocksPalette>();

        const float Gap = 0.9f, RowWidth = 64f, RowGap = 2.2f;
        float y = 0f;
        foreach (string cat in Categories)
        {
            var items = byCat[cat];
            if (items.Count == 0) continue;
            var header = new GameObject("-- " + cat.Substring(2) + " --");
            header.transform.SetParent(group.transform, false);
            header.transform.localPosition = new Vector3(0f, y, 0f);
            y -= 1.2f;

            float x = 0f, rowH = 0f;
            var row = new List<KeyValuePair<GameObject, Vector2>>();
            System.Action flush = () =>
            {
                foreach (var kv in row)
                {
                    var inst = kv.Key;
                    inst.transform.localPosition = new Vector3(inst.transform.localPosition.x, y - rowH + kv.Value.y * 0.5f, 0f);
                }
                y -= rowH + RowGap;
                row.Clear();
                x = 0f; rowH = 0f;
            };
            foreach (var prefab in items)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                inst.transform.SetParent(group.transform, false);
                var sr = inst.GetComponent<SpriteRenderer>();
                Vector2 size = sr.sprite.bounds.size * inst.transform.localScale.x;
                if (x > 0f && x + size.x > RowWidth) flush();
                inst.transform.localPosition = new Vector3(x + size.x * 0.5f, 0f, 0f);
                row.Add(new KeyValuePair<GameObject, Vector2>(inst, size));
                x += size.x + Gap;
                rowH = Mathf.Max(rowH, size.y);
            }
            flush();
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("BuildingBlocks: " + string.Join(", ", log) + ". Palette is in SampleScene at x=-122, y=10 and below (left of the level).");
    }

    // "bridge_2" before "bridge_10"
    class NaturalCompare : IComparer<string>
    {
        public int Compare(string a, string b)
        {
            var ra = Regex.Split(a, "(\\d+)"); var rb = Regex.Split(b, "(\\d+)");
            for (int i = 0; i < System.Math.Min(ra.Length, rb.Length); i++)
            {
                int c;
                int na, nb;
                if (int.TryParse(ra[i], out na) && int.TryParse(rb[i], out nb)) c = na.CompareTo(nb);
                else c = string.CompareOrdinal(ra[i], rb[i]);
                if (c != 0) return c;
            }
            return ra.Length.CompareTo(rb.Length);
        }
    }
}
#endif
