#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Cuts every Eviterno (BS10) sheet into frames using its per-frame json files, and keeps the copies in
// Assets/Bosses/Eviterno/Baked so the exported originals keep their own import settings.
// Extras: other Blasphemous effect sheets (lightning, rocks, dust, sparks, blood, slashes...) baked the same
// way, some recoloured so they match Eviterno's red / cyan palette. They are all the game's own art.
public static class EviternoSlicer
{
    public const string SrcDir = "Assets/Export/blasphemos/Assets/#Art/Sprites/Bosses/BS10 Eviterno/";
    public const string SpritesRoot = "Assets/Export/blasphemos/Assets/#Art/Sprites/";
    public const string BakedDir = "Assets/Bosses/Eviterno/Baked";
    public const float Ppu = 32f;

    // clip name -> png file name (without extension). The json prefix is the same.
    public static readonly Dictionary<string, string> Sheets = new Dictionary<string, string>
    {
        // phase 1: the red-caped mage
        { "mIdle",        "BS10_EviternoMage_idle" },
        { "mHurt",        "BS10_EviternoMage_hurt" },
        { "mStagger",     "BS10_EviternoMage_stagger" },
        { "mIntro",       "BS10_EviternoMage_intro" },
        { "mAtk0102",     "BS10_EviternoMage_ATK01_02" },
        { "mAtk03",       "BS10_EviternoMage_ATK03" },
        { "bombSmall",    "BS10_EviternoMage_bombSmall" },
        { "bombBig",      "BS10_EviternoMage_bombBig" },
        { "bombExplosion","BS10_EviternoMage_bombExplosion" },
        { "mTele",        "BS10_EviternoMage_teleportVFX" },
        { "mTeleFront",   "BS10_EviternoMage_teleportVFX_front" },
        // phase 2: the swordsman
        { "sIdle",        "BS10_EviternoSword_idle" },
        { "sHurt",        "BS10_EviternoSword_hurt" },
        { "sAtk123",      "BS10_EviternoSword_ATK01_02_03" },
        { "sAtk45",       "BS10_EviternoSword_ATK04_05" },
        { "sPenitence",   "BS10_EviternoSword_5penitencias" },
        { "sWave",        "BS10_EviternoSword_waveVFX" },
        { "sAtk3Ant",     "BS10_EviternoSword_ATK03_anticipationVFX" },
        { "sAtk3Vfx1",    "BS10_EviternoSword_ATK03_attackVFX01" },
        { "sAtk3Vfx2",    "BS10_EviternoSword_ATK03_attackVFX02" },
        { "sAtk3Rec",     "BS10_EviternoSword_ATK03_recovery" },
        { "sSprintVfx",   "BS10_EviternoSword_sprintVFX" },
        { "sTele",        "BS10_EviternoSword_teleportVFX" },
        { "sTrail",       "BS10_EviternoSword_FKF_atk04_trail" },
        { "sParry",       "BS10_EviternoSword_parryReaction" },
        { "sCorpse",      "BS10_EviternoSword_corpse" },
        // shared
        { "transition",   "BS10_Eviterno_transition" },
        { "hitable",      "EviternoProjectilehitable-Sheet" },
        { "redEnergy",    "red_energy" },
    };

    public struct Extra
    {
        public string dir, file, recolor;
        public bool single;
        public Extra(string dir, string file, string recolor = null, bool single = false) { this.dir = dir; this.file = file; this.recolor = recolor; this.single = single; }
    }

    // clip name -> where the game keeps it, and how to recolour it (null = untouched).
    public static readonly Dictionary<string, Extra> Extras = new Dictionary<string, Extra>
    {
        { "fxBolt",      new Extra("_TEMP/VFXs", "lightningBolt_fxs") },
        { "fxPillar",    new Extra("_TEMP/VFXs", "lightningBolt_fxs", "white") },
        { "fxCrystal",   new Extra("Bosses/BS01 Radames", "BS01Radames_CristalPillar", "red") },
        { "fxRocks",     new Extra("Bosses/BS01 Radames", "RockRadames-Sheet") },
        { "fxDustBig",   new Extra("_TEMP/VFXs", "wallCrumble_dust_big") },
        { "fxDustSmall", new Extra("_TEMP/VFXs", "wallCrumble_dust_small") },
        { "fxSparks",    new Extra("_TEMP/VFXs", "groundSparks") },
        { "fxBlood",     new Extra("_TEMP/VFXs", "BloodSplattersV3") },
        { "fxHit",       new Extra("_TEMP/VFXs", "Slice_damage") },
        { "fxHitBig",    new Extra("_TEMP/VFXs", "Blunt_damageV2") },
        { "fxSlashCyan", new Extra("_TEMP/VFXs", "FireMoonSlashVFX", "cyan") },
        { "fxSlashRed",  new Extra("_TEMP/VFXs", "FireMoonSlashVFX", "red") },
        { "fxShock",     new Extra("ElementalVFX", "MEM201 Shockwave", "gray") },
        { "fxStreak",    new Extra("_TEMP/VFXs", "DashCounterSlashVFX") },
        { "fxCage",      new Extra("Environment/WingedTeleport", "wingedteleport_cage_front", null, true) },
    };

