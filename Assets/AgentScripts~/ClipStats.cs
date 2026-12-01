using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class ClipStats
{
    public static string Run()
    {
        var sb = new StringBuilder();
        foreach (var k in new[] { "sAtk3Ant", "sAtk3Vfx1", "sAtk3Vfx2", "sSprintVfx", "sTrail", "redEnergy", "sWave", "bombSmall", "bombExplosion", "sTele", "mTele", "hitable" })
        {
            var fr = EviternoSlicer.Get(k);
            if (fr == null || fr.Length == 0) { sb.Append(k).Append(": none\n"); continue; }
            double r = 0, g = 0, b = 0, a = 0;
            string path = AssetDatabase.GetAssetPath(fr[0]);
            var tex = fr[0].texture;
            var rd = RenderTexture.GetTemporary(tex.width, tex.height, 0);
            Graphics.Blit(tex, rd);
            var prev = RenderTexture.active; RenderTexture.active = rd;
            var cp = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            cp.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0); cp.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rd);
            foreach (var p in cp.GetPixels32()) { if (p.a < 40) continue; r += p.r * p.a; g += p.g * p.a; b += p.b * p.a; a += p.a; }
            if (a < 1) a = 1;
            Object.DestroyImmediate(cp);
            sb.Append(k).Append(": ").Append(fr.Length).Append(" frames; size first ").Append(Sz(fr[0])).Append(" mid ").Append(Sz(fr[fr.Length / 2])).Append(" last ").Append(Sz(fr[fr.Length - 1]))
              .Append("; mid bounds center (").Append(fr[fr.Length / 2].bounds.center.x.ToString("0.0")).Append(',').Append(fr[fr.Length / 2].bounds.center.y.ToString("0.0")).Append(")")
              .Append("; avgRGB ").Append((int)(r / a)).Append(',').Append((int)(g / a)).Append(',').Append((int)(b / a)).Append('\n');
        }
        return sb.ToString();
    }

    static string Sz(Sprite s) { return s.bounds.size.x.ToString("0.0") + "x" + s.bounds.size.y.ToString("0.0"); }
}
