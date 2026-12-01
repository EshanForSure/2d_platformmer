#if UNITY_EDITOR
using System.Text;
using UnityEngine;

public static class RadamesInfo
{
    public static string Dump()
    {
        var sb = new StringBuilder();
        foreach (var k in RadamesSlicer.Sheets.Keys)
        {
            var f = RadamesSlicer.Get(k);
            float mw = 0, mh = 0; float px = 0, py = 0;
            foreach (var s in f) { mw = Mathf.Max(mw, s.rect.width); mh = Mathf.Max(mh, s.rect.height); }
            if (f.Length > 0) { px = f[0].pivot.x; py = f[0].pivot.y; }
            sb.AppendLine(k + ": " + f.Length + " frames, max " + mw + "x" + mh + " px = " + (mw / 32f).ToString("0.0") + "x" + (mh / 32f).ToString("0.0") + " u");
        }
        return sb.ToString();
    }
}
#endif
