using System.IO;
using System.Text;
using UnityEngine;

public static class GrepHide
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var p = Application.dataPath + "/Scripts/Editor/EviternoArenaBuilder.cs";
        var lines = File.ReadAllLines(p);
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i];
            if (l.Contains("hideOnEnter") || l.Contains("HideOnEnter") || l.Contains("hide") || l.Contains("Hide"))
                sb.Append(i + 1).Append(": ").Append(l.Trim()).Append('\n');
        }
        var z = File.ReadAllLines(Application.dataPath + "/Scripts/EviternoZone.cs");
        for (int i = 0; i < z.Length; i++)
            if (z[i].Contains("hide") || z[i].Contains("Hide")) sb.Append("Zone ").Append(i + 1).Append(": ").Append(z[i].Trim()).Append('\n');
        return sb.ToString();
    }
}
