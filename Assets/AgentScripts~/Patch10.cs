using System.IO;
using UnityEngine;

public static class Patch10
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
        string path = Application.dataPath + "/Scripts/EviternoBoss.cs";
        string s = File.ReadAllText(path);
        bool ok = true;

        ok &= Rep(ref s, "[Range(0.3f, 3f)] public float attackGap = 1f;",
            "[Range(0.3f, 3f)] public float attackGap = 1f;\n" +
            "    [Header(\"Reaction time (player-friendly pacing)\")]\n" +
            "    [Tooltip(\"Multiplies the speed of every attack animation, wait and movement. Lower = longer wind-ups and more time to react. 1 = the old speed.\")]\n" +
            "    [Range(0.4f, 1.2f)] public float reactionScale = 0.8f;\n" +
            "    [Tooltip(\"Multiplies the rest between attacks. Higher = longer breathing room.\")]\n" +
            "    [Range(0.5f, 3f)] public float restScale = 1.25f;\n" +
            "    [Tooltip(\"Seconds he stands and glows before each attack starts, so the next move is announced. 0 = off.\")]\n" +
            "    [Range(0f, 1.5f)] public float tellTime = 0.45f;", "fields");
        ok &= Rep(ref s, "private float TempoNow => tempo * (phase == 2 ? 1.12f : 1f);",
                         "private float TempoNow => tempo * reactionScale * (phase == 2 ? 1.12f : 1f);", "tempo");
        ok &= Rep(ref s, ": UnityEngine.Random.Range(0.7f, 1.2f)) * attackGap;", ": UnityEngine.Random.Range(0.7f, 1.2f)) * attackGap * restScale;", "rest");
        ok &= Rep(ref s, "yield return acts[pick]();", "yield return Tell();\n        yield return acts[pick]();", "tellcall");
        ok &= Rep(ref s, "    private IEnumerator Idle(float seconds, bool watchBehind)",
@"    // A short, visible pause before each attack so the player can see one is coming.
    private IEnumerator Tell()
    {
        if (tellTime <= 0f || state != State.Fighting) yield break;
        FacePlayer();
        Snd(RadamesAudio.Id.ChargeWarn, 0.5f, phase == 1 ? 1.2f : 1.4f);
        EviternoFx.Flash(transform.position + new Vector3(0f, 1.3f, 0f), phase == 1 ? Red : Cyan, 2.4f, tellTime);
        yield return Idle(tellTime * (phase == 2 ? 0.8f : 1f), false);
    }

    private IEnumerator Idle(float seconds, bool watchBehind)", "tellmethod");

        if (!ok) return "ABORTED:\n" + log;
        string bak = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(bak);
        File.Copy(path, bak + "/EviternoBoss.v4.cs.bak", true);
        File.WriteAllText(path, s);
        return "OK";
    }
}
