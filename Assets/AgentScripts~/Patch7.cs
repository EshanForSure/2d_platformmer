using System.IO;
using UnityEngine;

public static class Patch7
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
        string root = Application.dataPath + "/Scripts/";
        string bossP = root + "EviternoBoss.cs", zoneP = root + "EviternoZone.cs", bldP = root + "Editor/EviternoArenaBuilder.cs";
        string boss = File.ReadAllText(bossP), zone = File.ReadAllText(zoneP), bld = File.ReadAllText(bldP);
        bool ok = true;

        ok &= Rep(ref boss, "public float wakeDelay = 1.5f;",
            "public float wakeDelay = 1.5f;\n    [Tooltip(\"On = the intro and the fight only start when BeginFight() is called (the arena-door trigger of EviternoZone), never by distance or by a timer.\")]\n    public bool requireTrigger = false;", "boss-field");
        ok &= Rep(ref boss, "    private void FindPlayer()",
            "    private bool triggered;\n\n    // Called by EviternoZone when the player walks through the arena door. Starts the intro cinematic; the fight follows it.\n    public void BeginFight() { triggered = true; }\n\n    private void FindPlayer()", "boss-method");
        ok &= Rep(ref boss, "bool near = PlayerAlive && Mathf.Abs(PlayerDx) < wakeDistance;",
            "if (requireTrigger) { if (triggered && wait >= wakeDelay) break; yield return null; continue; }\n            bool near = PlayerAlive && Mathf.Abs(PlayerDx) < wakeDistance;", "boss-wait");

        ok &= Rep(ref zone, "fightStarted = true;", "fightStarted = true;\n            if (eviterno != null) eviterno.BeginFight();", "zone");
        ok &= Rep(ref bld, "var eb = MakeBoss(zoneGo.transform, arena, ax, gy, log);", "var eb = MakeBoss(zoneGo.transform, arena, ax, gy, log);\n        eb.requireTrigger = true;   // he stays on the throne until the player walks through the arena door", "builder");

        if (!ok) return "ABORTED:\n" + log;
        string bak = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(bossP, bak + "/EviternoBoss.v3.cs.bak", true);
        File.Copy(zoneP, bak + "/EviternoZone.v1.cs.bak", true);
        File.Copy(bldP, bak + "/EviternoArenaBuilder.v2.cs.bak", true);
        File.WriteAllText(bossP, boss);
        File.WriteAllText(zoneP, zone);
        File.WriteAllText(bldP, bld);
        return "OK";
    }
}
