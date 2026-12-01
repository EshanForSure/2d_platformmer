using System.IO;
using UnityEngine;

public static class Patch6
{
    static string log = "";

    static bool Rep(ref string s, string a, string b, string tag)
    {
        int i = s.IndexOf(a);
        if (i < 0 || s.IndexOf(a, i + a.Length) >= 0) { log += "FAIL " + tag + "\n"; return false; }
        s = s.Replace(a, b);
        return true;
    }

    public static string Run()
    {
        string path = Application.dataPath + "/Scripts/Editor/EviternoArenaBuilder.cs";
        string s = File.ReadAllText(path);
        bool ok = true;

        ok &= Rep(ref s, "const float PathX0 = 60f;", "const float PathX0 = 49.1f;", "pathx0");
        ok &= Rep(ref s, "const float PathStartX = 62.5f;", "const float PathStartX = 51f;", "pathstart");

        int a = s.IndexOf("    static void BuildClimb(Transform parent, float gy, List<string> log, out GameObject climbRoot, out GameObject wallUpper)");
        int b = s.IndexOf("    // ================================================================== the real section, inside SampleScene");
        if (a < 0 || b < 0 || b < a) { log += "FAIL climb markers\n"; ok = false; }
        else
        {
            string climb = @"    static void BuildClimb(Transform parent, float gy, List<string> log, out GameObject climbRoot, out GameObject wallUpper)
    {
        climbRoot = new GameObject(""ClimbExit"");
        climbRoot.transform.SetParent(parent, false);
        wallUpper = null;

        var arenaT = GameObject.Find(""/BossArena/Arena"");
        var ledgeSrc = GameObject.Find(""/BossArena/Arena/Platforms/Ledge_HighRight"");
        var wallR = GameObject.Find(""/BossArena/Arena/Wall_R"");
        if (arenaT == null || ledgeSrc == null || wallR == null) { log.Add(""climb: Radames arena objects not found""); return; }

        // The pathway now starts right where the slab floor ends (x = PathX0), so its floor is the lid of the pit's right side.
        // The arena's right wall therefore only needs to reach up to the underside of that floor, and it stays solid.
        var old = arenaT.transform.Find(""Wall_R_Upper"");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        const float wallX = 52.1f, wallBottom = -25f, wallSplit = -8.5f;
        float wallTop = gy - 2.55f;   // underside of the pathway floor
        var wc = wallR.GetComponent<BoxCollider2D>();
        Vector3 ls = wallR.transform.lossyScale;
        wc.size = new Vector2(1f / ls.x, (wallSplit - wallBottom) / ls.y);
        wc.offset = (Vector2)wallR.transform.InverseTransformPoint(new Vector3(wallX, (wallBottom + wallSplit) * 0.5f, 0f));
        var upper = new GameObject(""Wall_R_Upper"");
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
        Ledge(""Climb_P1"", 49.0f, -7.6f, 1f);
        Ledge(""Climb_P2"", 47.2f, -4.8f, 1f);

        climbRoot.SetActive(false);   // EviternoZone switches it on when Radames dies
        log.Add(""climb built inside the pit: P1 -7.6, P2 -4.8, srcTop "" + srcCol.bounds.max.y.ToString(""F2""));
    }

";
            s = s.Substring(0, a) + climb + s.Substring(b);
        }

        ok &= Rep(ref s, "zone.closeOnRadamesDeath = wallUpper != null ? new[] { wallUpper } : new GameObject[0];",
            "zone.closeOnRadamesDeath = gate != null ? new[] { gate } : new GameObject[0];", "close");
        ok &= Rep(ref s, "zone.climbBounds = new Vector4(27.4f, PathX0 + 2f, -19f, camTop);",
            "zone.climbBounds = new Vector4(27.4f, PathX0 + 8f, -19f, camTop);", "climbbounds");

        ok &= Rep(ref s, "        // --- stepping onto the start of the pathway frees the camera for the crypt",
@"        // --- the slab room's right wall: the room stays sealed until Radames dies, then this gate opens onto the pathway
        GameObject gate = null;
        var roomWall = GameObject.Find(""/CollapseRoom/Wall_R"");
        if (roomWall != null)
        {
            var rwc = roomWall.GetComponent<BoxCollider2D>();
            Vector3 rls = roomWall.transform.lossyScale;
            const float gateTop = 7f, wallTopY = 19f;
            rwc.size = new Vector2(1f / rls.x, (wallTopY - gateTop) / rls.y);
            rwc.offset = (Vector2)roomWall.transform.InverseTransformPoint(new Vector3(49.8f, (gateTop + wallTopY) * 0.5f, 0f));
            gate = MakeCollider(""SlabRoom_Gate"", zoneGo.transform, new Vector3(49.8f, (gy + gateTop) * 0.5f, 0f), new Vector2(1f, gateTop - gy));
        }
        else log.Add(""slab room wall not found"");

        // --- stepping onto the start of the pathway frees the camera for the crypt", "gate");

        if (!ok) return "ABORTED:\n" + log;
        string bak = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(path, bak + "/EviternoArenaBuilder.v1.cs.bak", true);
        File.WriteAllText(path, s);
        return "OK";
    }
}
