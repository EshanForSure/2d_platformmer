using System.IO;
using System.Text;
using UnityEngine;

public static class Patch3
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
        string bossPath = root + "/Scripts/EviternoBoss.cs";
        string hazPath = root + "/Scripts/EviternoHazards.cs";
        string bldPath = root + "/Scripts/Editor/EviternoArenaBuilder.cs";
        string boss = File.ReadAllText(bossPath);
        string haz = File.ReadAllText(hazPath);
        string bld = File.ReadAllText(bldPath);
        bool ok = true;

        // ---- boss
        ok &= Rep(ref boss, "box.offset = new Vector2(0f, 1.05f);", "box.offset = new Vector2(0f, 1.05f);\n        EviternoFx.SetLibrary(lib);", "boss-lib");
        ok &= Rep(ref boss, "EviternoFx.Claw(new Vector3(x, groundY, 0f), !flip, Red, 1.1f, 0.45f);", "", "boss-noclaw");

        ok &= Rep(ref boss, "private static Sprite Penance()",
            "private static Sprite Penance() { var f = EviternoFx.PillarFrames(); return f != null && f.Length > 0 ? f[0] : PenanceProcedural(); }\n\n    private static Sprite PenanceProcedural()", "boss-penance");
        ok &= Rep(ref boss, "private static Sprite Ring()",
            "private static Sprite Ring() { var f = EviternoFx.Clip(\"fxShock\"); return f != null && f.Length > 2 ? f[2] : RingProcedural(); }\n\n    private static Sprite RingProcedural()", "boss-ring");
        ok &= Rep(ref boss, "private static Sprite Cage()",
            "private static Sprite Cage() { var c = EviternoFx.Single(\"fxCage\"); return c != null ? c : CageProcedural(); }\n\n    private static Sprite CageProcedural()", "boss-cage");

        ok &= Rep(ref boss, "s.sprite = Penance();",
            "s.sprite = Penance(); s.frames = EviternoFx.PillarFrames(); if (s.frames != null) { s.fps = 12f; s.fullScale = 1.75f; s.fullScaleX = 1.1f; s.warnScale = 0.9f; }", "boss-penance-use");
        ok &= Rep(ref boss, "s.sprite = Cage();",
            "s.sprite = Cage(); if (s.sprite != null) { float ck = 5f / Mathf.Max(0.1f, s.sprite.bounds.size.y); go.transform.localScale = new Vector3(ck, ck, 1f); }", "boss-cage-use");

        int a = boss.IndexOf("    private IEnumerator BoltStrike(float x, float warn)");
        int b = boss.IndexOf("    // Vanishes, reappears across the arena");
        if (a < 0 || b < 0 || b < a) { log.AppendLine("FAIL bolt markers"); ok = false; }
        else
        {
            string bolt = @"    private IEnumerator BoltStrike(float x, float warn)
    {
        x = Mathf.Clamp(x, arenaMinX + 1f, arenaMaxX - 1f);
        var warnFx = Fx(""redEnergy"", new Vector3(x, groundY + 0.2f, 0f), 18f, 1.8f, false, true, 12);
        SndAt(RadamesAudio.Id.PillarWarn, x, 0.8f, 1.2f);
        EviternoFx.TelegraphColumn(x, groundY, ceilingY + 5f, warn / TempoNow);
        yield return new WaitForSeconds(warn / TempoNow);
        if (warnFx != null) Destroy(warnFx.gameObject);
        if (state == State.Dead) yield break;

        // the game's own lightning strike frames (red), stacked up to the ceiling
        var bs = EviternoFx.BoltFrames();
        var go = new GameObject(""EviternoBolt"");
        go.transform.position = new Vector3(x, groundY, 0f);
        var segs = new List<SpriteRenderer>();
        float segH = 5f;
        int count = Mathf.CeilToInt((ceilingY + 5f - groundY) / segH);
        for (int i = 0; i < count; i++)
        {
            var sgo = new GameObject(""Seg"");
            sgo.transform.SetParent(go.transform, false);
            sgo.transform.localPosition = new Vector3(0f, i * segH, 0f);
            sgo.transform.localScale = new Vector3(i % 2 == 0 ? 1.1f : -1.1f, 1.1f, 1f);
            var ssr = sgo.AddComponent<SpriteRenderer>();
            ssr.sortingOrder = 14;
            segs.Add(ssr);
        }
        SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, 1.3f);
        EviternoFx.Crystal(x, groundY);
        EviternoFx.Flash(new Vector3(x, groundY + 0.5f, 0f), new Color(1f, 0.6f, 0.65f, 1f), 4f, 0.25f);
        EviternoFx.Shock(new Vector3(x, groundY + 0.1f, 0f), Red, 0.5f, 4f, 0.4f);
        EviternoFx.Sparks(new Vector3(x, groundY + 0.3f, 0f), 0f, 12, Red, 9f);
        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.6f, 1.6f);
        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), 4, 6f);
        EviternoFx.ScreenFlash(new Color(1f, 0.35f, 0.4f), 0.22f, 0.3f);
        Shake(0.22f, 0.35f);

        float t = 0f;
        bool hit = false;
        while (t < 0.42f)
        {
            t += Time.deltaTime;
            float al = t > 0.3f ? Mathf.Clamp01(1f - (t - 0.3f) / 0.12f) : 1f;
            if (bs != null && bs.Length > 0)
            {
                var spr = bs[Mathf.Min(bs.Length - 1, Mathf.FloorToInt(t * 19f))];
                foreach (var s in segs) { s.sprite = spr; s.color = new Color(1f, 1f, 1f, al); }
            }
            if (!hit && t < 0.3f && PlayerAlive && playerCol != null)
            {
                var bb = new Bounds(new Vector3(x, groundY + 4.5f, 0f), new Vector3(1.2f, 10f, 50f));
                if (bb.Intersects(playerCol.bounds))
                {
                    hit = true;
                    player.TakeDamage(dmgBolt, Mathf.Sign(player.transform.position.x - x));
                }
            }
            yield return null;
        }
        Destroy(go);
    }

