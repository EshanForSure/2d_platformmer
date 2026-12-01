using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class FindEntranceAssets
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var guid in AssetDatabase.FindAssets("alhambra_entrance t:Texture2D"))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(p) as TextureImporter;
            var sprites = AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>().ToArray();
            sb.Append(p).Append(" | sprites ").Append(sprites.Length);
            if (imp != null) sb.Append(" | ppu ").Append(imp.spritePixelsPerUnit).Append(" filter ").Append(imp.filterMode).Append(" comp ").Append(imp.textureCompression).Append(" mode ").Append(imp.spriteImportMode);
            sb.Append('\n');
            foreach (var s in sprites.OrderBy(x => x.name).Take(40)) sb.Append("   ").Append(s.name).Append(' ').Append(s.rect.width).Append('x').Append(s.rect.height).Append(" pivot ").Append(s.pivot.x.ToString("0.#")).Append(',').Append(s.pivot.y.ToString("0.#")).Append('\n');
        }
        foreach (var guid in AssetDatabase.FindAssets("entrance t:Texture2D"))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.Contains("alhambra_entrance")) continue;
            sb.Append("other: ").Append(p).Append('\n');
        }
        return sb.ToString();
    }
}
