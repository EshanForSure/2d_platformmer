#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds the Flagellant enemy from the game's exported sheets (Assets/Export/blasphemos):
// cuts every animation into frames using its json data (feet as origin, 32 px per unit like the Penitent),
// makes Assets/Enemies/Flagellant/Flagellant.prefab and puts one in the open scene ahead of the player.
// Menu: Tools > Enemies > Build Flagellant
public static class FlagellantBuilder
{
    private const string JsonDir = "Assets/Export/blasphemos/Assets/Sprite/";
    private const string PngDir = "Assets/Export/blasphemos/Assets/Texture2D/";
    private const string OutDir = "Assets/Enemies/Flagellant";
    private const string BakedDir = OutDir + "/Baked";
    private const string PrefabPath = OutDir + "/Flagellant.prefab";

    // field on FlagellantEnemy -> sheet
    private static readonly (string field, string sheet)[] Anims =
    {
        ("idle", "flagellant_idle_anim"),
        ("walk", "flagellant_walk_anim"),
        ("run", "flagellant_running_anim"),
        ("lightAttack", "flagellant_attack_anim"),
        ("heavyAttack", "flagellant_hard_attack_anim"),
        ("hurt", "flagellant_hurt_anim"),
        ("death", "flagellant_dead_anim"),
    };

    [MenuItem("Tools/Enemies/Build Flagellant")]
    public static void BuildFromMenu()
    {
        Debug.Log("Flagellant:\n" + Build(true));
    }

    public static string Build(bool placeInScene)
    {
        var log = new List<string>();
        Directory.CreateDirectory(BakedDir);

        var go = new GameObject("Flagellant");
        try
        {
            var sr = go.AddComponent<SpriteRenderer>();
            var player = Object.FindFirstObjectByType<PlayerController>();
            var psr = player != null ? player.GetComponent<SpriteRenderer>() : null;
            if (psr != null)
            {
                sr.sharedMaterial = psr.sharedMaterial;   // same lit material as the Penitent
                sr.sortingLayerID = psr.sortingLayerID;
                sr.sortingOrder = psr.sortingOrder - 1;   // just behind the player
            }

            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 3f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var box = go.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.7f, 1.6f);
            box.offset = new Vector2(0f, 0.8f);
            var slippery = new PhysicsMaterial2D("FlagellantNoFriction") { friction = 0f, bounciness = 0f };
            string matPath = OutDir + "/FlagellantNoFriction.physicsMaterial2D";
            AssetDatabase.DeleteAsset(matPath);
            AssetDatabase.CreateAsset(slippery, matPath);
            box.sharedMaterial = slippery;

            go.AddComponent<AudioSource>().playOnAwake = false;
            var enemy = go.AddComponent<FlagellantEnemy>();
            var so = new SerializedObject(enemy);

            foreach (var (field, sheet) in Anims)
            {
                Sprite[] frames = Slice(sheet, log);
                // The exported death sheet ends with a copy of the standing pose (it loops back to frame 0).
                // Drop it so the body stays lying on the ground after the fall.
                if (field == "death" && frames.Length > 1 && frames[frames.Length - 1].rect.size == frames[0].rect.size)
                    frames = frames.Take(frames.Length - 1).ToArray();
                SerializedProperty arr = so.FindProperty(field).FindPropertyRelative("frames");
                arr.arraySize = frames.Length;
                for (int i = 0; i < frames.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
                log.Add(field + ": " + frames.Length + " frames from " + sheet);
                if (field == "idle" && frames.Length > 0) sr.sprite = frames[0];
            }

            SetClips(so, "whipSounds", "Assets/Audio/Sfx/sword_2.ogg", "Assets/Audio/Sfx/sword_4.ogg");
            SetClip(so, "heavySound", "Assets/Audio/Sfx/hero_nail_art_great_slash.ogg");
            SetClips(so, "hurtSounds", "Assets/Audio/Sfx/enemy_damage.ogg");
            SetClip(so, "deathSound", "Assets/Audio/Sfx/enemy_damage.ogg");
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            log.Add("Prefab saved: " + PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        if (placeInScene)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var existing = GameObject.Find("Flagellant");
            Vector3 pos;
            if (existing != null)
            {
                pos = existing.transform.position;
                Object.DestroyImmediate(existing);
            }
            else
            {
                var player = Object.FindFirstObjectByType<PlayerController>();
                pos = (player != null ? player.transform.position : Vector3.zero) + new Vector3(16f, 1f, 0f);
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.position = pos;
            Undo.RegisterCreatedObjectUndo(inst, "Place Flagellant");
            EditorSceneManager.MarkSceneDirty(inst.scene);
            EditorSceneManager.SaveScene(inst.scene);
            log.Add("Placed in scene at " + pos + " (it snaps onto the ground when play starts).");
        }

        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }

    // Cuts one exported sheet into frames, in frame-number order (gaps in the numbering are skipped).
    private static Sprite[] Slice(string sheet, List<string> log)
    {
        string src = PngDir + sheet + ".png";
        if (!File.Exists(src))
        {
            log.Add("MISSING " + src);
            return new Sprite[0];
        }

        string outPath = BakedDir + "/" + sheet + ".png";
        File.Copy(src, outPath, true);   // a copy, so the exported original keeps its own import settings
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        var frames = new SortedDictionary<int, SpriteMetaData>();
        var re = new Regex("^" + Regex.Escape(sheet) + "_(\\d+)\\.json$");
        foreach (string jf in Directory.GetFiles(JsonDir, sheet + "_*.json"))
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
                name = sheet + "_" + idx.ToString("000"),
                rect = new Rect(F(r.Groups[3].Value), F(r.Groups[4].Value), F(r.Groups[2].Value), F(r.Groups[1].Value)),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(F(pv.Groups[1].Value), F(pv.Groups[2].Value)),
            };
        }

        var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 32f;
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
        return byIndex.Values.ToArray();
    }

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    private static void SetClip(SerializedObject so, string field, string path)
    {
        so.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    private static void SetClips(SerializedObject so, string field, params string[] paths)
    {
        var clips = paths.Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(c => c != null).ToArray();
        SerializedProperty arr = so.FindProperty(field);
        arr.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
    }
}
#endif
