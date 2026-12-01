using System.Text;
using UnityEditor;
using UnityEngine;

public static class Probe
{
    public static string Run()
    {
        var sb = new StringBuilder();
        string[] keys = { "lightning", "rayo", "thunder", "pillar", "penit", "cage", "jaula", "crystal", "debris", "rock", "dust", "spark", "smoke", "blood", "shockwave", "ember", "slash", "hit" };
        foreach (var k in keys)
        {
            var g = AssetDatabase.FindAssets(k + " t:Texture2D", new[] { "Assets" });
            sb.Append("## ").Append(k).Append(" (").Append(g.Length).Append(")\n");
            int n = 0;
            foreach (var id in g)
            {
                var p = AssetDatabase.GUIDToAssetPath(id);
                if (p.Contains("/Baked/") || p.Contains("Bosses") || p.Contains("Enemies") || p.Contains("VFX") || p.Contains("FX") || p.Contains("Effects"))
                {
                    sb.Append(p.Replace("Assets/Export/blasphemos/Assets/#Art/", "~/")).Append('\n');
                    if (++n >= 8) break;
                }
            }
        }
        return sb.ToString();
    }
}
