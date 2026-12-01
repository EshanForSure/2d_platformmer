using System.IO;
using System.Text;
using UnityEngine;

public static class ShowLines6
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var lines = File.ReadAllLines(Application.dataPath + "/Scripts/Editor/EviternoArenaBuilder.cs");
        for (int i = 452; i < 486 && i < lines.Length; i++) sb.Append(i + 1).Append(": ").Append(lines[i]).Append('\n');
        return sb.ToString();
    }
}
