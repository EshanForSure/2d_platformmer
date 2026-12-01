using System.IO;
using UnityEngine;

public static class Patch5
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

        ok &= Rep(ref s, "[Header(\"Power and Healing (shown on the HUD)\")]",
            "[Header(\"Sword damage (testing)\")]\n" +
            "    [Tooltip(\"The normal damage of a slash (left click). Kept here so it can be switched back.\")]\n" +
            "    [SerializeField] private int slashDamage = 1;\n" +
            "    [Tooltip(\"The normal damage of the overhead swing (right click) and the air attack.\")]\n" +
            "    [SerializeField] private int overheadDamage = 2;\n" +
            "    [Tooltip(\"TESTING: on = every hit does One Shot Damage, so everything dies in one blow. Untick it to go back to Slash Damage / Overhead Damage above.\")]\n" +
            "    [SerializeField] private bool oneShotMode = true;\n" +
            "    [SerializeField] private int oneShotDamage = 999999;\n\n" +
            "    [Header(\"Power and Healing (shown on the HUD)\")]", "fields");

        ok &= Rep(ref s, "public void AddPower(float amount)",
            "private int HitDamage()\r\n    {\r\n        if (oneShotMode) return oneShotDamage;\r\n        return state == State.Overhead ? overheadDamage : slashDamage;\r\n    }\r\n\r\n    public void AddPower(float amount)", "method");

        ok &= Rep(ref s, "int dmg = (state == State.Overhead) ? 2 : 1;", "int dmg = HitDamage();", "boss");
        ok &= Rep(ref s, "radames.TakeDamage((state == State.Overhead) ? 2 : 1, direction.x);", "radames.TakeDamage(HitDamage(), direction.x);", "radames");
        ok &= Rep(ref s, "eviterno.TakeDamage((state == State.Overhead) ? 2 : 1, direction.x);", "eviterno.TakeDamage(HitDamage(), direction.x);", "eviterno");
        ok &= Rep(ref s, "flagellant.TakeDamage(state == State.Overhead ? 2 : 1, direction.x);", "flagellant.TakeDamage(HitDamage(), direction.x);", "flagellant");

        if (!ok) return "ABORTED:\n" + log;
        string bak = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(path, bak + "/PlayerController.v1.cs.bak", true);
        File.WriteAllText(path, s);
        return "OK";
    }
}
