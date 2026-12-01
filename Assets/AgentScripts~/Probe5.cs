using System.Text;
using UnityEditor;
using UnityEngine;

public static class Probe5
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var k in new[] { "cage", "chain", "prison", "gate", "bars", "pilar", "column", "spike", "stalag" })
        {
            var g = AssetDatabase.FindAssets(k + " t:Texture2D", new[] { "Assets/Export/blasphemos/Assets/#Art/Sprites", "Assets/Export/blasphemos/Assets/#Art/Animations/Enemies/Bosses" });
            sb.Append("## ").Append(k).Append(" (").Append(g.Length).Append(")\n");
            int n = 0;
            foreach (var id in g)
            {
                var p = AssetDatabase.GUIDToAssetPath(id).Replace("Assets/Export/blasphemos/Assets/#Art/", "~/");
                sb.Append(p).Append('\n');
                if (++n >= 12) break;
            }
        }
        return sb.ToString();
    }
}
