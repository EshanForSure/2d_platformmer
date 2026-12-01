#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Cuts every Great Preceptor Radamés sheet (Assets/Export/.../Bosses/BS01 Radames) into frames using its json data
// and keeps the copies in Assets/Bosses/Radames/Baked, so the exported originals keep their own import settings.
public static class RadamesSlicer
{
    public const string SrcDir = "Assets/Export/blasphemos/Assets/#Art/Sprites/Bosses/BS01 Radames/";
    public const string BakedDir = "Assets/Bosses/Radames/Baked";
    public const float Ppu = 32f;

    // clip name -> (png file name without extension, json prefix)
    public static readonly Dictionary<string, (string png, string json)> Sheets = new Dictionary<string, (string, string)>
    {
        { "intro",        ("BS01Radames-intro", "BS01Radames-intro") },
        { "idle",         ("BS01Radames_idle", "BS01Radames_idle") },
        { "idle2",        ("BS01Radames_idle2", "BS01Radames_idle2") },
        { "walk",         ("BS01Radames_walk", "BS01Radames_walk") },
        { "walk2",        ("BS01Radames_walk2", "BS01Radames_walk2") },
        { "turn",         ("BS01Radames_turnarround", "BS01Radames_turnarround") },
        { "turn2",        ("BS01Radames_turnarround2", "BS01Radames_turnarround2") },
        { "turnFkf",      ("BS01Radames_Turnarround(FKF)", "BS01Radames_Turnarround(FKF)") },
        { "melee",        ("BS01Radames_melee", "BS01Radames_melee") },
        { "melee2",       ("BS01Radames_melee2", "BS01Radames_melee2") },
        { "attack01",     ("BS01Radames_Attack01", "BS01Radames_Attack01(FKF)") },
        { "attack02",     ("BS01Radames_attack02(FKF)-Sheet", "BS01Radames_attack02(FKF)-Sheet") },
        { "buried",       ("BS01Radames_attack02_Buried(FKF)-Sheet", "BS01Radames_attack02_Buried(FKF)-Sheet") },
        { "lowmelee",     ("BS01Radames_lowmelee", "BS01Radames_lowmelee") },
        { "cast1",        ("BS01Radames_cast1", "BS01Radames_cast1") },
        { "cast2",        ("BS01Radames_cast2", "BS01Radames_cast2") },
        { "charge",       ("BS01Radames_charge", "BS01Radames_charge") },
        { "charge2",      ("BS01Radames_charge2", "BS01Radames_charge2") },
        { "phaseChange",  ("BS01Radames_fasechange", "BS01Radames_fasechange") },
        { "phaseChange2", ("BS01Radames_fasechange2", "BS01Radames_fasechange2") },
        { "death",        ("BS01Radames_death", "BS01Radames_death") },
        { "anticipation", ("BS01Radames_anticipationeffectt", "BS01Radames_anticipationeffectt") },
        { "pillar",       ("BS01Radames_CristalPillar", "BS01Radames_CristalPillar") },
        { "crystalProj",  ("cristalprojectile-Sheet", "cristalprojectile-Sheet") },
        { "crystalWall",  ("cristalprojectileWall-Sheet", "cristalprojectileWall-Sheet") },
        { "guilt",        ("Guiltproyectile-Sheet", "Guiltproyectile-Sheet") },
        { "rock",         ("RockRadames-Sheet", "RockRadames-Sheet") },
    };

    private static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();

    public static Sprite[] Get(string clip, List<string> log = null)
    {
        if (cache.TryGetValue(clip, out var c) && c != null && c.Length > 0 && c[0] != null) return c;
        var (png, json) = Sheets[clip];
        var frames = Slice(png, json, log);
        cache[clip] = frames;
        return frames;
    }

    public static void ClearCache() { cache.Clear(); }

    public static Sprite[] Slice(string png, string jsonPrefix, List<string> log)
    {
        Directory.CreateDirectory(BakedDir);
        string src = SrcDir + png + ".png";
        if (!File.Exists(src))
        {
            log?.Add("MISSING " + src);
            return new Sprite[0];
        }

        string safe = png.Replace("(", "").Replace(")", "").Replace(" ", "_");
        string outPath = BakedDir + "/" + safe + ".png";
        File.Copy(src, outPath, true);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        var frames = new SortedDictionary<int, SpriteMetaData>();
        var re = new Regex("^" + Regex.Escape(jsonPrefix) + "_(\\d+)\\.json$");
        foreach (string jf in Directory.GetFiles(SrcDir, jsonPrefix + "_*.json"))
        {
            Match mm = re.Match(Path.GetFileName(jf));
            if (!mm.Success) continue;
            string json = File.ReadAllText(jf);
            Match r = Regex.Match(json, "\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([\\d.]+),\\s*\"m_Width\":\\s*([\\d.]+),\\s*\"m_X\":\\s*([\\d.]+),\\s*\"m_Y\":\\s*([\\d.]+)");
            Match pv = Regex.Match(json, "\"m_Pivot\":\\s*\\{\\s*\"m_X\":\\s*(-?[\\d.eE+-]+),\\s*\"m_Y\":\\s*(-?[\\d.eE+-]+)");
            if (!r.Success || !pv.Success) continue;
            int idx = int.Parse(mm.Groups[1].Value);
            frames[idx] = new SpriteMetaData
            {
                name = safe + "_" + idx.ToString("000"),
                rect = new Rect(F(r.Groups[3].Value), F(r.Groups[4].Value), F(r.Groups[2].Value), F(r.Groups[1].Value)),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(F(pv.Groups[1].Value), F(pv.Groups[2].Value)),
            };
        }

        var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = Ppu;
        imp.filterMode = FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        imp.spritesheet = frames.Values.ToArray();
        imp.SaveAndReimport();

        var byIndex = new SortedDictionary<int, Sprite>();
        foreach (Sprite sp in AssetDatabase.LoadAllAssetsAtPath(outPath).OfType<Sprite>())
        {
            Match mm = Regex.Match(sp.name, "_(\\d+)$");
            if (mm.Success) byIndex[int.Parse(mm.Groups[1].Value)] = sp;
        }
        log?.Add(jsonPrefix + ": " + byIndex.Count + " frames");
        return byIndex.Values.ToArray();
    }

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    [MenuItem("Tools/Bosses/Radames/Slice All Sheets")]
    public static void SliceAllMenu()
    {
        var log = new List<string>();
        ClearCache();
        foreach (var k in Sheets.Keys) Get(k, log);
        AssetDatabase.SaveAssets();
        Debug.Log("Radames slice:\n" + string.Join("\n", log));
    }

    public static string SliceAll()
    {
        var log = new List<string>();
        ClearCache();
        foreach (var k in Sheets.Keys) Get(k, log);
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }
}
#endif
