#if UNITY_EDITOR
using System.Text;
using UnityEngine;

public static class SceneDump
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var n in new[] { "Level/Backgrounds/Ground_Main", "Player", "Flagellant", "Level/Backgrounds/Ground_Main/GroundBlocks/Block_0", "Global Light 2D", "Main Camera" })
        {
            var go = GameObject.Find(n);
            if (go == null) { sb.AppendLine(n + " null"); continue; }
            var t = go.transform;
            sb.AppendLine(n + " pos " + t.position + " scale " + t.localScale + " layer " + LayerMask.LayerToName(go.layer) + " tag " + go.tag);
            var bc = go.GetComponent<BoxCollider2D>();
            if (bc) sb.AppendLine("   box size " + bc.size + " off " + bc.offset);
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr) sb.AppendLine("   sprite " + (sr.sprite ? sr.sprite.name : "null") + " order " + sr.sortingOrder + " layer " + sr.sortingLayerName);
            var cam = go.GetComponent<Camera>();
            if (cam) sb.AppendLine("   ortho " + cam.orthographic + " size " + cam.orthographicSize + " bg " + cam.backgroundColor);
        }
        var lg = Object.FindAnyObjectByType<LevelGenerator>();
        sb.AppendLine("LevelGenerator " + (lg != null));
        var l2d = GameObject.Find("Global Light 2D").GetComponent<UnityEngine.Rendering.Universal.Light2D>();
        sb.AppendLine("global light intensity " + l2d.intensity + " color " + l2d.color);
        var pc = GameObject.Find("Player").GetComponent<PlayerController>();
        sb.AppendLine("player box " + GameObject.Find("Player").GetComponent<BoxCollider2D>().size);
        foreach (var l in System.Linq.Enumerable.Range(0, 32)) { var nm = LayerMask.LayerToName(l); if (nm != "") sb.Append(l + ":" + nm + " "); }
        return sb.ToString();
    }
}
#endif
