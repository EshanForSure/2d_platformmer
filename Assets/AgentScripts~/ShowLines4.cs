using System.IO;
using System.Text;
using UnityEngine;

public static class ShowLines4
{
    public static string Run()
    {
        var sb = new StringBuilder();
        string[] files = { "EviternoBoss.cs", "RadamesBoss.cs", "BossController.cs", "FlagellantEnemy.cs", "PlayerController.cs" };
        foreach (var f in files)
        {
            var lines = File.ReadAllLines(Application.dataPath + "/Scripts/" + f);
            sb.Append("### ").Append(f).Append('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Contains("maxHealth") || l.Contains("public void TakeDamage") || l.Contains("HitDamage") || l.Contains("phaseTwoAt") || l.Contains("health ="))
                    sb.Append(i + 1).Append(": ").Append(l.Trim()).Append('\n');
            }
        }
        return sb.ToString();
    }
}
