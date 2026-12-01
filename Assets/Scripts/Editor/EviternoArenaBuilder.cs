#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds Eviterno's boss room (Blasphemous 2 "Final Ascension") from the game's own room sheets.
//   Build()      -> Assets/Scenes/EviternoArena.unity : the arena on its own (quick test scene).
//   BuildZone()  -> Assets/Scenes/SampleScene.unity   : the real thing. A long crypt pathway and Eviterno's arena to the
//                   right of the Radames arena, on the upper level, wired together by EviternoZone.
// Both rebuild from scratch every time they run, so they are safe to re-run after editing this file.
public static class EviternoArenaBuilder
{
    const string RoomSrc = "Assets/Export/blasphemos/Assets/#Art/Sprites/scenes/Final Ascension/";
    const string OutDir = "Assets/Bosses/Eviterno/Arena";
    const string ScenePath = "Assets/Scenes/EviternoArena.unity";
    const string TemplateScene = "Assets/Scenes/RadamesArena.unity";
    const string SamplePath = "Assets/Scenes/SampleScene.unity";
    const string RadamesArtDir = "Assets/Bosses/Radames/Arena/";
    const float GroundY = -2.25f;
    const float CamY = 2.6f;

    // --- where Eviterno's section sits in SampleScene (world units) ---
    // The Radames arena is at x 28..52 and y -17.25 (deep below the surface). Eviterno's section is to its right,
    // on the upper level: same floor height as the surface level, arena centre x = 126 (spans 114..138).
    const float ZoneFloorY = -2.25f;
    const float ZoneArenaX = 134f;
    const float PathX0 = 49.1f;       // left end of the pathway (invisible wall + camera edge)
    const float PathStartX = 51f;   // where the player appears after the Radames portal
    const float RadamesFloorY = -17.25f;

    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    // Cuts the named room pieces of one sheet out of its per-piece json files.
    static void SliceSheet(string sheet, System.Func<string, bool> pick, Dictionary<string, Sprite> into, List<string> log)
    {
        Directory.CreateDirectory(OutDir);
        string src = RoomSrc + sheet + ".png";
        if (!File.Exists(src)) { log.Add("MISSING " + src); return; }
        string outPath = OutDir + "/" + sheet + ".png";
        File.Copy(src, outPath, true);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        var metas = new List<SpriteMetaData>();
        foreach (string jf in Directory.GetFiles(RoomSrc, "eviterno_room*.json"))
        {
            string nm = Path.GetFileNameWithoutExtension(jf);
            if (!pick(nm)) continue;
            string json = File.ReadAllText(jf);
            Match r = Regex.Match(json, "\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([\\d.]+),\\s*\"m_Width\":\\s*([\\d.]+),\\s*\"m_X\":\\s*([\\d.]+),\\s*\"m_Y\":\\s*([\\d.]+)");
            if (!r.Success) continue;
            metas.Add(new SpriteMetaData
            {
                name = nm,
                rect = new Rect(F(r.Groups[3].Value), F(r.Groups[4].Value), F(r.Groups[2].Value), F(r.Groups[1].Value)),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, 0.5f),
            });
        }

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

