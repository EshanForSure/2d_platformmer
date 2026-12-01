using System.IO;
using System.Text;
using UnityEngine;

public static class ShowLines5
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var lines = File.ReadAllLines(Application.dataPath + "/Scripts/EviternoBoss.cs");
        Dump(sb, lines, 54, 100);
        Dump(sb, lines, 385, 440);
        Dump(sb, lines, 559, 640);
        return sb.ToString();
    }

    static void Dump(StringBuilder sb, string[] lines, int a, int b)
    {
        sb.Append("### ").Append(a).Append('\n');
        for (int i = a - 1; i < b && i < lines.Length; i++) sb.Append(i + 1).Append(": ").Append(lines[i]).Append('\n');
    }
}
