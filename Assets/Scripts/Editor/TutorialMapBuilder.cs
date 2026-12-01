#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Builds Assets/Scenes/TutorialMap.unity: a left-to-right Blasphemous 2 "Starting Zone" cave corridor that teaches the
// Penitent One's moves one at a time. Each lesson is checked off with a small loading symbol once the player has
// really done the move (see TutorialStation). Art is the game's own Starting Zone room sheets, cut by TutorialSlicer.
// It rebuilds from scratch every run, so it is safe to re-run after editing this file.
//
//   MOVE -> JUMP -> SLASH -> DASH -> PARRY -> IGNITE -> HEAL -> WALL CLING -> exit hall
//
// Double jump (locked until Radames falls) and teleport are left for the main game; the exit hall says so.
public static class TutorialMapBuilder
{
    const string ScenePath = "Assets/Scenes/TutorialMap.unity";
    const string SamplePath = "Assets/Scenes/SampleScene.unity";
    const string RadamesArt = "Assets/Bosses/Radames/Arena/";
    const string FlagellantPrefab = "Assets/Enemies/Flagellant/Flagellant.prefab";
    const string LatticeSheet = "Assets/Export/blasphemos/Assets/#Art/Sprites/scenes/Crown Towers/crown_towers_spritesheet.png";

    const float Left = -5f, Right = 178f;
    const float PitX0 = 66f, PitX1 = 73.5f, PitFloor = -3.4f;
    const float LedgeX = 153f, LedgeTop = 5f;

    // sorting orders (the player draws at 0 or above)
    const int OrdGround = -5, OrdBlock = -3, OrdDecor = -7, OrdLattice = -2, OrdProp = -4;

    static Dictionary<string, Sprite> art;
    static List<string> log;
    static System.Random rng;
    static int groundLayer;

    static readonly string[] TopTiles = { "floor_1", "floor_2", "floor_4", "floor_5", "floor_6", "floor_7", "floor_10", "floor_11" };

    // ------------------------------------------------------------------ small helpers
    static Sprite Sp(string key)
    {
        Sprite s;
        if (art.TryGetValue(key, out s)) return s;
        log.Add("missing piece " + key);
        return null;
    }
    static float W(Sprite s) { return s.rect.width / 32f; }
    static float H(Sprite s) { return s.rect.height / 32f; }

    static Transform Child(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static SpriteRenderer Put(Transform parent, string key, string name, float x, float y, int order,
        float sx = 1f, float sy = 1f, Color? tint = null)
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

    // ------------------------------------------------------------------ terrain
    // A solid stretch of mossy rock: collider + a row of Starting Zone floor tiles fitted exactly to the span + dark fill below.
    static GameObject GroundSpan(Transform artRoot, Transform cols, string name, float x0, float x1, float topY, float depth, int tileOrder)
    {
        var col = MakeCollider(name, cols, new Vector3((x0 + x1) * 0.5f, topY - depth * 0.5f, 0f), new Vector2(x1 - x0, depth));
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
            sr.sortingOrder = tileOrder;
        }
        float fillH = depth - 1.9f;
        if (fillH > 0.2f)
            Put(artRoot, "filler_1", name + "_Fill", (x0 + x1) * 0.5f, topY - 1.9f - fillH * 0.5f, tileOrder - 1, (x1 - x0) + 0.05f, fillH);
        return col;
    }

    // A floating mossy slab (Starting Zone "platform_2").
    static void Platform(Transform artRoot, Transform cols, string name, float cx, float topY, float width)
    {
        Sprite s = Sp("platform_2");
        if (s == null) return;
        MakeCollider(name, cols, new Vector3(cx, topY - 0.45f, 0f), new Vector2(width, 0.9f));
        int n = Mathf.Max(1, Mathf.RoundToInt(width / 1.98f));
        float tw = width / n;
        for (int i = 0; i < n; i++)
            Put(artRoot, "platform_2", name + "_Tile" + i, cx - width * 0.5f + tw * (i + 0.5f), topY + 0.05f - H(s) * 0.5f, OrdBlock,
                (tw + 0.05f) / W(s), 1f);
    }

