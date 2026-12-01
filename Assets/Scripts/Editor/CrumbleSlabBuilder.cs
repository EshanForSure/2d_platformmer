#if UNITY_EDITOR
#pragma warning disable CS0618
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Replaces the crumbling slabs of the Radames collapse room (CollapseRoom/SlabFloor) with the "elusive platform" slabs the
// sample scene's pit stone uses, and gives them the game's own crack and break animation plus dust clouds.
//
// The exported sheets were cut by alpha into loose pieces, so the real animation frames are re-cut here from the exported
// per-frame metadata (the .json next to each sheet): the same rectangle and the same pivot the game used, which keeps the
// slab's top edge steady while the frames change size. The re-cut copies live in Assets/Art/Crumble.
//
//   elusive platform frames 0-13  : the slab with dust trickling off it (the crack animation)
//   elusive platform frames 14-28 : it splits and the pieces fall away (the break animation)
public static class CrumbleSlabBuilder
{
    const string Env = "Assets/Export/blasphemos/Assets/#Art/Sprites/Environment/elusivePlatforms/Z19-ThePit/elusiveplatform.png";
    const string Vfx = "Assets/Export/blasphemos/Assets/#Art/Sprites/_TEMP/VFXs/";
    const string OutDir = "Assets/Art/Crumble";

    const float SlabWidth = 2f;        // one elusive tile is 66 px = 2.06 units at 32 px per unit
    const float SlabThickness = 0.5f;
    const float ArtBelowTop = 0.10f;   // the sprite's anchor sits this far under the walkable top, so the slab's top edge meets the collider

