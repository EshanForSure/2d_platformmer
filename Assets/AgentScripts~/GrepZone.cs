using System.IO;
using System.Text;
using UnityEngine;

public static class GrepZone
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(Application.dataPath + "/Scripts", "*.cs", SearchOption.AllDirectories))
        {
            var lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Contains("EviternoZone") || l.Contains("PathEnter") || l.Contains("Path_Ground") || l.Contains("ClimbExit") || l.Contains("Wall_R_Upper"))
                    sb.Append(Path.GetFileName(f)).Append(':').Append(i + 1).Append(": ").Append(l.Trim()).Append('\n');
            }
        }
        return sb.ToString();
    }
}