    static SpriteRenderer[] Lattice(Transform artRoot, string name, Sprite lattice, float x, bool flip, float[] ys)
    {
        var list = new List<SpriteRenderer>();
        for (int i = 0; i < ys.Length; i++)
        {
            var go = new GameObject(name + "_Lattice" + i);
            go.transform.SetParent(artRoot, false);
            go.transform.position = new Vector3(x, ys[i], 0f);
            go.transform.localScale = new Vector3(flip ? -2.4f : 2.4f, 2.4f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = lattice;
            sr.sortingOrder = OrdLattice;
            list.Add(sr);
        }
        return list.ToArray();
    }

    // ------------------------------------------------------------------ props
    // A "Decoration"-tagged prop: the player's slash already destroys those. Pivot sits at chest height so it is in reach.
    static GameObject Breakable(Transform parent, string name, string key, string brokenKey, float x, float groundY, float scale, bool flip = false)
    {
        Sprite s = Sp(key);
        if (s == null) return null;
        const float pivotY = 1.15f;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, groundY + pivotY, 0f);
        try { go.tag = "Decoration"; } catch { log.Add("tag Decoration missing"); }

        var vis = new GameObject("Art");
        vis.transform.SetParent(go.transform, false);
        vis.transform.localPosition = new Vector3(0f, -pivotY + H(s) * scale * 0.5f - 0.05f, 0f);
        vis.transform.localScale = new Vector3(flip ? -scale : scale, scale, 1f);
        var sr = vis.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.sortingOrder = OrdProp;

        var br = go.AddComponent<TutorialBreakable>();
        Sprite broken = brokenKey != null ? Sp(brokenKey) : null;
        if (broken != null)
        {
            br.brokenSprite = broken;
            br.brokenOffset = new Vector3(0f, -pivotY + H(broken) * scale * 0.5f - 0.05f, 0f);
            br.brokenOrder = OrdProp;
        }
        return go;
    }

    static TutorialStation MakeStation(Transform parent, string name, float x0, float x1, float y0, float y1,
        string title, string keys, string hint, TutorialStation.Goal goal, PlayerAction[] seq, params TutorialGate[] opens)
    {
        var go = new GameObject("Lesson_" + name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f);
        var bc = go.AddComponent<BoxCollider2D>();
        bc.isTrigger = true;
        bc.size = new Vector2(x1 - x0, y1 - y0);
        var st = go.AddComponent<TutorialStation>();
        st.title = title;
        st.keys = keys;
        st.hint = hint;
        st.goal = goal;
        st.sequence = seq ?? new PlayerAction[0];
        st.opens = opens;
        return st;
    }

    static void RemoveRoots(params string[] names)
    {
        var set = new HashSet<string>(names);
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (set.Contains(go.name)) Object.DestroyImmediate(go);
    }

