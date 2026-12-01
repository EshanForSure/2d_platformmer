#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Cuts Blasphemous 2 sheets into pieces (from the game's own per-piece json files) so the tutorial map can be built
// from real assets.
//   SliceMain()    -> the "Starting Zone" room sheet (floors, platforms, stairs, walls, statues ...), pieces by name.
//   SliceFrames()  -> a prop / trap / door animation sheet, frames ordered by their <name>_<n>.json index.
public static class TutorialSlicer
{
    public const string Src = "Assets/Export/blasphemos/Assets/#Art/Sprites/scenes/Starting Zone/";
    public const string SpriteRoot = "Assets/Export/blasphemos/Assets/#Art/Sprites/";
    public const string OutDir = "Assets/Tutorial/Art";
    public const string PropDir = "Assets/Tutorial/Art/Props";

    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    static readonly Regex PivotRx = new Regex("\"m_Pivot\":\\s*\\{\\s*\"m_X\":\\s*([-\\d.eE+]+),\\s*\"m_Y\":\\s*([-\\d.eE+]+)");

    static readonly Regex RectRx = new Regex("\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([\\d.]+),\\s*\"m_Width\":\\s*([\\d.]+),\\s*\"m_X\":\\s*([\\d.]+),\\s*\"m_Y\":\\s*([\\d.]+)");

    static void Configure(string outPath, List<SpriteMetaData> metas)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 32f;
        imp.filterMode = FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        imp.spritesheet = metas.ToArray();
        imp.SaveAndReimport();
    }

    // Slices one sheet; "pick" chooses which json pieces belong to it.
    public static Dictionary<string, Sprite> Slice(string sheet, System.Func<string, bool> pick, List<string> log)
    {
        var result = new Dictionary<string, Sprite>();
        Directory.CreateDirectory(OutDir);
        string src = Src + sheet + ".png";
        if (!File.Exists(src)) { log.Add("MISSING " + src); return result; }
        string outPath = OutDir + "/" + sheet + ".png";
        File.Copy(src, outPath, true);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        var metas = new List<SpriteMetaData>();
        foreach (string jf in Directory.GetFiles(Src, "*.json"))
        {
            string nm = Path.GetFileNameWithoutExtension(jf);
            if (!pick(nm)) continue;
            Match r = RectRx.Match(File.ReadAllText(jf));
            if (!r.Success) continue;
            metas.Add(new SpriteMetaData
            {
                name = nm,
                rect = new Rect(F(r.Groups[3].Value), F(r.Groups[4].Value), F(r.Groups[2].Value), F(r.Groups[1].Value)),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, 0.5f),
            });
        }
        Configure(outPath, metas);

        foreach (var sp in AssetDatabase.LoadAllAssetsAtPath(outPath).OfType<Sprite>()) result[sp.name] = sp;
        log.Add(sheet + ": " + metas.Count + " pieces");
        return result;
    }

    public static Dictionary<string, Sprite> SliceMain(List<string> log)
    {
        return Slice("starting_zone_spritesheet",
            nm => !nm.StartsWith("starting_zone_boss") && !nm.StartsWith("starting_zone_coffin") && !nm.StartsWith("weapon_selection")
                  && !nm.StartsWith("wapon_selection") && nm != "starting_zone_transition_z0106_wall", log);
    }

    // Slices an animation sheet whose frames are described by "<sheetName>_<n>.json" next to the png (or a single
    // "<sheetName>.json"). srcPng is relative to SpriteRoot, e.g. "Breakables/breakableBarrel01.png".
    // Frames come back ordered by n and are named "<outName>_<n>"; pivots are centred.
    public static List<Sprite> SliceFrames(string srcPng, string outName, List<string> log)
    {
        var frames = new List<Sprite>();
        string src = SpriteRoot + srcPng;
        if (!File.Exists(src)) { log.Add("MISSING " + src); return frames; }
        Directory.CreateDirectory(PropDir);
        string outPath = PropDir + "/" + outName + ".png";
        File.Copy(src, outPath, true);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        string dir = Path.GetDirectoryName(src).Replace('\\', '/');
        string bas = Path.GetFileNameWithoutExtension(src);
        var rx = new Regex("^" + Regex.Escape(bas) + "_(\\d+)$");
        var found = new List<KeyValuePair<int, string>>();
        foreach (string jf in Directory.GetFiles(dir, "*.json"))
        {
            string nm = Path.GetFileNameWithoutExtension(jf);
            Match m = rx.Match(nm);
            if (m.Success) found.Add(new KeyValuePair<int, string>(int.Parse(m.Groups[1].Value), jf));
        }
        if (found.Count == 0 && File.Exists(dir + "/" + bas + ".json")) found.Add(new KeyValuePair<int, string>(0, dir + "/" + bas + ".json"));
        found.Sort((a, b) => a.Key.CompareTo(b.Key));

        var metas = new List<SpriteMetaData>();
        foreach (var kv in found)
        {
            string txt = File.ReadAllText(kv.Value);
            Match r = RectRx.Match(txt);
            if (!r.Success) continue;
            // frames are trimmed, so keep the game's own pivot or the animation jitters
            Match pv = PivotRx.Match(txt);
            Vector2 pivot = pv.Success ? new Vector2(F(pv.Groups[1].Value), F(pv.Groups[2].Value)) : new Vector2(0.5f, 0.5f);
            metas.Add(new SpriteMetaData
            {
                name = outName + "_" + kv.Key,
                rect = new Rect(F(r.Groups[3].Value), F(r.Groups[4].Value), F(r.Groups[2].Value), F(r.Groups[1].Value)),
                alignment = (int)SpriteAlignment.Custom,
                pivot = pivot,
            });
        }
        Configure(outPath, metas);

        var all = AssetDatabase.LoadAllAssetsAtPath(outPath).OfType<Sprite>().ToDictionary(s => s.name, s => s);
        foreach (var md in metas) { Sprite sp; if (all.TryGetValue(md.name, out sp)) frames.Add(sp); }
        log.Add(outName + ": " + frames.Count + " frames");
        return frames;
    }
}
#endif
