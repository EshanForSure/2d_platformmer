using System.IO;
using System.Text;
using UnityEngine;

public static class ShowLines2
{
    public static string Run()
    {
        var sb = new StringBuilder();
        Dump(sb, "EviternoBoss.cs", 36, 60);
        Dump(sb, "EviternoBoss.cs", 268, 350);
        Dump(sb, "EviternoBoss.cs", 450, 530);
        Dump(sb, "EviternoBoss.cs", 1370, 1440);
        return sb.ToString();
    }

    static void Dump(StringBuilder sb, string file, int a, int b)
    {
        var lines = File.ReadAllLines(Application.dataPath + "/Scripts/" + file);
        sb.Append("### ").Append(file).Append(' ').Append(a).Append('\n');
        for (int i = a - 1; i < b && i < lines.Length; i++) sb.Append(i + 1).Append(": ").Append(lines[i]).Append('\n');
    }
}
