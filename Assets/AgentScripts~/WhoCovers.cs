using System.Text;
using UnityEngine;

public static class WhoCovers
{
    static string P(Transform t) { string s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

    public static string Run()
    {
        var sb = new StringBuilder();
        var area = new Bounds(new Vector3(56f, -1f, 0f), new Vector3(14f, 8f, 100f));
        foreach (var sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (sr.sprite == null || !sr.bounds.Intersects(area)) continue;
            var b = sr.bounds;
            if (b.size.x > 60f) continue;
            sb.Append(P(sr.transform)).Append(" spr=").Append(sr.sprite.name).Append(" ord=").Append(sr.sortingOrder).Append(" layer=").Append(sr.sortingLayerName)
              .Append(" x[").Append(b.min.x.ToString("0.#")).Append(',').Append(b.max.x.ToString("0.#")).Append("] y[").Append(b.min.y.ToString("0.#")).Append(',').Append(b.max.y.ToString("0.#")).Append("]\n");
        }
        return sb.ToString();
    }
}
