using System.IO;
using System.Text;
using UnityEngine;

public static class GrepEntrance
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
                if (l.Contains("BossEntrance") || l.Contains("alhambra_entrance") || l.Contains("MakeEntrance") || l.Contains("Pillar_R") || l.Contains("MetalLattice_R") || l.Contains("mossy") )
                    sb.Append(Path.GetFileName(f)).Append(':').Append(i + 1).Append(": ").Append(l.Trim().Length > 200 ? l.Trim().Substring(0, 200) : l.Trim()).Append('\n');
            }
        }
        return sb.ToString();
    }
}
