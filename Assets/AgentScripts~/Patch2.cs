using System.IO;
using System.Text;
using UnityEngine;

public static class Patch2
{
    static StringBuilder log = new StringBuilder();

    static bool Rep(ref string s, string a, string b, string tag)
    {
        int i = s.IndexOf(a);
        if (i < 0 || s.IndexOf(a, i + a.Length) >= 0) { log.AppendLine("FAIL " + tag); return false; }
        s = s.Replace(a, b);
        return true;
    }

    public static string Run()
    {
        string root = Application.dataPath;
        string fxPath = root + "/Scripts/EviternoFx.cs";
        string bossPath = root + "/Scripts/EviternoBoss.cs";
        string fx = File.ReadAllText(fxPath);
        string boss = File.ReadAllText(bossPath);
        bool ok = true;

        // ---------------- FX library
        string newFx = @"    // Dark rock chunks thrown up by slams, waves and pillars.
    public static void Rocks(Vector3 pos, int n, float power)
    {
        for (int i = 0; i < n; i++)
        {
            var p = EviternoPart(Shard(), pos + new Vector3(R(-0.6f, 0.6f), 0f, 0f), 14);
            p.vel = new Vector2(R(-1f, 1f) * power * 0.6f, R(0.6f, 1f) * power);
            p.gravity = 28f;
            p.spin = R(-540f, 540f);
            p.life = R(0.7f, 1.1f);
            float s = R(0.35f, 0.7f);
            p.scale0 = new Vector3(s * 0.8f, s, 1f);
            p.scale1 = new Vector3(s * 0.7f, s * 0.9f, 1f);
            p.c0 = new Color(0.34f, 0.29f, 0.29f, 1f);
            p.c1 = new Color(0.2f, 0.17f, 0.17f, 0f);
        }
    }

    // Motes pulled into a point: the wind-up before a cast.
    public static void Converge(Vector3 pos, Color c, int n, float radius, float life)
    {
        life = Mathf.Max(0.1f, life);
        for (int i = 0; i < n; i++)
        {
            float a = R(0f, 360f) * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var p = EviternoPart(Soft(), pos + (Vector3)(dir * radius * R(0.7f, 1f)), 15);
            p.vel = -dir * radius / life;
            p.life = life;
            float s = R(0.15f, 0.3f);
            p.scale0 = new Vector3(s, s, 1f);
            p.scale1 = new Vector3(s * 0.3f, s * 0.3f, 1f);
            p.c0 = new Color(c.r, c.g, c.b, 0.2f);
            p.c1 = new Color(1f, 0.95f, 0.9f, 0.95f);
        }
    }

    // Red claw that rises out of the floor (the converging waves).
    public static void Claw(Vector3 pos, bool faceRight, Color c, float scale, float life)
    {
        float sx = faceRight ? 1f : -1f;
        var p = EviternoPart(Crescent(), pos + new Vector3(0f, 1.9f * scale, 0f), 14);
        p.life = life;
        p.vel = new Vector2(sx * 1.2f, 1.5f);
        p.scale0 = new Vector3(sx * 0.25f * scale, 0.2f * scale, 1f);
        p.scale1 = new Vector3(sx * 0.9f * scale, 0.95f * scale, 1f);
        p.c0 = Color.Lerp(c, Color.white, 0.45f);
        p.c1 = new Color(c.r, c.g, c.b, 0f);
        Flash(pos + new Vector3(0f, 0.5f, 0f), c, 2f * scale, life * 0.7f, 13);
    }

    // Speed lines trailing behind a dash or lunge.
    public static void Streaks(Vector3 pos, float dir, int n, Color c)
    {
        for (int i = 0; i < n; i++)
        {
            var p = EviternoPart(Streak(), pos + new Vector3(-dir * R(0f, 0.8f), R(-0.9f, 0.9f), 0f), 12);
            p.vel = new Vector2(-dir * R(6f, 12f), 0f);
            p.life = R(0.18f, 0.32f);
            float l = R(0.25f, 0.55f);
            p.scale0 = new Vector3(-dir * l, 0.5f, 1f);
            p.scale1 = new Vector3(-dir * l * 1.5f, 0.2f, 1f);
            p.c0 = c;
            p.c1 = new Color(c.r, c.g, c.b, 0f);
        }
    }

    // ---------------------------------------------------------------- telegraphs";
        ok &= Rep(ref fx, "    // ---------------------------------------------------------------- telegraphs", newFx, "fx-insert");

        ok &= Rep(ref fx,
            "public static void Slash(Vector3 pos, bool faceRight, Color c, float scale, float life, float rotZ)",
            "public static void Slash(Vector3 pos, bool faceRight, Color c, float scale, float life, float rotZ)\n    {\n        SlashLayer(pos, faceRight, c, scale * 1.08f, life, rotZ);\n        SlashLayer(pos, faceRight, Color.Lerp(c, Color.white, 0.8f), scale * 0.9f, life * 0.7f, rotZ);\n    }\n\n    private static void SlashLayer(Vector3 pos, bool faceRight, Color c, float scale, float life, float rotZ)",
            "fx-slash");

        // ---------------- boss
        ok &= Rep(ref boss,
            "if (f == 6) { Snd(RadamesAudio.Id.OrbCast, 0.8f);",
            "if (f == 3) EviternoFx.Converge(Hand, Red, 8, 1.4f, 0.35f);\n                if (f == 6) { Snd(RadamesAudio.Id.OrbCast, 0.8f);",
            "orb-windup");
        ok &= Rep(ref boss,
            "if (f == 5) { Snd(RadamesAudio.Id.OrbCast, 1f, 0.8f);",
            "if (f == 2 || f == 4) EviternoFx.Converge(Hand, new Color(1f, 0.55f, 0.2f, 1f), 10, 2.2f, 0.45f);\n            if (f == 5) { Snd(RadamesAudio.Id.OrbCast, 1f, 0.8f);",
            "bomb-windup");
        ok &= Rep(ref boss,
            "EviternoFx.Embers(new Vector3(x, groundY + 0.3f, 0f), Mathf.RoundToInt(10 * scale), scale);",
            "EviternoFx.Embers(new Vector3(x, groundY + 0.3f, 0f), Mathf.RoundToInt(10 * scale), scale);\n        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), Mathf.RoundToInt(5 * scale), 7f * scale);",
            "explosion-rocks");
        ok &= Rep(ref boss,
            "EviternoFx.Flash(transform.position + new Vector3(Dir * 0.5f, 3.1f, 0f), Red, 2.2f, 0.45f);",
            "EviternoFx.Flash(transform.position + new Vector3(Dir * 0.5f, 3.1f, 0f), Red, 2.2f, 0.45f); EviternoFx.Converge(transform.position + new Vector3(Dir * 0.5f, 3.1f, 0f), Red, 12, 1.8f, 0.5f);",
            "lightning-windup");
        ok &= Rep(ref boss,
            "EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.6f, 1.6f);",
            "EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.6f, 1.6f);\n        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), 4, 6f);",
            "bolt-rocks");
        ok &= Rep(ref boss,
            "float speed = 21f * TempoNow;",
            "float speed = 21f * TempoNow;\n        EviternoFx.Streaks(transform.position + new Vector3(0f, 1.1f, 0f), Dir, 8, new Color(1f, 0.8f, 0.35f, 0.9f));",
            "dash-streaks");
        ok &= Rep(ref boss,
            "EviternoFx.Sparks(transform.position + new Vector3(Dir * 3.4f, 0.3f, 0f), Dir, 8, Red, 8f);",
            "EviternoFx.Sparks(transform.position + new Vector3(Dir * 3.4f, 0.3f, 0f), Dir, 8, Red, 8f);\n                EviternoFx.Rocks(transform.position + new Vector3(Dir * 3.4f, 0.2f, 0f), 5, 7f);",
            "combo-rocks");
        ok &= Rep(ref boss,
            "EviternoFx.Dust(transform.position, 7, Rock, 1.6f, 1.2f); }",
            "EviternoFx.Dust(transform.position, 7, Rock, 1.6f, 1.2f); EviternoFx.Streaks(transform.position + new Vector3(0f, 1.1f, 0f), Dir, 8, Cyan); }",
            "lunge-streaks");
        ok &= Rep(ref boss,
            "EviternoFx.Dust(transform.position + new Vector3(Dir * 2.6f, 0.1f, 0f), 7, Rock, 2f, 1.5f);",
            "EviternoFx.Dust(transform.position + new Vector3(Dir * 2.6f, 0.1f, 0f), 7, Rock, 2f, 1.5f);\n                EviternoFx.Rocks(transform.position + new Vector3(Dir * 2.6f, 0.2f, 0f), 5, 7f);",
            "lunge-rocks");
        ok &= Rep(ref boss,
            "EviternoFx.Sparks(new Vector3(x, groundY + 0.2f, 0f), 0f, 5, Red, 5f);",
            "EviternoFx.Sparks(new Vector3(x, groundY + 0.2f, 0f), 0f, 5, Red, 5f);\n        EviternoFx.Claw(new Vector3(x, groundY, 0f), !flip, Red, 1.1f, 0.45f);\n        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), 4, 6f);",
            "wave-claw");
        ok &= Rep(ref boss,
            "EviternoFx.Dust(new Vector3(cx, groundY + 0.1f, 0f), 5, Rock, 1.4f, 1.4f);",
            "EviternoFx.Dust(new Vector3(cx, groundY + 0.1f, 0f), 5, Rock, 1.4f, 1.4f);\n            EviternoFx.Rocks(new Vector3(cx, groundY + 0.2f, 0f), 4, 6f);",
            "pillar-rocks");
        ok &= Rep(ref boss,
            "SndAt(RadamesAudio.Id.PillarWarn, x, 0.6f, 1.1f);",
            "SndAt(RadamesAudio.Id.PillarWarn, x, 0.6f, 1.1f);\n        EviternoFx.Converge(new Vector3(x, groundY + 0.2f, 0f), new Color(1f, 0.5f, 0.55f, 1f), 6, 1.2f, warn);",
            "pillar-windup");
        ok &= Rep(ref boss, "EviternoFx.HitStop(0.35f);", "EviternoFx.HitStop(0.22f);", "death-hitstop");

        if (!ok) return "ABORTED, nothing written:\n" + log;

        string bak = root + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(fxPath, bak + "/EviternoFx.v1.cs.bak", true);
        File.Copy(bossPath, bak + "/EviternoBoss.v1.cs.bak", true);
        File.WriteAllText(fxPath, fx);
        File.WriteAllText(bossPath, boss);
        return "OK: patched both files";
    }
}
