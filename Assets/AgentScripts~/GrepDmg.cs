using System.IO;
using System.Text;
using UnityEngine;

public static class GrepDmg
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(Application.dataPath + "/Scripts", "*.cs", SearchOption.TopDirectoryOnly))
        {
            var lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                string ll = l.ToLowerInvariant();
                if ((ll.Contains("damage") || ll.Contains("dmg")) && (ll.Contains("public") || ll.Contains("const") || ll.Contains("serializefield") || ll.Contains("takedamage(")) && !ll.Contains("player.takedamage") )
                    sb.Append(Path.GetFileName(f)).Append(':').Append(i + 1).Append(": ").Append(l.Trim()).Append('\n');
            }
        }
        return sb.ToString();
    }
}
