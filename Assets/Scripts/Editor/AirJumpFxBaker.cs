#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Copies the game's own double-jump wind/dust sheets into Assets/Resources/AirJumpFx and slices them with the per-frame JSON data.
public static class AirJumpFxBaker
{
    const string Src = "Assets/Export/blasphemos/Assets/#Art/Sprites/_TEMP/VFXs/";
    const string Dst = "Assets/Resources/AirJumpFx/";
    static readonly string[] Sheets = { "airJumpSpiralDust", "TPO_doubleJumpSequenceRevamp2_fixedPointVFX" };

    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    public static string Bake()
    {
        var log = new StringBuilder();
        Directory.CreateDirectory(Dst);
        foreach (var name in Sheets)
        {
            string png = Dst + name + ".png";
            File.Copy(Src + name + ".png", png, true);
            AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceUpdate);

            var metas = new List<SpriteMetaData>();
            for (int i = 0; ; i++)
            {
                string jp = Src + name + "_" + i + ".json";
                if (!File.Exists(jp)) break;
                string j = File.ReadAllText(jp);
                // the sprite's own rect is the one that follows "m_Rect"
                var mr = Regex.Match(j, "\"m_Rect\"\\s*:\\s*\\{\\s*\"m_Height\"\\s*:\\s*([-\\d.]+),\\s*\"m_Width\"\\s*:\\s*([-\\d.]+),\\s*\"m_X\"\\s*:\\s*([-\\d.]+),\\s*\"m_Y\"\\s*:\\s*([-\\d.]+)");
                var mp = Regex.Match(j, "\"m_Pivot\"\\s*:\\s*\\{\\s*\"m_X\"\\s*:\\s*([-\\d.eE]+),\\s*\"m_Y\"\\s*:\\s*([-\\d.eE]+)");
                if (!mr.Success || !mp.Success) { log.AppendLine("bad json " + jp); continue; }
                metas.Add(new SpriteMetaData
                {
                    name = name + "_" + i.ToString("00"),
                    rect = new Rect(F(mr.Groups[3].Value), F(mr.Groups[4].Value), F(mr.Groups[2].Value), F(mr.Groups[1].Value)),
                    alignment = (int)SpriteAlignment.Custom,
                    pivot = new Vector2(F(mp.Groups[1].Value), F(mp.Groups[2].Value))
                });
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(png);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Multiple;
            imp.spritePixelsPerUnit = 32f;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
#pragma warning disable CS0618
            imp.spritesheet = metas.ToArray();
#pragma warning restore CS0618
            imp.SaveAndReimport();
            log.AppendLine(name + ": " + metas.Count + " frames");
        }
        return log.ToString();
    }

    // Lays the frames of one sheet out in a row so they can be looked at.
    public static string Preview(string sheet)
    {
        var old = GameObject.Find("__Prev"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("__Prev");
        var sprites = new List<Sprite>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Dst + sheet + ".png")) if (o is Sprite s) sprites.Add(s);
        sprites.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        int n = sprites.Count;
        int cols = Mathf.Min(8, n);
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject(sprites[i].name);
            go.transform.SetParent(root.transform);
            go.transform.position = new Vector3((i % cols) * 3f, -(i / cols) * 2.2f, 0);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprites[i]; sr.sortingOrder = 50;
            var m = new GameObject("c"); m.transform.SetParent(go.transform);
            var cross = m.AddComponent<SpriteRenderer>(); cross.sortingOrder = 49;
        }
        var cam = Camera.main;
        cam.orthographicSize = Mathf.Max(3f, ((n - 1) / cols + 1) * 1.3f);
        cam.transform.position = new Vector3((cols - 1) * 1.5f, -((n - 1) / cols) * 1.1f, -10);
        cam.backgroundColor = new Color(0.25f, 0.27f, 0.32f);
        return n + " frames";
    }
}
#endif
