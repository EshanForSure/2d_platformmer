using System.IO;
using System.Text;
using UnityEngine;

public static class GrepAll
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains("AgentScripts~")) continue;
            var lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.ToLower().Contains("alhambra") || l.Contains("\"BossEntrance\"") || l.Contains("EntranceBuilding") || l.Contains("MakeBossEntrance"))
                    sb.Append(f.Replace(Application.dataPath, "")).Append(':').Append(i + 1).Append(": ").Append(l.Trim().Length > 220 ? l.Trim().Substring(0, 220) : l.Trim()).Append('\n');
            }
        }
        return sb.ToString();
    }
}