    static readonly Regex RectRx = new Regex("\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([-0-9.eE]+),\\s*\"m_Width\":\\s*([-0-9.eE]+),\\s*\"m_X\":\\s*([-0-9.eE]+),\\s*\"m_Y\":\\s*([-0-9.eE]+)");
    static readonly Regex PivotRx = new Regex("\"m_Pivot\":\\s*\\{\\s*\"m_X\":\\s*([-0-9.eE]+),\\s*\"m_Y\":\\s*([-0-9.eE]+)");

    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Art")) AssetDatabase.CreateFolder("Assets", "Art");
        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Art", "Crumble");
    }

    static int Num(string name)
    {
        int i = name.LastIndexOf('_');
        int v;
        return i >= 0 && int.TryParse(name.Substring(i + 1), out v) ? v : 0;
    }

    // Copies a sheet and re-cuts it into <count> sprites named <prefix>_0 .. <prefix>_N from the exported per-frame json files.
    static Sprite[] Slice(string src, string dstName, string prefix, int count, List<string> log)
    {
        EnsureFolder();
        string dst = OutDir + "/" + dstName + ".png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(dst) == null && !AssetDatabase.CopyAsset(src, dst))
        {
            log.Add("could not copy " + src);
            return new Sprite[0];
        }
        AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        string srcDir = Path.GetDirectoryName(src).Replace('\\', '/');
        string srcBase = Path.GetFileNameWithoutExtension(src);

        var metas = new List<SpriteMetaData>();
        for (int i = 0; i < count; i++)
        {
            string jp = srcDir + "/" + srcBase + "_" + i + ".json";
            if (!File.Exists(jp)) { log.Add("missing frame json " + jp); continue; }
            string t = File.ReadAllText(jp);
            var r = RectRx.Match(t);
            var p = PivotRx.Match(t);
            if (!r.Success || !p.Success) { log.Add("could not read " + jp); continue; }

            float h = F(r.Groups[1].Value), w = F(r.Groups[2].Value), x = F(r.Groups[3].Value), y = F(r.Groups[4].Value);
            float px = F(p.Groups[1].Value), py = F(p.Groups[2].Value);

            // the exported rectangle has fractional edges: round it outwards to whole pixels and keep the pivot on the same spot
            float x0 = Mathf.Max(0f, Mathf.Floor(x)), y0 = Mathf.Max(0f, Mathf.Floor(y));
            float x1 = Mathf.Min(tex.width, Mathf.Ceil(x + w)), y1 = Mathf.Min(tex.height, Mathf.Ceil(y + h));
            var rect = new Rect(x0, y0, x1 - x0, y1 - y0);
            Vector2 anchor = new Vector2(x + px * w, y + py * h);

            var m = new SpriteMetaData();
            m.name = prefix + "_" + i;
            m.rect = rect;
            m.alignment = (int)SpriteAlignment.Custom;
            m.pivot = new Vector2((anchor.x - rect.x) / rect.width, (anchor.y - rect.y) / rect.height);
            metas.Add(m);
        }

        var imp = (TextureImporter)AssetImporter.GetAtPath(dst);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 32f;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.spritesheet = metas.ToArray();
        imp.SaveAndReimport();

        var sprites = AssetDatabase.LoadAllAssetsAtPath(dst).OfType<Sprite>().OrderBy(s => Num(s.name)).ToArray();
        log.Add(dstName + ": " + sprites.Length + " frames");
        return sprites;
    }

    public static string Run()
    {
        var log = new List<string>();

        var slabFrames = Slice(Env, "elusiveplatform", "slab", 37, log);
        var dustSmall = Slice(Vfx + "wallCrumble_dust_small.png", "wallCrumble_dust_small", "dustS", 8, log);
        var dustBig = Slice(Vfx + "wallCrumble_dust_big2.png", "wallCrumble_dust_big2", "dustB", 10, log);
        if (slabFrames.Length < 29) return string.Join("\n", log) + "\nnot enough slab frames, stopping";

        Sprite[] crack = slabFrames.Where(s => Num(s.name) <= 13).ToArray();
        Sprite[] brk = slabFrames.Where(s => Num(s.name) >= 14 && Num(s.name) <= 28).ToArray();

        var room = GameObject.Find("CollapseRoom");
        if (room == null) return string.Join("\n", log) + "\nno CollapseRoom in the open scene (open SampleScene first)";
        var floor = room.transform.Find("SlabFloor");
        if (floor == null) return string.Join("\n", log) + "\nno SlabFloor under CollapseRoom";

        // what the old slabs looked like: height of the top surface, left and right ends, and their tuning
        float topY = -2.25f, minX = 31f, maxX = 49f;
        float standTime = 0.9f, shakeTime = 0.55f, shakeAmount = 0.05f;
        var old = new List<Transform>();
        foreach (Transform c in floor) old.Add(c);
        if (old.Count > 0)
        {
            minX = float.MaxValue; maxX = float.MinValue;
            foreach (var t in old)
            {
                var bc = t.GetComponent<BoxCollider2D>();
                var cs = t.GetComponent<CrumbleSlab>();
                if (bc != null)
                {
                    Bounds b = bc.bounds;
                    topY = b.max.y;
                    minX = Mathf.Min(minX, b.min.x);
                    maxX = Mathf.Max(maxX, b.max.x);
                }
                if (cs != null) { standTime = cs.standTime; shakeTime = cs.shakeTime; shakeAmount = cs.shakeAmount; }
            }
        }
        foreach (var t in old) Object.DestroyImmediate(t.gameObject);

        int n = Mathf.Max(1, Mathf.RoundToInt((maxX - minX) / SlabWidth));
        float step = (maxX - minX) / n;
        int ground = LayerMask.NameToLayer("Ground");
        var made = new List<CrumbleSlab>();
        for (int i = 0; i < n; i++)
        {
            float cx = minX + step * (i + 0.5f);
            var go = new GameObject("Slab_" + i);
            go.transform.SetParent(floor, false);
            go.transform.position = new Vector3(cx, topY, 0f);
            go.layer = ground;
            var bc = go.AddComponent<BoxCollider2D>();
            bc.size = new Vector2(step, SlabThickness);
            bc.offset = new Vector2(0f, -SlabThickness * 0.5f);

            var art = new GameObject("Art");
            art.transform.SetParent(go.transform, false);
            art.transform.position = new Vector3(cx, topY - ArtBelowTop, 0f);
            art.transform.localScale = new Vector3((step / 2.06f) * (i % 2 == 0 ? 1f : -1f), 1f, 1f);
            var sr = art.AddComponent<SpriteRenderer>();
            sr.sprite = crack[0];
            sr.sortingOrder = -4;

            var cs = go.AddComponent<CrumbleSlab>();
            cs.standTime = standTime;
            cs.shakeTime = shakeTime;
            cs.shakeAmount = shakeAmount;
            cs.crackFrames = crack;
            cs.breakFrames = brk;
            cs.breakFps = 14f;
            cs.breakInPlace = true;
            cs.dustSmallFrames = dustSmall;
            cs.dustBigFrames = dustBig;
            cs.dustFps = 16f;
            made.Add(cs);
        }

        var collapse = room.GetComponent<CollapseRoom>();
        if (collapse != null)
        {
            var so = new SerializedObject(collapse);
            var arr = so.FindProperty("slabs");
            arr.arraySize = made.Count;
            for (int i = 0; i < made.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = made[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        else log.Add("CollapseRoom component not found: slabs not linked");

        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.Add("slabs replaced: " + made.Count + " elusive-platform slabs, top y " + topY.ToString("F2") + ", x " + minX.ToString("F1") + " to " + maxX.ToString("F1")
            + ", " + crack.Length + " crack frames, " + brk.Length + " break frames");
        return string.Join("\n", log);
    }

    [MenuItem("Tools/Bosses/Radames/Replace Collapse Room Slabs (elusive platform)")]
    public static void RunMenu() { Debug.Log(Run()); }
}
#endif
