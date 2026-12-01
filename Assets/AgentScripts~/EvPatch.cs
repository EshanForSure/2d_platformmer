using System;
using System.IO;
using System.Text;
using UnityEngine;

public static class EvPatch
{
    public static string Run()
    {
        string path = Path.Combine(Application.dataPath, "Scripts/EviternoBoss.cs");
        string bakDir = Path.Combine(Application.dataPath, "../AgentBackup");
        Directory.CreateDirectory(bakDir);
        string bak = Path.Combine(bakDir, "EviternoBoss.cs.bak");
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

        // helpers
        Rep("private float TempoNow => tempo * (phase == 2 ? 1.12f : 1f);",
            "private float TempoNow => tempo * (phase == 2 ? 1.12f : 1f);\n" +
            "    private Vector3 Hand => transform.position + new Vector3(Dir * 0.9f, 1.7f, 0f);\n" +
            "    private static readonly Color Red = new Color(1f, 0.25f, 0.3f, 0.9f);\n" +
            "    private static readonly Color Cyan = new Color(0.45f, 0.8f, 1f, 0.9f);\n" +
            "    private static readonly Color Rock = new Color(0.32f, 0.27f, 0.27f, 0.8f);");

        // every hit on the player: spark, blood, hit-stop, shake
        Rep("            struck = true;\n            player.TakeDamage(dmg, Dir);\n",
            "            struck = true;\n            player.TakeDamage(dmg, Dir);\n" +
            "            EviternoFx.HitSpark(playerCol.bounds.center, Dir);\n            EviternoFx.HitStop(0.06f);\n            Shake(0.18f, 0.2f);\n");

        // teleports
        Rep("Fx(\"mTele\", transform.position, 24f, 1f, FlipNow, false, 11);",
            "Fx(\"mTele\", transform.position, 24f, 1f, FlipNow, false, 11);\n            EviternoFx.Flash(transform.position + Vector3.up, Red, 3.2f, 0.3f);");
        Rep("Fx(\"mTeleFront\", transform.position, 24f, 1f, FlipNow, false, 11);",
            "Fx(\"mTeleFront\", transform.position, 24f, 1f, FlipNow, false, 11);\n            EviternoFx.Flash(transform.position + Vector3.up, Red, 3.6f, 0.35f);\n            EviternoFx.Sparks(transform.position + Vector3.up, 0f, 8, Red, 6f);");
        Rep("yield return Anim(\"sTele\", 40f);\n            sr.enabled = false;",
            "EviternoFx.Shock(transform.position + Vector3.up * 0.15f, Cyan, 0.6f, 3.4f, 0.35f);\n            EviternoFx.Flash(transform.position + Vector3.up, Cyan, 2.6f, 0.3f);\n            yield return Anim(\"sTele\", 40f);\n            sr.enabled = false;");
        Rep("sr.enabled = true;\n            yield return Anim(\"sTele\", 40f, null, null, true);",
            "sr.enabled = true;\n            EviternoFx.Shock(transform.position + Vector3.up * 0.15f, Cyan, 0.6f, 3.4f, 0.35f);\n            EviternoFx.Flash(transform.position + Vector3.up, Cyan, 2.6f, 0.3f);\n            yield return Anim(\"sTele\", 40f, null, null, true);");

        // lobbed projectiles: landing marker + muzzle flash
        Rep("p.onExplode = onExplode;",
            "p.onExplode = onExplode;\n        EviternoFx.Marker(new Vector3(tx, groundY + 0.05f, 0f), flight, radius * 2.4f);\n        EviternoFx.Flash(origin, Red, 1.3f, 0.2f);");

        // explosions
        Rep("SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, scale > 1.1f ? 0.85f : 1.1f);",
            "SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, scale > 1.1f ? 0.85f : 1.1f);\n" +
            "        EviternoFx.Shock(new Vector3(x, groundY + 0.1f, 0f), new Color(1f, 0.6f, 0.25f, 0.9f), 0.5f * scale, 4.2f * scale, 0.35f);\n" +
            "        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), Mathf.RoundToInt(8 * scale), new Color(0.35f, 0.28f, 0.25f, 0.8f), 2f * scale, 2.2f);\n" +
            "        EviternoFx.Embers(new Vector3(x, groundY + 0.3f, 0f), Mathf.RoundToInt(10 * scale), scale);");

        // orb volley
        Rep("if (f == 6) Snd(RadamesAudio.Id.OrbCast, 0.8f);",
            "if (f == 6) { Snd(RadamesAudio.Id.OrbCast, 0.8f); EviternoFx.Flash(Hand, Red, 1.8f, 0.4f); }");
        Rep("float off = (idx - (n - 1) * 0.5f) * 2.6f;",
            "EviternoFx.Sparks(Hand, Dir, 8, Red, 6f);\n                    float off = (idx - (n - 1) * 0.5f) * 2.6f;");

        // big bomb
        Rep("if (f == 5) Snd(RadamesAudio.Id.OrbCast, 1f, 0.8f);",
            "if (f == 5) { Snd(RadamesAudio.Id.OrbCast, 1f, 0.8f); EviternoFx.Flash(Hand, new Color(1f, 0.5f, 0.2f, 0.9f), 3.0f, 0.7f); }");
        Rep("Lob(Frames(\"bombBig\")",
            "EviternoFx.Sparks(Hand, Dir, 12, new Color(1f, 0.55f, 0.25f, 1f), 8f);\n                Shake(0.1f, 0.2f);\n                Lob(Frames(\"bombBig\")");

        // lightning
        Rep("if (f == 6) Snd(RadamesAudio.Id.PillarWarn, 0.9f, 0.8f);",
            "if (f == 6) { Snd(RadamesAudio.Id.PillarWarn, 0.9f, 0.8f); EviternoFx.Flash(transform.position + new Vector3(Dir * 0.5f, 3.1f, 0f), Red, 2.2f, 0.45f); }");
        Rep("SndAt(RadamesAudio.Id.PillarWarn, x, 0.8f, 1.2f);",
            "SndAt(RadamesAudio.Id.PillarWarn, x, 0.8f, 1.2f);\n        EviternoFx.TelegraphColumn(x, groundY, ceilingY + 5f, warn / TempoNow);");
        Rep("SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, 1.3f);",
            "SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, 1.3f);\n" +
            "        EviternoFx.Crystal(x, groundY);\n" +
            "        EviternoFx.Flash(new Vector3(x, groundY + 0.5f, 0f), new Color(1f, 0.6f, 0.65f, 1f), 4f, 0.25f);\n" +
            "        EviternoFx.Shock(new Vector3(x, groundY + 0.1f, 0f), Red, 0.5f, 4f, 0.4f);\n" +
            "        EviternoFx.Sparks(new Vector3(x, groundY + 0.3f, 0f), 0f, 12, Red, 9f);\n" +
            "        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.6f, 1.6f);\n" +
            "        EviternoFx.ScreenFlash(new Color(1f, 0.35f, 0.4f), 0.22f, 0.3f);");

        // teleport dash: path telegraph + launch burst
        Rep("float w = 0f;",
            "EviternoFx.TelegraphLine(transform.position + new Vector3(0f, 1.0f, 0f), Dir, 18f, 0.55f / TempoNow);\n        float w = 0f;");
        Rep("Snd(RadamesAudio.Id.ChargeDash, 1f, 1.15f);",
            "Snd(RadamesAudio.Id.ChargeDash, 1f, 1.15f);\n        EviternoFx.Dust(transform.position, 8, Rock, 1.6f, 1.2f);\n        EviternoFx.Shock(transform.position + new Vector3(0f, 0.1f, 0f), new Color(1f, 0.8f, 0.4f, 0.9f), 0.5f, 3.2f, 0.3f);");

        // sword combo
        Rep("if (f == 7 || f == 19 || f == 30) struck = false;",
            "if (f == 7 || f == 19 || f == 30) struck = false;\n" +
            "            if (f == 7) EviternoFx.Slash(transform.position + new Vector3(Dir * 1.4f, 1.5f, 0f), facingRight, Cyan, 1.7f, 0.2f, 28f);\n" +
            "            if (f == 19) EviternoFx.Slash(transform.position + new Vector3(Dir * 1.6f, 1.3f, 0f), facingRight, Cyan, 2.0f, 0.22f, -22f);\n" +
            "            if (f == 3 || f == 16 || f == 28) EviternoFx.Dust(transform.position + new Vector3(-Dir * 0.6f, 0.1f, 0f), 4, Rock, 1.2f, 1f);");
        Rep("if (f == 31) Snd(RadamesAudio.Id.SlamImpact, 0.9f, 1.1f);",
            "if (f == 31)\n            {\n                Snd(RadamesAudio.Id.SlamImpact, 0.9f, 1.1f);\n" +
            "                EviternoFx.Shock(transform.position + new Vector3(Dir * 3.4f, 0.1f, 0f), Red, 0.6f, 4f, 0.4f);\n" +
            "                EviternoFx.Dust(transform.position + new Vector3(Dir * 3.4f, 0.1f, 0f), 8, Rock, 2f, 1.6f);\n" +
            "                EviternoFx.Sparks(transform.position + new Vector3(Dir * 3.4f, 0.3f, 0f), Dir, 8, Red, 8f);\n            }");

        // lunge
        Rep("EviternoGhost.Spawn(sr, new Color(1f, 0.8f, 0.4f, 0.45f), 0.25f);",
            "EviternoGhost.Spawn(sr, new Color(0.4f, 0.8f, 1f, 0.5f), 0.3f);");
        Rep("Fx(\"sSprintVfx\", transform.position, 20f, 1.2f, FlipNow, false, 8);",
            "Fx(\"sSprintVfx\", transform.position, 20f, 1.2f, FlipNow, false, 8); EviternoFx.Dust(transform.position, 7, Rock, 1.6f, 1.2f);");
        Rep("if (f == 18) { Shake(0.2f, 0.3f); Snd(RadamesAudio.Id.SlamImpact, 0.8f); }",
            "if (f == 18)\n            {\n                Shake(0.2f, 0.3f); Snd(RadamesAudio.Id.SlamImpact, 0.8f);\n" +
            "                EviternoFx.Slash(transform.position + new Vector3(Dir * 2.2f, 2.4f, 0f), facingRight, new Color(1f, 0.55f, 0.6f, 0.95f), 2.6f, 0.28f, 55f);\n" +
            "                EviternoFx.Shock(transform.position + new Vector3(Dir * 2.6f, 0.1f, 0f), Cyan, 0.6f, 4.5f, 0.4f);\n" +
            "                EviternoFx.Dust(transform.position + new Vector3(Dir * 2.6f, 0.1f, 0f), 7, Rock, 2f, 1.5f);\n            }");

        // floor waves
        Rep("if (f == 4) Snd(RadamesAudio.Id.GroundPound, 0.9f);",
            "if (f == 4)\n            {\n                Snd(RadamesAudio.Id.GroundPound, 0.9f);\n" +
            "                EviternoFx.Shock(transform.position + new Vector3(0f, 0.1f, 0f), Red, 0.6f, 6f, 0.5f);\n" +
            "                EviternoFx.Dust(transform.position + new Vector3(0f, 0.1f, 0f), 8, Rock, 2.4f, 1.4f);\n            }");
        Rep("fx.hitToFrame = 22;",
            "fx.hitToFrame = 22;\n        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.8f, 3f);\n        EviternoFx.Sparks(new Vector3(x, groundY + 0.2f, 0f), 0f, 5, Red, 5f);");

        // penance pillars
        Rep("s.onImpact = () => { SndAt(RadamesAudio.Id.PillarRise, cx); Shake(0.18f, 0.25f); };",
            "s.onImpact = () =>\n        {\n            SndAt(RadamesAudio.Id.PillarRise, cx); Shake(0.18f, 0.25f);\n" +
            "            EviternoFx.Flash(new Vector3(cx, groundY + 0.5f, 0f), new Color(1f, 0.85f, 0.88f, 0.95f), 3.4f, 0.4f, 14);\n" +
            "            EviternoFx.Shock(new Vector3(cx, groundY + 0.1f, 0f), new Color(1f, 0.5f, 0.55f, 0.9f), 0.5f, 3.6f, 0.4f);\n" +
            "            EviternoFx.Dust(new Vector3(cx, groundY + 0.1f, 0f), 5, Rock, 1.4f, 1.4f);\n" +
            "            EviternoFx.Sparks(new Vector3(cx, groundY + 0.4f, 0f), 0f, 8, new Color(1f, 0.6f, 0.65f, 1f), 7f);\n        };");

        // cages
        Rep("s.onImpact = () => { SndAt(RadamesAudio.Id.SlamImpact, cx, 1f, 0.8f); Shake(0.2f, 0.3f); };",
            "s.onImpact = () =>\n        {\n            SndAt(RadamesAudio.Id.SlamImpact, cx, 1f, 0.8f); Shake(0.2f, 0.3f);\n" +
            "            EviternoFx.Shock(new Vector3(cx, groundY + 0.1f, 0f), new Color(0.7f, 0.72f, 0.8f, 0.8f), 0.5f, 3.4f, 0.35f);\n" +
            "            EviternoFx.Dust(new Vector3(cx, groundY + 0.1f, 0f), 7, new Color(0.45f, 0.45f, 0.5f, 0.8f), 2f, 1.8f);\n" +
            "            EviternoFx.Sparks(new Vector3(cx, groundY + 0.3f, 0f), 0f, 6, new Color(0.8f, 0.82f, 0.9f, 1f), 6f);\n        };");

        // phase change
        Rep("if (f == 18) { if (arena != null) arena.SwitchToVortex(3f); Snd(RadamesAudio.Id.CrystalShards, 1f, 0.7f); }",
            "if (f == 18)\n            {\n                if (arena != null) arena.SwitchToVortex(3f);\n                Snd(RadamesAudio.Id.CrystalShards, 1f, 0.7f);\n" +
            "                EviternoFx.ScreenFlash(new Color(0.8f, 0.85f, 1f), 0.85f, 1.1f);\n" +
            "                EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Cyan, 1f, 16f, 0.9f);\n" +
            "                EviternoFx.HitStop(0.15f);\n            }");
        Rep("if (f == 22 || f == 38) Snd(RadamesAudio.Id.SlamImpact, 0.8f);",
            "if (f == 22 || f == 38)\n            {\n                Snd(RadamesAudio.Id.SlamImpact, 0.8f);\n" +
            "                EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Red, 0.8f, 9f, 0.6f);\n" +
            "                EviternoFx.Dust(transform.position + Vector3.up * 0.2f, 8, Rock, 3f, 1.5f);\n            }");
        Rep("Shake(0.4f, 0.8f);",
            "Shake(0.4f, 0.8f);\n        EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Cyan, 0.8f, 12f, 0.7f);");

        // boss takes a hit
        Rep("Snd(RadamesAudio.Id.Hit, 1f, UnityEngine.Random.Range(0.92f, 1.08f));",
            "Snd(RadamesAudio.Id.Hit, 1f, UnityEngine.Random.Range(0.92f, 1.08f));\n        EviternoFx.Blood(transform.position + new Vector3(0f, 1.4f, 0f), knockbackDir, 7);\n        EviternoFx.HitStop(0.04f);");

        // death
        Rep("Snd(RadamesAudio.Id.Death);",
            "Snd(RadamesAudio.Id.Death);\n        EviternoFx.ScreenFlash(Color.white, 0.6f, 0.8f);\n        EviternoFx.HitStop(0.35f);\n        EviternoFx.Blood(transform.position + new Vector3(0f, 1.4f, 0f), 0f, 24);\n        EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Cyan, 0.8f, 11f, 0.9f);");

        File.WriteAllText(path, s);
        return ok + " edits applied\n" + log;
    }
}
