using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SceneProbe2
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        foreach (var r in scene.GetRootGameObjects())
        {
            if (r.name == "EviternoZone" || r.name == "CollapseRoom" || r.name == "BossEntrance" || r.name == "BossArena" || r.name == "Player" || r.name == "Main Camera")
                Dump(sb, r.transform, 0);
        }
        return sb.ToString();
    }

    static void Dump(StringBuilder sb, Transform t, int d)
    {
        if (d > 3) return;
        sb.Append(new string(' ', d * 2)).Append(t.name).Append(" p=(").Append(t.position.x.ToString("0.##")).Append(',').Append(t.position.y.ToString("0.##")).Append(')');
        var comps = t.GetComponents<Component>();
        sb.Append(" [");
        foreach (var c in comps) if (c != null && !(c is Transform)) sb.Append(c.GetType().Name).Append(' ');
        sb.Append(']');
        var col = t.GetComponent<Collider2D>();
        if (col != null) sb.Append(" x[").Append(col.bounds.min.x.ToString("0.#")).Append(',').Append(col.bounds.max.x.ToString("0.#")).Append("] y[").Append(col.bounds.min.y.ToString("0.#")).Append(',').Append(col.bounds.max.y.ToString("0.#")).Append(']');
        var sr = t.GetComponent<SpriteRenderer>();
        if (sr != null && sr.sprite != null) sb.Append(" sr x[").Append(sr.bounds.min.x.ToString("0.#")).Append(',').Append(sr.bounds.max.x.ToString("0.#")).Append(']');
        sb.Append('\n');
        if (t.childCount > 25 && d > 0) { sb.Append(new string(' ', d * 2 + 2)).Append("(").Append(t.childCount).Append(" children)\n"); return; }
        foreach (Transform c in t) Dump(sb, c, d + 1);
    }
}
