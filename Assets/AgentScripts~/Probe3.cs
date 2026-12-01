using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

public static class Probe3
{
    public static string Run()
    {
        var sb = new StringBuilder();
        string root = "Assets/Export/blasphemos/Assets/#Art/Sprites/";
        string[] items = {
            "_TEMP/VFXs/lightningBolt_fxs", "_TEMP/VFXs/lightning_damageBig", "_TEMP/VFXs/TPO_swordStorm_lightningVFX",
            "_TEMP/VFXs/wallCrumble_dust_big", "_TEMP/VFXs/wallCrumble_dust_small", "_TEMP/VFXs/airJumpSpiralDust",
            "_TEMP/VFXs/groundSparks", "_TEMP/VFXs/BloodSplatters", "_TEMP/VFXs/BloodSplattersV3", "_TEMP/VFXs/Slice_damage",
            "_TEMP/VFXs/Blunt_damageV2", "_TEMP/VFXs/FireMoonSlashVFX", "_TEMP/VFXs/DashCounterSlashVFX", "_TEMP/VFXs/Piercing_damage_big",
            "ElementalVFX/MEM201 Shockwave", "ElementalVFX/ElementalDamage_Fire", "ElementalVFX/ElementalDamage_Electric",
            "Bosses/BS01 Radames/BS01Radames_CristalPillar", "Bosses/BS01 Radames/RockRadames-Sheet", "Bosses/BS01 Radames/cristalprojectile-Sheet",
            "Bosses/BS10 Eviterno/BS10_EviternoSword_5penitencias", "Bosses/BS10 Eviterno/BS10_EviternoSword_waveVFX",
            "Bosses/BS10 Eviterno/BS10_EviternoMage_bombSmall", "Bosses/BS10 Eviterno/red_energy",
            "Bosses/BS10 Eviterno/EviternoProjectilehitable-Sheet", "Bosses/BS10 Eviterno/BS10_EviternoSword_sprintVFX"
        };
        foreach (var it in items)
        {
            string dir = Path.GetDirectoryName(root + it).Replace('\\', '/');
            string name = Path.GetFileName(it);
            string png = dir + "/" + name + ".png";
            if (!File.Exists(png)) { sb.Append(name).Append(": MISSING\n"); continue; }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(png));
            var px = tex.GetPixels32();
            double r = 0, g = 0, b = 0, a = 0;
            foreach (var p in px) { if (p.a < 30) continue; r += p.r * p.a; g += p.g * p.a; b += p.b * p.a; a += p.a; }
            if (a < 1) a = 1;
            var sizes = new List<string>();
            int n = 0; float maxW = 0, maxH = 0;
            var re = new Regex("^" + Regex.Escape(name) + "_(\\d+)\\.json$");
            foreach (var jf in Directory.GetFiles(dir, name + "_*.json"))
            {
                if (!re.IsMatch(Path.GetFileName(jf))) continue;
                var m = Regex.Match(File.ReadAllText(jf), "\"m_Rect\":\\s*\\{\\s*\"m_Height\":\\s*([\\d.]+),\\s*\"m_Width\":\\s*([\\d.]+)");
                if (!m.Success) continue;
                float h = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), w = float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                n++; if (w > maxW) maxW = w; if (h > maxH) maxH = h;
                if (sizes.Count < 2) sizes.Add(w + "x" + h);
            }
            sb.Append(name).Append(" | tex ").Append(tex.width).Append("x").Append(tex.height)
              .Append(" | frames ").Append(n).Append(" max ").Append(maxW).Append("x").Append(maxH)
              .Append(" | avgRGB ").Append((int)(r / a)).Append(",").Append((int)(g / a)).Append(",").Append((int)(b / a)).Append('\n');
        }
        return sb.ToString();
    }
}
