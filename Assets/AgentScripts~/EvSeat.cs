using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class EvSeat
{
    // opaque-pixel bounding box of a sprite, as an offset from its pivot in world units (unflipped)
    static string Box(Sprite s)
    {
        string path = AssetDatabase.GetAssetPath(s.texture);
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        ImageConversion.LoadImage(t, File.ReadAllBytes(path));
        var r = s.textureRect;
        int x0 = Mathf.RoundToInt(r.x), y0 = Mathf.RoundToInt(r.y), w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        var px = t.GetPixels(x0, y0, w, h);
        int minx = w, maxx = -1, miny = h, maxy = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (px[y * w + x].a > 0.3f) { if (x < minx) minx = x; if (x > maxx) maxx = x; if (y < miny) miny = y; if (y > maxy) maxy = y; }
        float ppu = s.pixelsPerUnit;
        Vector2 pv = s.pivot;
        return s.name + " ppu=" + ppu + " pivot(px)=" + pv + " opaque x[" + ((minx - pv.x) / ppu).ToString("F2") + ".." + ((maxx + 1 - pv.x) / ppu).ToString("F2") +
               "] centreX=" + (((minx + maxx + 1) * 0.5f - pv.x) / ppu).ToString("F2") + " y[" + ((miny - pv.y) / ppu).ToString("F2") + ".." + ((maxy + 1 - pv.y) / ppu).ToString("F2") + "]";
    }

    public static string Run()
    {
        var log = new List<string>();
        var intro = EviternoSlicer.Get("mIntro", log);
        var sb = new StringBuilder();
        foreach (int i in new[] { 0, 6, 12, 13, 30, 59 }) sb.AppendLine("mIntro[" + i + "] " + Box(intro[i]));
        var idle = EviternoSlicer.Get("mIdle", log);
        sb.AppendLine("mIdle[0] " + Box(idle[0]));
        var sidle = EviternoSlicer.Get("sIdle", log);
        sb.AppendLine("sIdle[0] " + Box(sidle[0]));
        return sb.ToString();
    }

    // where things are in the open scene
    public static string Scene()
    {
        var sb = new StringBuilder();
        var boss = Object.FindAnyObjectByType<EviternoBoss>();
        if (boss != null)
        {
            sb.AppendLine("boss pos " + boss.transform.position + " throneRef=" + (boss.throne != null ? boss.throne.position.ToString() : "null") + " seatOffset=" + boss.seatOffset);
        }
        foreach (var r in Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude))
            if (r.name == "Throne" || r.name == "Tombs")
                sb.AppendLine(r.name + " x[" + r.bounds.min.x.ToString("F2") + ".." + r.bounds.max.x.ToString("F2") + "] centre " + r.bounds.center + " y[" + r.bounds.min.y.ToString("F2") + ".." + r.bounds.max.y.ToString("F2") + "]");
        return sb.ToString();
    }
}
