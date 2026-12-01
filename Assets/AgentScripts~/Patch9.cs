using System.IO;
using UnityEngine;

public static class Patch9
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
        string path = Application.dataPath + "/Scripts/PlayerController.cs";
        string s = File.ReadAllText(path);
        bool ok = true;

        ok &= Rep(ref s, "[SerializeField] private int oneShotDamage = 999999;",
            "[SerializeField] private int oneShotDamage = 999999;\n" +
            "    [Tooltip(\"Eviterno only: each hit takes this fraction of HIS max health (0.75 = three quarters). Set to 0 to use the normal / one-shot damage above.\")]\n" +
            "    [SerializeField, Range(0f, 1f)] private float eviternoDamageFraction = 0.75f;", "field");
        ok &= Rep(ref s, "private int HitDamage()",
            "private int EviternoHit(EviternoBoss e)\r\n    {\r\n        if (eviternoDamageFraction <= 0f) return HitDamage();\r\n        return Mathf.Max(1, Mathf.RoundToInt(e.maxHealth * eviternoDamageFraction));\r\n    }\r\n\r\n    private int HitDamage()", "method");
        ok &= Rep(ref s, "eviterno.TakeDamage(HitDamage(), direction.x);", "eviterno.TakeDamage(EviternoHit(eviterno), direction.x);", "call");

        if (!ok) return "ABORTED:\n" + log;
        string bak = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(path, bak + "/PlayerController.v2.cs.bak", true);
        File.WriteAllText(path, s);
        return "OK";
    }
}
