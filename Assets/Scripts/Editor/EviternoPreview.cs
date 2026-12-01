#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Lays out the numbered frames of a sliced Eviterno clip in a grid under a dedicated camera ("__EvCam"),
// so a screenshot shows which frames belong to which animation.
public static class EviternoPreview
{
    public static string Show(string clip, int from, int to, int cols, bool flipBg = false)
    {
        var fr = EviternoSlicer.Get(clip);
        if (fr == null || fr.Length == 0) return "no frames for " + clip;
        to = Mathf.Min(to, fr.Length - 1);
        Clear();

        float minX = 1e9f, maxX = -1e9f, minY = 1e9f, maxY = -1e9f;
        for (int i = from; i <= to; i++)
        {
            var b = fr[i].bounds;
            minX = Mathf.Min(minX, b.min.x); maxX = Mathf.Max(maxX, b.max.x);
            minY = Mathf.Min(minY, b.min.y); maxY = Mathf.Max(maxY, b.max.y);
        }
        float cw = maxX - minX + 0.3f, ch = maxY - minY + 0.9f;
        int n = to - from + 1, rows = (n + cols - 1) / cols;

        var root = new GameObject("__EvPrev");
        root.transform.position = new Vector3(2000f, 2000f, 0f);
        var white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        for (int k = 0; k < n; k++)
        {
            int col = k % cols, row = k / cols;
            var origin = root.transform.position + new Vector3(col * cw, -row * ch, 0f);

            var bg = new GameObject("bg");
            bg.transform.SetParent(root.transform, true);
            bg.transform.position = origin + new Vector3(cw / 2f, ch / 2f, 1f);
            bg.transform.localScale = new Vector3(cw - 0.06f, ch - 0.06f, 1f);
            var bsr = bg.AddComponent<SpriteRenderer>();
            bsr.sprite = white;
            bsr.color = (col + row) % 2 == 0 ? new Color(0.30f, 0.32f, 0.36f) : new Color(0.24f, 0.26f, 0.30f);
            bsr.sortingOrder = -1;

            var g = new GameObject("f" + (from + k));
            g.transform.SetParent(root.transform, true);
            g.transform.position = origin + new Vector3(-minX + 0.15f, -minY + 0.15f, 0f);
            var sr = g.AddComponent<SpriteRenderer>();
            sr.sprite = fr[from + k];
            sr.sortingOrder = 1;

            var t = new GameObject("t");
            t.transform.SetParent(root.transform, true);
            t.transform.position = origin + new Vector3(0.1f, ch - 0.1f, -1f);
            var tm = t.AddComponent<TextMesh>();
            tm.text = (from + k).ToString();
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = 0.12f;
            tm.anchor = TextAnchor.UpperLeft;
            tm.color = Color.yellow;
            var mr = t.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = 5;
        }

        var camGo = new GameObject("__EvCam");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f);
        float gw = cols * cw, gh = rows * ch;
        cam.orthographicSize = Mathf.Max(gh / 2f, gw / (2f * (16f / 9f))) * 1.02f;
        camGo.transform.position = root.transform.position + new Vector3(gw / 2f, -gh / 2f + ch, -10f);
        cam.depth = 100;
        return clip + " frames " + from + ".." + to + " cell " + cw.ToString("0.0") + "x" + ch.ToString("0.0") + " units";
    }

    public static void Clear()
    {
        foreach (var n in new[] { "__EvPrev", "__EvCam" })
        {
            var g = GameObject.Find(n);
            while (g != null) { Object.DestroyImmediate(g); g = GameObject.Find(n); }
        }
    }
}
#endif
