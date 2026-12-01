using UnityEngine;
using System.Text;

public static class Dump1
{
    static string Info(Transform t)
    {
        var sb = new StringBuilder();
        sb.Append(t.name + " pos=" + t.position.ToString("F2") + " scl=" + t.lossyScale.ToString("F2"));
        var sr = t.GetComponent<SpriteRenderer>();
        if (sr) sb.Append(" sprite=" + (sr.sprite ? sr.sprite.name : "null") + " layer=" + sr.sortingLayerName + "/" + sr.sortingOrder + " enabled=" + sr.enabled + " size=" + sr.bounds.size.ToString("F2") + " draw=" + sr.drawMode);
        var bc = t.GetComponent<BoxCollider2D>();
        if (bc) sb.Append(" box size=" + bc.size + " off=" + bc.offset + " trig=" + bc.isTrigger + " goLayer=" + LayerMask.LayerToName(t.gameObject.layer));
        return sb.ToString();
    }

    public static string Main()
    {
        var sb = new StringBuilder();
        var pal = Object.FindAnyObjectByType<BuildingBlocksPalette>();
        sb.AppendLine("palette root pos " + pal.transform.position + " childCount " + pal.transform.childCount);
        sb.AppendLine("== palette children with '(1)' in name or located in x 0..120,y -40..30 region ==");
        foreach (Transform c in pal.transform)
        {
            var p = c.position;
            if (c.name.Contains("(1)") || (p.x > 0f && p.x < 120f && p.y > -40f && p.y < 30f)) sb.AppendLine(Info(c));
        }
        sb.AppendLine("== BossArena/Arena children ==");
        var arena = GameObject.Find("BossArena");
        foreach (Transform c in arena.transform.GetChild(0))
        {
            if (c.name == "HoodedFigures") continue;
            sb.AppendLine(Info(c));
            foreach (Transform cc in c) sb.AppendLine("    " + Info(cc));
        }
        sb.AppendLine("== other BossArena children ==");
        foreach (Transform c in arena.transform) if (c.name != "Arena") sb.AppendLine(Info(c));
        sb.AppendLine("== CollapseRoom children ==");
        var cr = GameObject.Find("CollapseRoom");
        sb.AppendLine(Info(cr.transform));
        foreach (Transform c in cr.transform) { sb.AppendLine(Info(c)); foreach (Transform cc in c) sb.AppendLine("    " + Info(cc)); }
        var sg = GameObject.Find("SlabRoom_Gate");
        sb.AppendLine(Info(sg.transform));
        return sb.ToString();
    }
}
