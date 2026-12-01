using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class Probe2
{
    public static string Run()
    {
        var sb = new StringBuilder();
        string root = "Assets/Export/blasphemos/Assets/#Art/Sprites/";
        foreach (var sub in new[] { "_TEMP/VFXs", "ElementalVFX", "Bosses/BS10 Eviterno", "Bosses/BS01 Radames" })
        {
            string d = root + sub;
            sb.Append("## ").Append(sub).Append('\n');
            if (!Directory.Exists(d)) { sb.Append("(no dir)\n"); continue; }
            foreach (var f in Directory.GetFiles(d, "*.png", SearchOption.TopDirectoryOnly))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                int js = Directory.GetFiles(d, n + "_*.json").Length;
                sb.Append(n).Append(" [").Append(js).Append("]\n");
            }
        }
        string eff = "Assets/Export/blasphemos/Assets/#Effects";
        sb.Append("## #Effects dirs\n");
        if (Directory.Exists(eff)) foreach (var x in Directory.GetDirectories(eff, "*", SearchOption.AllDirectories)) sb.Append(x.Replace(eff, "")).Append('\n');
        return sb.ToString();
    }
}
