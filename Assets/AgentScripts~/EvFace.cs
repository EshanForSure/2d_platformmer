using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class EvFace
{
    static Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

    static bool[,] Mask(Sprite s, out int w, out int h)
    {
        string path = AssetDatabase.GetAssetPath(s.texture);
        Texture2D t;
        if (!cache.TryGetValue(path, out t))
        {
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(t, File.ReadAllBytes(path));
            cache[path] = t;
        }
        var r = s.textureRect;
        int x0 = Mathf.RoundToInt(r.x), y0 = Mathf.RoundToInt(r.y);
        w = Mathf.RoundToInt(r.width); h = Mathf.RoundToInt(r.height);
        var px = t.GetPixels(x0, y0, w, h);
        var m = new bool[w, h];
        int minx = w, maxx = -1, miny = h, maxy = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[y * w + x].a > 0.3f) { m[x, y] = true; if (x < minx) minx = x; if (x > maxx) maxx = x; if (y < miny) miny = y; if (y > maxy) maxy = y; }
        if (maxx < 0) { w = h = 0; return m; }
        int bw = maxx - minx + 1, bh = maxy - miny + 1;
        var c = new bool[bw, bh];
        for (int y = 0; y < bh; y++) for (int x = 0; x < bw; x++) c[x, y] = m[minx + x, miny + y];
        w = bw; h = bh;
        return c;
    }

    static string Ascii(Sprite s, int cols)
    {
        int w, h; var m = Mask(s, out w, out h);
        if (w == 0) return "(empty)";
        int rows = Mathf.Max(1, Mathf.RoundToInt(cols * (float)h / w * 0.5f));
        var sb = new StringBuilder();
        sb.AppendLine("bbox " + w + "x" + h);
        for (int ry = rows - 1; ry >= 0; ry--)
        {
            for (int cx = 0; cx < cols; cx++)
            {
                int xa = cx * w / cols, xb = Mathf.Max(xa + 1, (cx + 1) * w / cols);
                int ya = ry * h / rows, yb = Mathf.Max(ya + 1, (ry + 1) * h / rows);
                int on = 0, tot = 0;
                for (int y = ya; y < yb && y < h; y++) for (int x = xa; x < xb && x < w; x++) { tot++; if (m[x, y]) on++; }
                sb.Append(on == 0 ? ' ' : (on * 2 >= tot ? '#' : '+'));
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string Dump()
    {
        var log = new List<string>();
        var idle = EviternoSlicer.Get("mIdle", log);
        var intro = EviternoSlicer.Get("mIntro", log);
        var sb = new StringBuilder();
        sb.AppendLine("idle frames " + idle.Length + ", intro frames " + intro.Length);
        sb.AppendLine("== mIdle[0] (faces LEFT in game)"); sb.Append(Ascii(idle[0], 46));
        sb.AppendLine("== mIntro[0] seated"); sb.Append(Ascii(intro[0], 46));
        sb.AppendLine("== mIntro[40]"); sb.Append(Ascii(intro[40], 46));
        sb.AppendLine("== mIntro[59]"); sb.Append(Ascii(intro[59], 46));
        return sb.ToString();
    }
}
