using System.IO;
using System.Text;
using UnityEngine;

public static class ShowLines
{
    public static string Run()
    {
        var sb = new StringBuilder();
        Dump(sb, "EviternoBoss.cs", 1245, 1300);
        Dump(sb, "RadamesBoss.cs", 759, 800);
        Dump(sb, "BossController.cs", 479, 510);
        Dump(sb, "FlagellantEnemy.cs", 364, 395);
        return sb.ToString();
    }

    static void Dump(StringBuilder sb, string file, int a, int b)
    {
        var lines = File.ReadAllLines(Application.dataPath + "/Scripts/" + file);
        sb.Append("### ").Append(file).Append('\n');
        for (int i = a - 1; i < b && i < lines.Length; i++) sb.Append(i + 1).Append(": ").Append(lines[i]).Append('\n');
    }
}
