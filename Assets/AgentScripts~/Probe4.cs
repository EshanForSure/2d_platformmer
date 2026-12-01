using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

public static class Probe4
{
    public static string Run()
    {
        var sb = new StringBuilder();
        string root = "Assets/Export/blasphemos/Assets/#Art/Sprites/";
        string[] items = {
            "_TEMP/VFXs/lightningBolt_fxs", "Bosses/BS01 Radames/BS01Radames_CristalPillar", "Bosses/BS01 Radames/RockRadames-Sheet",
            "_TEMP/VFXs/wallCrumble_dust_big", "_TEMP/VFXs/groundSparks", "_TEMP/VFXs/BloodSplattersV3"
        };
        foreach (var it in items)
        {
            string dir = Path.GetDirectoryName(root + it).Replace('\\', '/');
            string name = Path.GetFileName(it);
            var d = new SortedDictionary<int, string>();
            var re = new Regex("^" + Regex.Escape(name) + "_(\\d+)\\.json$");
            foreach (var jf in Directory.GetFiles(dir, name + "_*.json"))
            {
                var mm = re.Match(Path.GetFileName(jf));
                if (!mm.Success) continue;
                string j = File.ReadAllText(jf);
                var m = Regex.Match(j, "\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([\\d.]+),\\s*\"m_Width\":\\s*([\\d.]+),\\s*\"m_X\":\\s*([\\d.]+),\\s*\"m_Y\":\\s*([\\d.]+)");
                var pv = Regex.Match(j, "\"m_Pivot\":\\s*\\{\\s*\"m_X\":\\s*(-?[\\d.eE+-]+),\\s*\"m_Y\":\\s*(-?[\\d.eE+-]+)");
                if (!m.Success) continue;
                d[int.Parse(mm.Groups[1].Value)] = ((int)float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) + "x" + ((int)float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                    + "@" + ((int)float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)) + "," + ((int)float.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture))
                    + (pv.Success ? " p" + float.Parse(pv.Groups[1].Value, CultureInfo.InvariantCulture).ToString("0.##") + "," + float.Parse(pv.Groups[2].Value, CultureInfo.InvariantCulture).ToString("0.##") : "");
            }
            sb.Append("## ").Append(name).Append('\n');
            foreach (var kv in d) sb.Append(kv.Key).Append(':').Append(kv.Value).Append("  ");
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
