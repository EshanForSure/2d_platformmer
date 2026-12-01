using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SceneProbe
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        sb.Append("roots: ");
        foreach (var r in scene.GetRootGameObjects()) sb.Append(r.name).Append(" | ");
        sb.Append('\n');
        foreach (var t in new[] { typeof(CrumbleSlab), typeof(CollapseRoom), typeof(BossGate), typeof(CameraFollow) })
        {
            var objs = Object.FindObjectsByType(t, FindObjectsInactive.Include, FindObjectsSortMode.None);
            sb.Append("## ").Append(t.Name).Append(" x").Append(objs.Length).Append('\n');
            foreach (var o in objs.Take(40))
            {
                var c = (Component)o;
                var p = c.transform.position;
                var col = c.GetComponent<Collider2D>();
                sb.Append(GetPath(c.transform)).Append(" pos=(").Append(p.x.ToString("0.##")).Append(',').Append(p.y.ToString("0.##")).Append(")");
                if (col != null) sb.Append(" bounds x[").Append(col.bounds.min.x.ToString("0.##")).Append(',').Append(col.bounds.max.x.ToString("0.##")).Append("] y[").Append(col.bounds.min.y.ToString("0.##")).Append(',').Append(col.bounds.max.y.ToString("0.##")).Append("]");
                sb.Append('\n');
            }
        }
        return sb.ToString();
    }

    static string GetPath(Transform t)
    {
        string s = t.name;
        while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }
}