        foreach (var sp in AssetDatabase.LoadAllAssetsAtPath(outPath).OfType<Sprite>()) into[sp.name] = sp;
        log.Add(sheet + ": " + metas.Count + " pieces");
    }

    static Dictionary<string, Sprite> LoadRoom(List<string> log)
    {
        var room = new Dictionary<string, Sprite>();
        SliceSheet("eviterno_room_spritesheet", nm => !nm.StartsWith("eviterno_room_phase2") && nm != "eviterno_room_floor", room, log);
        SliceSheet("eviterno_room_phase2_spritesheet", nm => nm.StartsWith("eviterno_room_phase2"), room, log);
        EviternoSlicer.ClearCache();
        return room;
    }

    static void RemoveRoot(string n)
    {
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (go != null && go.transform.parent == null && go.name == n) Object.DestroyImmediate(go);
    }

    static SpriteRenderer PutSprite(Dictionary<string, Sprite> room, List<string> log, Transform root, List<SpriteRenderer> layer,
        string key, string objName, float x, float y, int order, bool flip = false, float scale = 1f, Color? tint = null)
    {
        Sprite sp;
        if (!room.TryGetValue(key, out sp)) { log.Add("missing piece " + key); return null; }
        var go = new GameObject(objName);
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(x, y, 0f);
        go.transform.localScale = new Vector3(flip ? -scale : scale, scale, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp;
        sr.sortingOrder = order;
        if (tint.HasValue) sr.color = tint.Value;
        if (layer != null) layer.Add(sr);
        return sr;
    }

    // The two looks of the arena itself, centred on x = ox with the floor surface at y = gy.
    static void ArenaLayout(Dictionary<string, Sprite> room, List<string> log, Transform root, float ox, float gy,
        List<SpriteRenderer> crypt, List<SpriteRenderer> vortex)
    {
        float camY = gy + 4.85f;
        SpriteRenderer Put(List<SpriteRenderer> l, string k, string n, float x, float y, int o, bool f = false, float s = 1f, Color? t = null)
        { return PutSprite(room, log, root, l, k, n, ox + x, y, o, f, s, t); }
        var dim = new Color(0.5f, 0.47f, 0.47f, 1f);

        // ---- phase 1: the crypt
        for (int i = 0; i < 2; i++)
            Put(crypt, "eviterno_room_bg_1", "Crypt_Wall_" + i, i == 0 ? -8f : 8f, camY, -100, i == 1);
        for (int i = 0; i < 2; i++)
            Put(crypt, "eviterno_room_bg_2", "Crypt_Stacks_" + i, i == 0 ? -6.5f : 6.5f, gy + 2.7f, -90, i == 1);
        Put(crypt, "eviterno_room_martyr_1", "Martyr_1", -8.5f, camY + 6.6f + 4.35f - 1.4f, -80, false, 1f, dim);
        Put(crypt, "eviterno_room_martyr_2", "Martyr_2", 0.5f, camY + 6.6f + 3.3f - 0.8f, -80, false, 1f, dim);
        Put(crypt, "eviterno_room_martyr_4", "Martyr_4", 9.0f, camY + 6.6f + 3.05f - 0.6f, -80, false, 1f, dim);
        Put(crypt, "eviterno_room_entrance", "Entrance", -11.0f, camY, -70);
        Put(crypt, "eviterno_room_tombs", "Tombs", -2.0f, gy + 0.72f, -60);
        Put(crypt, "eviterno_room_throne", "Throne", 6.4f, gy + 1.32f, -50);
        for (int i = 0; i < 3; i++)
            Put(crypt, "eviterno_room_floor_0", "Crypt_Floor_" + i, -12f + i * 12f, gy - 1.155f, -5, i == 1);

        // ---- phase 2: the vortex
        Put(vortex, "eviterno_room_phase2_sky", "Vortex_Sky", 0f, camY + 0.2f, -100, false, 1.2f);
        for (int i = 0; i < 3; i++)
            Put(vortex, "eviterno_room_phase2_bg_1", "Vortex_Ruins_" + i, -8.4f + i * 8.4f, gy + 1.9f, -90, i == 1);
        Put(vortex, "eviterno_room_phase2_bg_2", "Vortex_Tombs_0", -5.5f, gy + 2.1f, -88);
        Put(vortex, "eviterno_room_phase2_bg_2", "Vortex_Tombs_1", 3.0f, gy + 2.1f, -88, true);
        Put(vortex, "eviterno_room_phase2_bg_2", "Vortex_Tombs_2", 10.0f, gy + 2.1f, -88);
        Put(vortex, "eviterno_room_phase2_throne", "Throne_Vortex", 6.4f, gy + 1.32f, -49);
        for (int i = 0; i < 3; i++)
            Put(vortex, "eviterno_room_phase2_floor", "Vortex_Floor_" + i, -12f + i * 12f, gy - 1.155f, -4, i == 1);
    }

    // The long crypt corridor leading to the arena door: wall, candle-lit stacks, tombs, hanging martyrs, cobbled floor.
    // Runs from x0 to x1 (x1 = the arena's left edge, where the arena's own floor and walls take over).
    static void PathwayLayout(Dictionary<string, Sprite> room, List<string> log, Transform root, float x0, float x1, float gy)
    {
        float camY = gy + 4.85f;
        var dim = new Color(0.5f, 0.47f, 0.47f, 1f);
        SpriteRenderer Put(string k, string n, float x, float y, int o, bool f = false, Color? t = null)
        { return PutSprite(room, log, root, null, k, n, x, y, o, f, 1f, t); }

        int i = 0;
        for (float x = x0 + 6f; x < x1 + 10f; x += 16f, i++) Put("eviterno_room_bg_1", "Path_Wall_" + i, x, camY, -100, i % 2 == 1);
        i = 0;
        for (float x = x0 + 6.5f; x < x1 + 6f; x += 13f, i++) Put("eviterno_room_bg_2", "Path_Stacks_" + i, x, gy + 2.7f, -90, i % 2 == 1);
        i = 0;
        for (float x = x0 + 10f; x < x1 - 4f; x += 16f, i++) Put("eviterno_room_tombs", "Path_Tombs_" + i, x, gy + 0.72f, -60, i % 2 == 1);
        string[] mk = { "eviterno_room_martyr_1", "eviterno_room_martyr_2", "eviterno_room_martyr_4", "eviterno_room_martyr_1" };
        float[] mh = { 4.35f, 3.3f, 3.05f, 4.35f };
        i = 0;
        for (float x = x0 + 10f; x < x1 - 4f; x += 14f, i++)
            Put(mk[i % 4], "Path_Martyr_" + i, x, camY + 6.6f + mh[i % 4] - 2.2f, -80, i % 2 == 1, dim);
        Put("eviterno_room_entrance", "Path_Start", x0 + 0.7f, camY, -70);
        i = 0;
        for (float x = x0 + 6f; x < x1 + 6f; x += 12f, i++) Put("eviterno_room_floor_0", "Path_Floor_" + i, x, gy - 1.155f, -5, i % 2 == 1);
    }

    static void SetCameraLimits(Camera cam, float minX, float maxX, float minY)
    {
        var follow = cam.GetComponent<CameraFollow>();
        if (follow == null) return;
        var so = new SerializedObject(follow);
        so.FindProperty("levelMinX").floatValue = minX;
        so.FindProperty("levelMaxX").floatValue = maxX;
        so.FindProperty("levelMinY").floatValue = minY;
        so.FindProperty("lookAheadDistance").floatValue = 0f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static EviternoBoss MakeBoss(Transform parent, EviternoArena arena, float ax, float gy, List<string> log)
    {
        var boss = new GameObject("Eviterno");
        if (parent != null) boss.transform.SetParent(parent, true);
        boss.transform.position = new Vector3(ax + 6.4f + 0.64f, gy + 0.27f, 0f);   // seated on the throne (EviternoBoss re-aligns itself at Start)
        boss.AddComponent<Rigidbody2D>();
        boss.AddComponent<BoxCollider2D>();
        boss.AddComponent<SpriteRenderer>();
        var eb = boss.AddComponent<EviternoBoss>();
        var clips = new List<EviternoBoss.Clip>();
        foreach (var k in EviternoSlicer.AllClipNames())
            clips.Add(new EviternoBoss.Clip { name = k, frames = EviternoSlicer.Get(k, log) });
        eb.clips = clips.ToArray();
        eb.arena = arena;
        eb.groundY = gy;
        eb.arenaMinX = ax - 11.6f;
        eb.arenaMaxX = ax + 11.6f;
        eb.ceilingY = gy + 13.25f;
        return eb;
    }

    static GameObject MakeCollider(string name, Transform parent, Vector3 pos, Vector2 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.layer = LayerMask.NameToLayer("Ground");
        go.AddComponent<BoxCollider2D>().size = size;
        return go;
    }

    // ================================================================== standalone test scene
    public static string Build()
    {
        var log = new List<string>();

        if (!File.Exists(ScenePath))
        {
            if (!AssetDatabase.CopyAsset(TemplateScene, ScenePath)) return "could not copy " + TemplateScene;
        }
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        foreach (var n in new[] { "Level", "LevelGenerator", "Flagellant", "__RadamesPreview", "__Prev", "__SheetPreview",
                                  "Arena", "Radames", "EviternoArena", "Eviterno", "BossArena", "BossEntrance", "CollapseRoom", "__IntroPreview" })
            RemoveRoot(n);

        var room = LoadRoom(log);
        var root = new GameObject("EviternoArena").transform;
        var crypt = new List<SpriteRenderer>();
        var vortex = new List<SpriteRenderer>();

        var cam = Camera.main;
        cam.orthographic = true;
        cam.orthographicSize = 6.6f;
        cam.transform.position = new Vector3(0f, CamY, -10f);
        cam.backgroundColor = new Color(0.012f, 0.012f, 0.016f);
        SetCameraLimits(cam, -12f, 12f, -4.0f);

        ArenaLayout(room, log, root, 0f, GroundY, crypt, vortex);

        var arena = root.gameObject.AddComponent<EviternoArena>();
        arena.cryptLayers = crypt.Where(s => s != null).ToArray();
        arena.vortexLayers = vortex.Where(s => s != null).ToArray();
        arena.floorLayers = new SpriteRenderer[0];
        arena.propLayers = new SpriteRenderer[0];
        arena.vortexSwirl = null;

        MakeCollider("Ground", root, new Vector3(0f, GroundY - 1.25f, 0f), new Vector2(36f, 2.5f));
        MakeCollider("Wall_L", root, new Vector3(-12.1f, 5f, 0f), new Vector2(1f, 30f));
        MakeCollider("Wall_R", root, new Vector3(12.1f, 5f, 0f), new Vector2(1f, 30f));

        var dustSprite = AssetDatabase.LoadAssetAtPath<Sprite>(RadamesArtDir + "arena_dust.png");
        var amb = new GameObject("Ambience").AddComponent<ArenaAmbience>();
        amb.transform.SetParent(root, false);
        amb.shafts = new SpriteRenderer[0];
        amb.baseAlpha = new float[0];
        amb.dustSprite = dustSprite;
        amb.areaMin = new Vector2(-12f, GroundY);
        amb.areaMax = new Vector2(12f, CamY + 6.6f);
        var vigSprite = AssetDatabase.LoadAssetAtPath<Sprite>(RadamesArtDir + "arena_vignette.png");
        if (vigSprite != null)
        {
            var v = new GameObject("Vignette");
            v.transform.SetParent(cam.transform, false);
            v.transform.localPosition = new Vector3(0f, 0f, 6f);
            v.transform.localScale = new Vector3(4.6f, 3.1f, 1f);
            var vsr = v.AddComponent<SpriteRenderer>();
            vsr.sprite = vigSprite;
            vsr.sortingOrder = 100;
        }

        var player = GameObject.Find("Player");
        if (player != null)
        {
            player.transform.position = new Vector3(-7.0f, GroundY + 0.05f, 0f);
            var prb = player.GetComponent<Rigidbody2D>();
            if (prb != null) prb.linearVelocity = Vector2.zero;
        }

        MakeBoss(null, arena, 0f, GroundY, log);

        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(active);
        EditorSceneManager.SaveScene(active);
        return string.Join("\n", log);
    }

    // ================================================================== the way out of the Radames arena
    // The Radames arena is a closed pit: its right wall (x 51.6..52.6) runs up to y=5 and the collapse room's slabs and wall
    // block the inside, so the climb goes up an open nook on the OUTSIDE of the right wall. Everything is cloned from the
    // arena's own ledge so the art matches. The player jumps 3.8 units (air jump +3.1), every step below is <= 2.75:
    //   Ledge_HighRight (top -10.1) -> P1 (-7.6) -> P2 (-4.8) -> pathway floor (-2.25, starts at x = PathX0)
    // A catch floor at -10.1 under P1/P2 stops falls from dropping out of the arena; Pit_Wall closes the nook on the right.
    // Until Radames dies the upper part of the arena wall (Wall_R_Upper) stays solid and the climb objects are switched off.
    static void BuildClimb(Transform parent, float gy, List<string> log, out GameObject climbRoot, out GameObject wallUpper)
    {
        climbRoot = new GameObject("ClimbExit");
        climbRoot.transform.SetParent(parent, false);
        wallUpper = null;

        var arenaT = GameObject.Find("/BossArena/Arena");
        var ledgeSrc = GameObject.Find("/BossArena/Arena/Platforms/Ledge_HighRight");
        var wallR = GameObject.Find("/BossArena/Arena/Wall_R");
        if (arenaT == null || ledgeSrc == null || wallR == null) { log.Add("climb: Radames arena objects not found"); return; }

        // The pathway now starts right where the slab floor ends (x = PathX0), so its floor is the lid of the pit's right side.
        // The arena's right wall therefore only needs to reach up to the underside of that floor, and it stays solid.
        var old = arenaT.transform.Find("Wall_R_Upper");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        const float wallX = 52.1f, wallBottom = -25f, wallSplit = -8.5f;
        float wallTop = gy - 2.55f;   // underside of the pathway floor
        var wc = wallR.GetComponent<BoxCollider2D>();
        Vector3 ls = wallR.transform.lossyScale;
        wc.size = new Vector2(1f / ls.x, (wallSplit - wallBottom) / ls.y);
        wc.offset = (Vector2)wallR.transform.InverseTransformPoint(new Vector3(wallX, (wallBottom + wallSplit) * 0.5f, 0f));
        var upper = new GameObject("Wall_R_Upper");
        upper.transform.SetParent(arenaT.transform, false);
        upper.transform.position = new Vector3(wallX, (wallSplit + wallTop) * 0.5f, 0f);
        upper.layer = wallR.layer;
        upper.AddComponent<BoxCollider2D>().size = new Vector2(1f, wallTop - wallSplit);

        var srcCol = ledgeSrc.GetComponent<BoxCollider2D>();
        Physics2D.SyncTransforms();

        Transform rootT = climbRoot.transform;
        Transform Ledge(string name, float centerX, float top, float scaleX)
        {
            var c = Object.Instantiate(ledgeSrc, rootT);
            c.name = name;
            c.SetActive(true);
            c.transform.localScale = new Vector3(ledgeSrc.transform.localScale.x * scaleX, ledgeSrc.transform.localScale.y, 1f);
            Physics2D.SyncTransforms();
            var cc = c.GetComponent<BoxCollider2D>();
            c.transform.position += new Vector3(centerX - cc.bounds.center.x, top - cc.bounds.max.y, 0f);
            Physics2D.SyncTransforms();
            return c.transform;
        }

        // Two one-way steps inside the pit, up through the gap the broken slabs leave, onto the start of the pathway floor:
        //   Ledge_HighRight (top -10.1) -> P1 (-7.6, x 47.5..50.5) -> P2 (-4.8, x 45.7..48.7) -> pathway floor (-2.25, from x 49.1)
        Ledge("Climb_P1", 49.0f, -7.6f, 1f);
        Ledge("Climb_P2", 47.2f, -4.8f, 1f);

        climbRoot.SetActive(false);   // EviternoZone switches it on when Radames dies
        log.Add("climb built inside the pit: P1 -7.6, P2 -4.8, srcTop " + srcCol.bounds.max.y.ToString("F2"));
    }

    // ================================================================== the real section, inside SampleScene
    public static string BuildZone()
    {
        var log = new List<string>();
        EditorSceneManager.OpenScene(SamplePath, OpenSceneMode.Single);

        RemoveRoot("EviternoZone");
        var oldPortal = GameObject.Find("/BossArena/EviternoPortal");
        if (oldPortal != null) Object.DestroyImmediate(oldPortal);

        var room = LoadRoom(log);
        float gy = ZoneFloorY, ax = ZoneArenaX;
        float camY = gy + 4.85f;
        float camBottom = gy - 1.75f, camTop = camBottom + 13.2f;
        float arenaLeft = ax - 12f;

        var zoneGo = new GameObject("EviternoZone");
        var zone = zoneGo.AddComponent<EviternoZone>();
        var arenaRoot = new GameObject("EviternoArena").transform;
        arenaRoot.SetParent(zoneGo.transform, false);
        var pathRoot = new GameObject("Pathway").transform;
        pathRoot.SetParent(zoneGo.transform, false);

        // --- arena art + fade component
        var crypt = new List<SpriteRenderer>();
        var vortex = new List<SpriteRenderer>();
        ArenaLayout(room, log, arenaRoot, ax, gy, crypt, vortex);
        var arena = arenaRoot.gameObject.AddComponent<EviternoArena>();
        arena.cryptLayers = crypt.Where(s => s != null).ToArray();
        arena.vortexLayers = vortex.Where(s => s != null).ToArray();
        arena.floorLayers = new SpriteRenderer[0];
        arena.propLayers = new SpriteRenderer[0];
        arena.vortexSwirl = null;
        arena.controlCamera = false;     // EviternoZone switches it on when the player arrives

        // --- pathway art
        PathwayLayout(room, log, pathRoot, PathX0, arenaLeft, gy);

        // --- floors and walls: pathway (x 50..110), arena (x 108..144), end walls
        float pathEnd = arenaLeft + 4f;
        MakeCollider("Path_Ground", pathRoot, new Vector3((PathX0 + pathEnd) * 0.5f, gy - 1.25f, 0f), new Vector2(pathEnd - PathX0, 2.5f));
                MakeCollider("Ground", arenaRoot, new Vector3(ax, gy - 1.25f, 0f), new Vector2(36f, 2.5f));
        MakeCollider("Wall_R", arenaRoot, new Vector3(ax + 12.1f, 5f, 0f), new Vector2(1f, 30f));
        var fightLock = MakeCollider("FightLock", zoneGo.transform, new Vector3(arenaLeft - 0.1f, 5f, 0f), new Vector2(1f, 30f));
        fightLock.SetActive(false);

        // --- dust across the whole section
        var dustSprite = AssetDatabase.LoadAssetAtPath<Sprite>(RadamesArtDir + "arena_dust.png");
        var amb = new GameObject("Ambience").AddComponent<ArenaAmbience>();
        amb.transform.SetParent(zoneGo.transform, false);
        amb.shafts = new SpriteRenderer[0];
        amb.baseAlpha = new float[0];
        amb.dustSprite = dustSprite;
        amb.dustCount = 160;
        amb.areaMin = new Vector2(PathX0, gy);
        amb.areaMax = new Vector2(ax + 12f, camY + 6.6f);

        // --- the boss
        var eb = MakeBoss(zoneGo.transform, arena, ax, gy, log);
        eb.requireTrigger = true;   // he stays on the throne until the player walks through the arena door

        // --- fight start: the doorway at the end of the pathway
        var start = new GameObject("FightStart");
        start.transform.SetParent(zoneGo.transform, false);
        start.transform.position = new Vector3(arenaLeft + 1.8f, gy + 4f, 0f);
        var sbox = start.AddComponent<BoxCollider2D>();
        sbox.isTrigger = true;
        sbox.size = new Vector2(1f, 10f);
        var strig = start.AddComponent<EviternoZoneTrigger>();
        strig.kind = EviternoZoneTrigger.Kind.FightStart;
        strig.zone = zone;

        // --- the way out of the Radames arena: platforms up the right side of the pit, opened when Radames dies
        GameObject climbRoot, wallUpper;
        BuildClimb(zoneGo.transform, gy, log, out climbRoot, out wallUpper);

        // --- the slab room's right wall: the room stays sealed until Radames dies, then this gate opens onto the pathway
        GameObject gate = null;
        var roomWall = GameObject.Find("/CollapseRoom/Wall_R");
        if (roomWall != null)
        {
            var rwc = roomWall.GetComponent<BoxCollider2D>();
            Vector3 rls = roomWall.transform.lossyScale;
            const float gateTop = 7f, wallTopY = 19f;
            rwc.size = new Vector2(1f / rls.x, (wallTopY - gateTop) / rls.y);
            rwc.offset = (Vector2)roomWall.transform.InverseTransformPoint(new Vector3(49.8f, (gateTop + wallTopY) * 0.5f, 0f));
            gate = MakeCollider("SlabRoom_Gate", zoneGo.transform, new Vector3(49.8f, (gy + gateTop) * 0.5f, 0f), new Vector2(1f, gateTop - gy));
        }
        else log.Add("slab room wall not found");

        // --- stepping onto the start of the pathway frees the camera for the crypt
        var enter = new GameObject("PathEnter");
        enter.transform.SetParent(zoneGo.transform, false);
        enter.transform.position = new Vector3(PathX0 + 1.8f, gy + 4f, 0f);
        var ebox = enter.AddComponent<BoxCollider2D>();
        ebox.isTrigger = true;
        ebox.size = new Vector2(1f, 10f);
        var etrig = enter.AddComponent<EviternoZoneTrigger>();
        etrig.kind = EviternoZoneTrigger.Kind.Portal;
        etrig.zone = zone;

        // --- wiring
        var hide = new List<GameObject>();
        var par = GameObject.Find("/Level/Backgrounds/Parallax");
        if (par != null) hide.Add(par);
        if (Camera.main != null)
            foreach (Transform c in Camera.main.transform)
                if (c.name.StartsWith("Approach")) hide.Add(c.gameObject);
        var music = new List<AudioSource>();
        var drop = Object.FindAnyObjectByType<ArenaDrop>();
        if (drop != null) { if (drop.arenaMusic != null) music.Add(drop.arenaMusic); if (drop.levelMusic != null) music.Add(drop.levelMusic); }

        zone.radames = Object.FindAnyObjectByType<RadamesBoss>();
        zone.eviterno = eb;
        zone.arena = arena;
        zone.portal = null;
        zone.openOnRadamesDeath = climbRoot != null ? new[] { climbRoot } : new GameObject[0];
        zone.closeOnRadamesDeath = gate != null ? new[] { gate } : new GameObject[0];
        zone.climbBounds = new Vector4(27.4f, PathX0 + 8f, -19f, camTop);
        zone.teleportPlayer = false;
        zone.fightLock = fightLock;
        zone.pathStart = new Vector2(PathStartX, gy + 0.05f);
        zone.hideOnEnter = hide.ToArray();
        zone.silence = music.ToArray();
        zone.pathBounds = new Vector4(PathX0, ax + 12.4f, camBottom, camTop);
        zone.arenaBounds = new Vector4(ax - 12.4f, ax + 12.4f, camBottom, camTop);

        log.Add("zone built: pathway " + PathX0 + ".." + arenaLeft + ", arena centre x=" + ax + ", floor y=" + gy);
        var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(active);
        EditorSceneManager.SaveScene(active);
        return string.Join("\n", log);
    }

    [MenuItem("Tools/Bosses/Eviterno/Build Arena Scene (standalone test)")]
    public static void BuildMenu() { Debug.Log("Eviterno arena:\n" + Build()); }

    [MenuItem("Tools/Bosses/Eviterno/Build Zone In SampleScene (pathway + arena right of Radames)")]
    public static void BuildZoneMenu() { Debug.Log("Eviterno zone:\n" + BuildZone()); }
}
#endif