    static void SetCameraLimits(Camera cam, float minX, float maxX, float minY)
    {
        var follow = cam.GetComponent<CameraFollow>();
        if (follow == null) { log.Add("no CameraFollow on the camera"); return; }
        var so = new SerializedObject(follow);
        so.FindProperty("clampToLevel").boolValue = true;
        so.FindProperty("levelMinX").floatValue = minX;
        so.FindProperty("levelMaxX").floatValue = maxX;
        so.FindProperty("levelMinY").floatValue = minY;
        so.FindProperty("levelMaxY").floatValue = 10000f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ================================================================== the map
    public static string Build()
    {
        log = new List<string>();
        rng = new System.Random(7);
        groundLayer = LayerMask.NameToLayer("Ground");

        // a clean untitled scene first, so nothing asks about saving the scene that was open
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ---- art
        art = new Dictionary<string, Sprite>();
        foreach (var kv in TutorialSlicer.SliceMain(log)) art[kv.Key.Replace("starting_zone_", "")] = kv.Value;
        foreach (var kv in TutorialSlicer.Slice("starting_zone_boss_spritesheet",
                     nm => nm.StartsWith("starting_zone_boss") && !nm.EndsWith("_0"), log))
            art[kv.Key.Replace("starting_zone_", "")] = kv.Value;
        Sprite lattice = AssetDatabase.LoadAllAssetsAtPath(LatticeSheet).OfType<Sprite>().FirstOrDefault(s => s.name == "crown_towers_spritesheet_98");
        if (lattice == null) log.Add("lattice sprite not found: wall cling will not work");

        // ---- scene: SampleScene already has the player, camera, light and music wired up
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
        if (!AssetDatabase.CopyAsset(SamplePath, ScenePath)) return "could not copy " + SamplePath;
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        RemoveRoots("LevelGenerator", "Level", "Flagellant", "BossEntrance", "BossArena", "CollapseRoom", "EviternoZone", "CutsceneDirector", "TutorialMap");

        var cam = Camera.main;
        cam.orthographic = true;
        cam.orthographicSize = 6.5f;
        cam.backgroundColor = new Color(0.01f, 0.01f, 0.016f);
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
        cam.transform.position = new Vector3(Left + 11.6f, 3f, -10f);
        SetCameraLimits(cam, Left + 11.6f, Right - 11.6f, -3.5f);

        var player = GameObject.Find("Player");
        if (player != null)
        {
            player.transform.position = new Vector3(2f, 0.05f, 0f);
            var prb = player.GetComponent<Rigidbody2D>();
            if (prb != null) prb.linearVelocity = Vector2.zero;
        }
        else log.Add("no Player in the scene");

        // ---- hierarchy
        var root = new GameObject("TutorialMap").transform;
        var back = Child(root, "Background");
        var ground = Child(root, "Ground");
        var decor = Child(root, "Decor");
        var props = Child(root, "Breakables");
        var fore = Child(root, "Foreground");
        var cols = Child(root, "Colliders");
        var lessons = Child(root, "Lessons");

        // ---- backdrop: dark cave wall, pale cave-mouth windows, a ruined skyline
        Put(back, "filler_1", "BackWall", (Left + Right) * 0.5f, 4f, -130, (Right - Left) + 60f, 48f);
        string[] windows = { "bg_2", "bg_3", "bg_4", "bg_3", "bg_2", "bg_4" };
        int wi = 0;
        for (float x = 4f; x < Right + 4f; x += 9f + rng.Next(0, 5))
        {
            float sc = 1.0f + (float)rng.NextDouble() * 0.35f;
            Put(back, windows[wi % windows.Length], "Window_" + wi, x, x > 150f ? 9.5f : 4.8f, -110, sc, sc);
            wi++;
        }
        for (int i = 0; i * 16.6f < (Right - Left) + 20f; i++)
            Put(back, "boss_bg_2", "Ruins_" + i, Left + i * 16.6f, 2.6f, -100, (i % 2 == 0 ? 1f : -1f), 1f, new Color(0.55f, 0.58f, 0.66f));

        // ---- terrain
        GroundSpan(ground, cols, "Ground_A", Left, PitX0, 0f, 8f, OrdGround);
        GroundSpan(ground, cols, "Pit_Floor", PitX0, PitX1, PitFloor, 5f, OrdGround);
        GroundSpan(ground, cols, "Ground_B", PitX1, LedgeX, 0f, 8f, OrdGround);
        var ledge = GroundSpan(ground, cols, "Ledge", LedgeX, Right, LedgeTop, 7f, OrdBlock);
        MakeCollider("Wall_L", cols, new Vector3(Left - 0.5f, 5f, 0f), new Vector2(1f, 60f));
        MakeCollider("Wall_R", cols, new Vector3(Right + 0.5f, 5f, 0f), new Vector2(1f, 60f));

        // jump lesson: two broken blocks to climb
        GroundSpan(ground, cols, "Block_A", 25f, 29f, 1.8f, 2.3f, OrdBlock);
        GroundSpan(ground, cols, "Block_B", 29f, 33f, 3.4f, 3.9f, OrdBlock);

        // dash lesson: a stone in the middle of the pit, low enough that falling in is never a dead end
        Platform(ground, cols, "Pit_Stone", 69.75f, -1.0f, 2.4f);

        // wall cling lesson: an overhanging lattice wall on the left (walk in underneath) and the ledge's face on the right.
        // The metal lattice pieces sit flush ON the wall faces: the same size as the sprite (51 x 66 px at scale 2.4), the outer edge
        // exactly on the collider's face, stacked with no gaps, so the grab surface and the metal are one and the same.
        const float PieceW = 1.224f, PieceH = 1.584f;
        float shaftFaceX = 148.5f;                  // the face of the left wall that looks into the shaft
        float wallBottom = 2.6f;
        int wallPieces = 4;
        float wallH = PieceH * wallPieces;
        float wallCX = shaftFaceX - PieceW * 0.5f;
        var wallL = MakeCollider("ClingWall_L", cols, new Vector3(wallCX, wallBottom + wallH * 0.5f, 0f), new Vector2(PieceW, wallH));
        Put(ground, "filler_3", "ClingWall_L_Body", wallCX, wallBottom + wallH * 0.5f, OrdBlock, PieceW, wallH);
        if (lattice != null)
        {
            var wallYs = new float[wallPieces];
            for (int i = 0; i < wallPieces; i++) wallYs[i] = wallBottom + PieceH * (i + 0.5f);
            wallL.AddComponent<ClingWall>().latticeArt = Lattice(ground, "ClingWall_L", lattice, wallCX, true, wallYs);

            // the ledge's face: three pieces hanging from its top edge down, flush with the face at x = LedgeX
            int ledgePieces = 3;
            var ledgeYs = new float[ledgePieces];
            for (int i = 0; i < ledgePieces; i++) ledgeYs[i] = LedgeTop - PieceH * (i + 0.5f);
            ledge.AddComponent<ClingWall>().latticeArt = Lattice(ground, "Ledge", lattice, LedgeX + PieceW * 0.5f, false, ledgeYs);
        }

        // ---- breakables (slash + ignite lessons)
        Breakable(props, "Plant_Slash_1", "plants_1", null, 43f, 0f, 2f);
        Breakable(props, "Plant_Slash_2", "plants_5", null, 52.5f, 0f, 2f, true);
        Breakable(props, "Plant_Ignite_1", "plants_1", null, 108.5f, 0f, 2f);
        Breakable(props, "Plant_Ignite_2", "plants_5", null, 118f, 0f, 2f, true);

        // ---- scatter: stones, grass and plants on the rock
        float[][] spans = { new[] { Left + 1f, PitX0 - 0.5f, 0f }, new[] { PitX1 + 0.5f, LedgeX - 1f, 0f }, new[] { LedgeX + 1f, Right - 1f, LedgeTop } };
        float[] keepClear = { 18f, 38f, 58f, 82f, 104f, 122f, 140f, 160f, 43f, 47.5f, 52.5f, 108.5f, 113.5f, 118f, 131f, 165.5f, 169.5f };
        string[] kinds = { "stone_1", "stone_2", "stone_3", "grass_1", "grass_2", "grass_3", "grass_4", "plants_2", "plants_3", "plants_4", "plants_6", "plants_7" };
        foreach (var sp in spans)
        {
            for (float x = sp[0]; x < sp[1]; x += 2.2f + (float)rng.NextDouble() * 3.3f)
            {
                if (keepClear.Any(k => Mathf.Abs(k - x) < 2.4f)) continue;
                string key = kinds[rng.Next(kinds.Length)];
                Sprite s = Sp(key);
                if (s == null) continue;
                bool flip = rng.Next(2) == 0;
                Put(decor, key, "Deco_" + key, x, sp[2] + H(s) * 0.5f - 0.12f, OrdDecor, flip ? -1f : 1f, 1f, new Color(0.82f, 0.82f, 0.88f));
            }
        }

        // ---- foreground: silhouettes of the faithful and hanging vines, well away from the fights
        foreach (float x in new[] { 9f, 41.5f, 112f, 126.5f })
        {
            bool second = rng.Next(2) == 0;
            string k = second ? "fg_2" : "fg_1";
            Put(fore, k, "Silhouette_" + x, x, H(Sp(k)) * 0.5f - 0.1f, 60, rng.Next(2) == 0 ? -1f : 1f, 1f);
        }
        foreach (float x in new[] { 14f, 62f, 100f, 134f, 150f, 172f })
        {
            float top = x > 150f ? 15f : 10f;
            Put(fore, "boss_fg_2", "Vine_" + x, x, top - H(Sp("boss_fg_2")) * 0.5f, 55, rng.Next(2) == 0 ? -1f : 1f, 1f);
        }

        // ---- dust in the air across the whole corridor (same component the boss arenas use)
        var dust = AssetDatabase.LoadAssetAtPath<Sprite>(RadamesArt + "arena_dust.png");
        var amb = new GameObject("Ambience").AddComponent<ArenaAmbience>();
        amb.transform.SetParent(root, false);
        amb.shafts = new SpriteRenderer[0];
        amb.baseAlpha = new float[0];
        amb.dustSprite = dust;
        amb.dustCount = 200;
        amb.areaMin = new Vector2(Left, -3f);
        amb.areaMax = new Vector2(Right, 12f);

        // ---- lessons. Nothing blocks the way: when a move has really been done the lesson is checked off with a small
        //      loading symbol (see TutorialStation). Practice enemies stand in the slash, parry and ignite halls.
        var flagellant = AssetDatabase.LoadAssetAtPath<GameObject>(FlagellantPrefab);
        if (flagellant == null) log.Add("Flagellant prefab not found: the practice enemies are missing");

        var move = MakeStation(lessons, "1_Move", Left, 18f, -6f, 14f, "MOVE", "A  /  D   -   WALK",
            "Walk down the hall.", TutorialStation.Goal.Walk, null);
        move.walkDistance = 6f;

        MakeStation(lessons, "2_Jump", 18f, 38f, -6f, 14f, "JUMP", "SPACE   -   JUMP",
            "Climb the broken stones.", TutorialStation.Goal.Actions,
            new[] { PlayerAction.Jump });

        var slash = MakeStation(lessons, "3_Slash", 38f, 58f, -6f, 14f, "SLASH", "LEFT CLICK   -   SLASH",
            "Cut down the dead plants and the pilgrim in your way. Three swings.", TutorialStation.Goal.Actions,
            new[] { PlayerAction.Slash, PlayerAction.Slash, PlayerAction.Slash });
        slash.enemyPrefab = flagellant;
        slash.enemySpawn = new Vector3(49f, 0.05f, 0f);

        MakeStation(lessons, "4_Dash", 58f, 82f, -8f, 14f, "DASH", "SHIFT   -   DASH",
            "A burst of speed. Use it to cross the open pit.", TutorialStation.Goal.Actions,
            new[] { PlayerAction.Dash });

        var parry = MakeStation(lessons, "5_Parry", 82f, 104f, -6f, 14f, "PARRY", "F  or  RIGHT CLICK   -   PARRY",
            "Raise your guard just as the Flagellant's lash lands to turn it aside. He returns if he falls.",
            TutorialStation.Goal.Actions, new[] { PlayerAction.ParryHit });
        parry.enemyPrefab = flagellant;
        parry.enemySpawn = new Vector3(95f, 0.05f, 0f);

        var ignite = MakeStation(lessons, "6_Ignite", 104f, 122f, -6f, 14f, "IGNITE", "Q  IGNITE   +   LEFT CLICK  OVERHEAD",
            "Light the censer, then bring the overhead swing down on the pilgrim.", TutorialStation.Goal.Actions,
            new[] { PlayerAction.Ignite, PlayerAction.Overhead });
        ignite.topUpPower = true;
        ignite.enemyPrefab = flagellant;
        ignite.enemySpawn = new Vector3(114f, 0.05f, 0f);

        // no scripted damage here: he arrives already hurt (half health from the intro), so there is something to heal
        var heal = MakeStation(lessons, "7_Heal", 122f, 140f, -6f, 14f, "HEAL", "R   -   HEAL",
            "Healing spends power, which you earn by landing hits. Your power is full here.",
            TutorialStation.Goal.Heal, null);
        heal.topUpPower = true;

        MakeStation(lessons, "8_Cling", 140f, 160f, -6f, 16f, "WALL CLING", "JUMP AT THE LATTICE WALL  +  HOLD TOWARD IT",
            "Metal lattice walls can be grabbed in mid-air. Jump while clinging to leap away.",
            TutorialStation.Goal.Cling, null);

        var exit = MakeStation(lessons, "9_Exit", 160f, Right, LedgeTop - 1f, 16f, "EXIT", "", "",
            TutorialStation.Goal.Exit, null);
        exit.exitX = Right - 6f;

        // ---- make it playable from the build and save
        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(active);
        EditorSceneManager.SaveScene(active);
        log.Add("tutorial map built: " + lessons.childCount + " lessons");
        return string.Join("\n", log);
    }

    [MenuItem("Tools/Tutorial/Build Tutorial Map")]
    public static void BuildMenu() { Debug.Log("Tutorial map:\n" + Build()); }
}
#endif
