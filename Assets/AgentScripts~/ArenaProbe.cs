using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ArenaProbe
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        sb.Append("roots: ");
        foreach (var r in scene.GetRootGameObjects()) sb.Append(r.name).Append(" | ");
        sb.Append("\n");
        foreach (var r in scene.GetRootGameObjects())
            if (r.name == "BossArena" || r.name == "BossEntrance") Dump(sb, r.transform, 0);
        return sb.ToString();
    }

    static void Dump(StringBuilder sb, Transform t, int d)
    {
        if (d > 4) return;
        sb.Append(new string(' ', d * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : "(off)").Append(" p=(").Append(t.position.x.ToString("0.#")).Append(',').Append(t.position.y.ToString("0.#")).Append(')');
        var sr = t.GetComponent<SpriteRenderer>();
        if (sr != null && sr.sprite != null)
            sb.Append(" spr=").Append(sr.sprite.name).Append(" tex=").Append(sr.sprite.texture.name).Append(" x[").Append(sr.bounds.min.x.ToString("0.#")).Append(',').Append(sr.bounds.max.x.ToString("0.#")).Append("] y[").Append(sr.bounds.min.y.ToString("0.#")).Append(',').Append(sr.bounds.max.y.ToString("0.#")).Append("] ord=").Append(sr.sortingOrder).Append(sr.flipX ? " flipX" : "");
        var col = t.GetComponent<Collider2D>();
        if (col != null) sb.Append(" col x[").Append(col.bounds.min.x.ToString("0.#")).Append(',').Append(col.bounds.max.x.ToString("0.#")).Append("] y[").Append(col.bounds.min.y.ToString("0.#")).Append(',').Append(col.bounds.max.y.ToString("0.#")).Append("]");
        sb.Append('\n');
        if (t.childCount > 40) { sb.Append(new string(' ', d * 2 + 2)).Append("(").Append(t.childCount).Append(" children)\n"); return; }
        foreach (Transform c in t) Dump(sb, c, d + 1);
    }
}
