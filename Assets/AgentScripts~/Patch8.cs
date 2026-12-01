using System.IO;
using UnityEngine;

public static class Patch8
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
        string path = Application.dataPath + "/Scripts/EviternoFx.cs";
        string s = File.ReadAllText(path);
        bool ok = true;

        // ground impacts: the flat MEM201 shockwave ring, not Eviterno's 15-unit sword arc (sAtk3Vfx1)
        ok &= Rep(ref s, "public static string RingClip() { return Clip(\"sAtk3Vfx1\") != null ? \"sAtk3Vfx1\" : \"fxShock\"; }",
                         "public static string RingClip() { return Clip(\"fxShock\") != null ? \"fxShock\" : \"sAtk3Vfx1\"; }", "ring");
        ok &= Rep(ref s, "Color.white, false, 13, 0f, default(Vector2), 0f, 0f, 0.35f, life);",
                         "new Color(c.r, c.g, c.b, Mathf.Max(0.85f, c.a)), false, 13, 0f, default(Vector2), 0f, 0f, 0.35f, life);", "shock-tint");
        ok &= Rep(ref s, "p.c0 = new Color(1f, 1f, 1f, 0.3f);", "p.c0 = new Color(1f, 0.3f, 0.25f, 0.3f);", "marker0");
        ok &= Rep(ref s, "p.c1 = new Color(1f, 1f, 1f, 0.95f);", "p.c1 = new Color(1f, 0.35f, 0.25f, 0.95f);", "marker1");

        // sword swings: a slash sheet, not the anticipation effect (the combo already spawns sAtk3Ant before swing 3)
        ok &= Rep(ref s, "string clip = Clip(\"sAtk3Ant\") != null ? \"sAtk3Ant\" : (c.r > c.b + 0.2f ? \"fxSlashRed\" : \"fxSlashCyan\");",
                         "string clip = c.r > c.b + 0.2f ? \"fxSlashRed\" : \"fxSlashCyan\";", "slash");

        // lightning base: the red crystal burst, with one dust puff beside it
        ok &= Rep(ref s, "Play(\"sSprintVfx\", new Vector3(x, groundY, 0f), 16f, 1.1f, Color.white, false, 15);",
                         "Play(\"fxCrystal\", new Vector3(x, groundY, 0f), 20f, 1.5f, Color.white, false, 15);\n            Play(\"sSprintVfx\", new Vector3(x - 0.6f, groundY, 0f), 16f, 1.1f, Color.white, false, 14);", "crystal");

        // flashes keep their colour (red cast, cyan teleport, orange bomb)
        ok &= Rep(ref s, "b.c0 = Color.white;", "b.c0 = new Color(Mathf.Lerp(c.r, 1f, 0.35f), Mathf.Lerp(c.g, 1f, 0.35f), Mathf.Lerp(c.b, 1f, 0.35f), 0.95f);", "flash0");
        ok &= Rep(ref s, "b.c1 = new Color(1f, 1f, 1f, 0f);", "b.c1 = new Color(c.r, c.g, c.b, 0f);", "flash1");

        // lightning telegraph: keep the thin red column from the reference next to the floor energy
        ok &= Rep(ref s, "e.c1 = Color.white;", "e.c1 = Color.white;\n            DrawThinColumn(x, y0, y1, life);", "col-call");
        ok &= Rep(ref s, "    // Streak along the floor showing where a dash will go.",
@"    private static void DrawThinColumn(float x, float y0, float y1, float life)
    {
        float h = y1 - y0;
        var core = EviternoFxPart.Make(White(), new Vector3(x, y0 + h * 0.5f, 0f), 12);
        core.life = life;
        core.scale0 = new Vector3(0.04f, h, 1f);
        core.scale1 = new Vector3(0.14f, h, 1f);
        core.c0 = new Color(1f, 0.3f, 0.35f, 0.05f);
        core.c1 = new Color(1f, 0.55f, 0.6f, 0.9f);
    }

    // Streak along the floor showing where a dash will go.", "col-method");

        if (!ok) return "ABORTED:\n" + log;
        string bak = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(path, bak + "/EviternoFx.v2.cs.bak", true);
        File.WriteAllText(path, s);
        return "OK";
    }
}