";
            boss = boss.Substring(0, a) + bolt + boss.Substring(b);
        }

        // ---- hazards (animated pillars)
        ok &= Rep(ref haz, "public float fullScale = 1f;", "public float fullScale = 1f;\n    public float fullScaleX = -1f;\n    public float warnScale = 1.4f;\n    public Sprite[] frames;\n    public float fps = 12f;", "haz-fields");
        ok &= Rep(ref haz, "w.transform.localScale = new Vector3(1.4f, 1.4f, 1f);", "w.transform.localScale = new Vector3(warnScale, warnScale, 1f);", "haz-warn");
        ok &= Rep(ref haz, "sr.enabled = true;", "sr.enabled = true;\n            if (frames != null && frames.Length > 0) sr.sprite = frames[Mathf.Min(frames.Length - 1, Mathf.FloorToInt(u * fps))];", "haz-anim");
        ok &= Rep(ref haz, "transform.localScale = new Vector3(fullScale, fullScale * Mathf.Max(0.05f, k), 1f);", "transform.localScale = new Vector3(fullScaleX > 0f ? fullScaleX : fullScale, fullScale * Mathf.Max(0.05f, k), 1f);", "haz-scale");

        // ---- builder keeps working with the extra clips
        ok &= Rep(ref bld, "foreach (var k in EviternoSlicer.Sheets.Keys)", "foreach (var k in EviternoSlicer.AllClipNames())", "builder");

        if (!ok) return "ABORTED, nothing written:\n" + log;

        string bak = root + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(bossPath, bak + "/EviternoBoss.v2.cs.bak", true);
        File.Copy(hazPath, bak + "/EviternoHazards.v2.cs.bak", true);
        File.WriteAllText(bossPath, boss);
        File.WriteAllText(hazPath, haz);
        File.WriteAllText(bldPath, bld);
        return "OK: patched boss, hazards, builder";
    }
}
