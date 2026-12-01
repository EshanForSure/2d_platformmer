using System.IO;
using System.Text;
using UnityEngine;

public static class GrepIntro
{
    public static string Run()
    {
        var sb = new StringBuilder();
        string[] files = { "EviternoBoss.cs", "EviternoArena.cs", "EviternoZoneTrigger.cs", "CameraFollow.cs" };
        string[] keys = { "intro", "wake", "cinematic", "Intro", "Wake", "Cinematic", "wakeDistance", "state = State", "enum State", "IEnumerator Run", "IEnumerator Main", "mainRoutine =", "FightStart", "Shot", "letterbox", "Letterbox" };
        foreach (var fn in files)
        {
            var lines = File.ReadAllLines(Application.dataPath + "/Scripts/" + fn);
            for (int i = 0; i < lines.Length; i++)
                foreach (var k in keys)
                    if (lines[i].Contains(k)) { sb.Append(fn).Append(':').Append(i + 1).Append(": ").Append(lines[i].Trim()).Append('\n'); break; }
        }
        return sb.ToString();
    }
}
