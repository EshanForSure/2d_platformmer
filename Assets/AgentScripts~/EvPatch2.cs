using System;
using System.IO;
using System.Text;
using UnityEngine;

public static class EvPatch2
{
    public static string Run()
    {
        string path = Path.Combine(Application.dataPath, "Scripts/Editor/EviternoArenaBuilder.cs");
        string bakDir = Path.Combine(Application.dataPath, "../AgentBackup");
        Directory.CreateDirectory(bakDir);
        string bak = Path.Combine(bakDir, "EviternoArenaBuilder.cs.bak");
        if (!File.Exists(bak)) File.Copy(path, bak);

        string s = File.ReadAllText(path).Replace("\r\n", "\n");
        var log = new StringBuilder();
        int ok = 0;

        void Rep(string a, string b)
        {
            int i = s.IndexOf(a, StringComparison.Ordinal);
            if (i < 0) { log.AppendLine("MISSING: " + a.Substring(0, Math.Min(70, a.Length))); return; }
            if (s.IndexOf(a, i + 1, StringComparison.Ordinal) >= 0) { log.AppendLine("AMBIGUOUS: " + a.Substring(0, Math.Min(70, a.Length))); return; }
            s = s.Substring(0, i) + b + s.Substring(i + a.Length);
            ok++;
        }

        void RepSpan(string from, string to, string b)
        {
            int i = s.IndexOf(from, StringComparison.Ordinal);
            int j = s.IndexOf(to, StringComparison.Ordinal);
            if (i < 0 || j < 0 || j < i) { log.AppendLine("SPAN MISSING: " + from.Substring(0, Math.Min(50, from.Length))); return; }
            j += to.Length;
            s = s.Substring(0, i) + b + s.Substring(j);
            ok++;
        }

        // layout: Radames' pit exit climbs up the nook on the right of its arena, so the pathway starts at x=60 and the
        // arena moves to x=134 to keep the pathway about 62 units long
        Rep("const float ZoneArenaX = 126f;", "const float ZoneArenaX = 134f;");
        Rep("const float PathX0 = 52f;", "const float PathX0 = 60f;");
        Rep("const float PathStartX = 56f;", "const float PathStartX = 62.5f;");

        // pathway floor now starts at PathX0 and has no start wall (the climb lands on it)
        Rep("MakeCollider(\"Path_Ground\", pathRoot, new Vector3(80f, gy - 1.25f, 0f), new Vector2(60f, 2.5f));",
            "float pathEnd = arenaLeft + 4f;\n        MakeCollider(\"Path_Ground\", pathRoot, new Vector3((PathX0 + pathEnd) * 0.5f, gy - 1.25f, 0f), new Vector2(pathEnd - PathX0, 2.5f));");
        Rep("MakeCollider(\"Path_Wall_Start\", pathRoot, new Vector3(PathX0 - 0.5f, 5f, 0f), new Vector2(1f, 30f));\n", "");

        // old portal -> climb exit + a trigger that frees the camera at the start of the pathway
        RepSpan("        // --- portal at the right edge of the Radames arena (opens when Radames is dead)",
                "gsr.color = new Color(1f, 0.82f, 0.9f, 0.35f);",
                "        // --- the way out of the Radames arena: platforms up the right side of the pit, opened when Radames dies\n" +
                "        GameObject climbRoot, wallUpper;\n" +
                "        BuildClimb(zoneGo.transform, gy, log, out climbRoot, out wallUpper);\n\n" +
                "        // --- stepping onto the start of the pathway frees the camera for the crypt\n" +
                "        var enter = new GameObject(\"PathEnter\");\n" +
                "        enter.transform.SetParent(zoneGo.transform, false);\n" +
                "        enter.transform.position = new Vector3(PathX0 + 1.8f, gy + 4f, 0f);\n" +
                "        var ebox = enter.AddComponent<BoxCollider2D>();\n" +
                "        ebox.isTrigger = true;\n" +
                "        ebox.size = new Vector2(1f, 10f);\n" +
                "        var etrig = enter.AddComponent<EviternoZoneTrigger>();\n" +
                "        etrig.kind = EviternoZoneTrigger.Kind.Portal;\n" +
                "        etrig.zone = zone;");

        Rep("zone.portal = portal;",
            "zone.portal = null;\n" +
            "        zone.openOnRadamesDeath = climbRoot != null ? new[] { climbRoot } : new GameObject[0];\n" +
            "        zone.closeOnRadamesDeath = wallUpper != null ? new[] { wallUpper } : new GameObject[0];\n" +
            "        zone.climbBounds = new Vector4(27.4f, PathX0 + 2f, -19f, camTop);\n" +
            "        zone.teleportPlayer = false;");

        // the climb itself
        Rep("    // ================================================================== the real section, inside SampleScene",
@"    // ================================================================== the way out of the Radames arena
    // The Radames arena is a closed pit: its right wall (x 51.6..52.6) runs up to y=5 and the collapse room's slabs and wall
    // block the inside, so the climb goes up an open nook on the OUTSIDE of the right wall. Everything is cloned from the
    // arena's own ledge so the art matches. The player jumps 3.8 units (air jump +3.1), every step below is <= 2.75:
    //   Ledge_HighRight (top -10.1) -> P1 (-7.6) -> P2 (-5.0) -> pathway floor (-2.25, starts at x = PathX0)
    // A catch floor at -10.1 under P1/P2 stops falls from dropping out of the arena; Pit_Wall closes the nook on the right.
    // Until Radames dies the upper part of the arena wall (Wall_R_Upper) stays solid and the climb objects are switched off.
    static void BuildClimb(Transform parent, float gy, List<string> log, out GameObject climbRoot, out GameObject wallUpper)
    {
        climbRoot = new GameObject(""ClimbExit"");
        climbRoot.transform.SetParent(parent, false);
        wallUpper = null;

        var arenaT = GameObject.Find(""/BossArena/Arena"");
        var ledgeSrc = GameObject.Find(""/BossArena/Arena/Platforms/Ledge_HighRight"");
        var wallR = GameObject.Find(""/BossArena/Arena/Wall_R"");
        if (arenaT == null || ledgeSrc == null || wallR == null) { log.Add(""climb: Radames arena objects not found""); return; }

        // right wall: lower part stays, the upper part becomes its own collider that Radames' death switches off
        var old = arenaT.transform.Find(""Wall_R_Upper"");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        const float wallX = 52.1f, wallBottom = -25f, wallSplit = -8.5f, wallTop = 5f;
        var wc = wallR.GetComponent<BoxCollider2D>();
        Vector3 ls = wallR.transform.lossyScale;
        wc.size = new Vector2(1f / ls.x, (wallSplit - wallBottom) / ls.y);
        wc.offset = (Vector2)wallR.transform.InverseTransformPoint(new Vector3(wallX, (wallBottom + wallSplit) * 0.5f, 0f));
        wallUpper = new GameObject(""Wall_R_Upper"");
        wallUpper.transform.SetParent(arenaT.transform, false);
        wallUpper.transform.position = new Vector3(wallX, (wallSplit + wallTop) * 0.5f, 0f);
        wallUpper.layer = wallR.layer;
        wallUpper.AddComponent<BoxCollider2D>().size = new Vector2(1f, wallTop - wallSplit);

        var srcCol = ledgeSrc.GetComponent<BoxCollider2D>();
        Physics2D.SyncTransforms();
        float srcTop = srcCol.bounds.max.y;

        Transform Ledge(string name, float centerX, float top, float scaleX)
        {
            var c = Object.Instantiate(ledgeSrc, climbRoot.transform);
            c.name = name;
            c.SetActive(true);
            c.transform.localScale = new Vector3(ledgeSrc.transform.localScale.x * scaleX, ledgeSrc.transform.localScale.y, 1f);
            Physics2D.SyncTransforms();
            var cc = c.GetComponent<BoxCollider2D>();
            c.transform.position += new Vector3(centerX - cc.bounds.center.x, top - cc.bounds.max.y, 0f);
            Physics2D.SyncTransforms();
            return c.transform;
        }

        // steps (centre x, top y)
        Ledge(""Climb_P1"", 53.7f, -7.6f, 1f);     // x 52.2..55.2  (gap 1.4 from Ledge_HighRight, rise 2.5)
        Ledge(""Climb_P2"", 58.5f, -5.0f, 1f);     // x 57.0..60.0  (gap 1.8 from P1, rise 2.6)
        // catch floor under both, level with Ledge_HighRight
        Ledge(""Climb_Floor_A"", 54.5f, srcTop, 1.2f);
        Ledge(""Climb_Floor_B"", 58.1f, srcTop, 1.2f);

        // right side of the nook (under the pathway floor, which starts at PathX0)
        var pw = new GameObject(""Pit_Wall"");
        pw.transform.SetParent(climbRoot.transform, false);
        pw.layer = wallR.layer;
        float pwTop = gy - 2.5f, pwBottom = srcTop;
        pw.transform.position = new Vector3(PathX0 + 0.5f, (pwTop + pwBottom) * 0.5f, 0f);
        pw.AddComponent<BoxCollider2D>().size = new Vector2(1f, pwTop - pwBottom);

        climbRoot.SetActive(false);   // EviternoZone switches it on when Radames dies
        log.Add(""climb built: P1 -7.6, P2 -5.0, catch floor y="" + srcTop.ToString(""F2"") + "", wall split at "" + wallSplit);
    }

    // ================================================================== the real section, inside SampleScene");

        File.WriteAllText(path, s);
        return ok + " edits applied\n" + log;
    }
}