    public static IEnumerable<string> AllClipNames() { return Sheets.Keys.Concat(Extras.Keys); }

    private static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();

    public static Sprite[] Get(string clip, List<string> log = null)
    {
        if (cache.TryGetValue(clip, out var c) && c != null && c.Length > 0 && c[0] != null) return c;
        Sprite[] frames;
        if (Extras.TryGetValue(clip, out var ex))
            frames = ex.single ? SingleSprite(clip, ex, log) : Slice(ex.file, log, SpritesRoot + ex.dir + "/", ex.recolor, "x_" + clip);
        else
            frames = Slice(Sheets[clip], log);
        cache[clip] = frames;
        return frames;
    }

    public static void ClearCache() { cache.Clear(); }

    private static Color32 Recolor(string mode, Color32 p)
    {
        float l = Mathf.Clamp01((0.299f * p.r + 0.587f * p.g + 0.114f * p.b) / 255f * 1.25f);
        Color c;
        switch (mode)
        {
            case "red":
                c = l < 0.5f ? Color.Lerp(new Color(0.22f, 0f, 0.04f), new Color(1f, 0.12f, 0.2f), l / 0.5f)
                             : Color.Lerp(new Color(1f, 0.12f, 0.2f), new Color(1f, 0.93f, 0.93f), (l - 0.5f) / 0.5f);
                break;
            case "cyan":
                c = l < 0.5f ? Color.Lerp(new Color(0.05f, 0.18f, 0.32f), new Color(0.4f, 0.78f, 1f), l / 0.5f)
                             : Color.Lerp(new Color(0.4f, 0.78f, 1f), new Color(0.95f, 1f, 1f), (l - 0.5f) / 0.5f);
                break;
            case "white":
                c = Color.Lerp(new Color(0.9f, 0.45f, 0.5f), new Color(1f, 0.97f, 0.97f), l);
                break;
            default:
                float g = Mathf.Clamp01(l * 1.3f);
                c = new Color(g, g, g);
                break;
        }
        return new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), p.a);
    }

    private static void CopyOrRecolor(string src, string outPath, string recolor)
    {
        if (string.IsNullOrEmpty(recolor)) { File.Copy(src, outPath, true); return; }
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(src));
        var px = t.GetPixels32();
        for (int i = 0; i < px.Length; i++) if (px[i].a > 0) px[i] = Recolor(recolor, px[i]);
        t.SetPixels32(px);
        File.WriteAllBytes(outPath, t.EncodeToPNG());
        Object.DestroyImmediate(t);
    }

    private static Sprite[] SingleSprite(string clip, Extra ex, List<string> log)
    {
        Directory.CreateDirectory(BakedDir);
        string src = SpritesRoot + ex.dir + "/" + ex.file + ".png";
        if (!File.Exists(src)) { log?.Add("MISSING " + src); return new Sprite[0]; }
        string outPath = BakedDir + "/x_" + clip + ".png";
        CopyOrRecolor(src, outPath, ex.recolor);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = Ppu;
        var ts = new TextureImporterSettings(); imp.ReadTextureSettings(ts); ts.spriteAlignment = (int)SpriteAlignment.BottomCenter; imp.SetTextureSettings(ts);
        imp.filterMode = FilterMode.Point;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        imp.SaveAndReimport();
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>(outPath);
        log?.Add(clip + ": single sprite " + (sp != null));
        return sp != null ? new[] { sp } : new Sprite[0];
    }

    public static Sprite[] Slice(string name, List<string> log, string srcDir = null, string recolor = null, string outName = null)
    {
        srcDir = srcDir ?? SrcDir;
        Directory.CreateDirectory(BakedDir);
        string src = srcDir + name + ".png";
        if (!File.Exists(src))
        {
            log?.Add("MISSING " + src);
            return new Sprite[0];
        }

        string safe = (outName ?? name).Replace("(", "").Replace(")", "").Replace(" ", "_");
        string outPath = BakedDir + "/" + safe + ".png";
        CopyOrRecolor(src, outPath, recolor);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        var frames = new SortedDictionary<int, SpriteMetaData>();
        var re = new Regex("^" + Regex.Escape(name) + "_(\\d+)\\.json$");
        foreach (string jf in Directory.GetFiles(srcDir, name + "_*.json"))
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
        imp.filterMode = FilterMode.Point;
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
        log?.Add(safe + ": " + byIndex.Count + " frames");
        return byIndex.Values.ToArray();
    }

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    [MenuItem("Tools/Bosses/Eviterno/Slice All Sheets")]
    public static void SliceAllMenu() { Debug.Log("Eviterno slice:\n" + SliceAll()); }

    public static string SliceAll()
    {
        var log = new List<string>();
        ClearCache();
        foreach (var k in AllClipNames()) Get(k, log);
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }
}
#endif
