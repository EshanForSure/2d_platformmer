using UnityEngine;
using System.Text;

public static class AgentDump
{
    public static string Main()
    {
        var sb = new StringBuilder();
        var pal = Object.FindAnyObjectByType<BuildingBlocksPalette>();
        sb.AppendLine("== palette children located in arena region (x 15..70, y -30..20) ==");
        foreach (Transform c in pal.transform)
        {
            var p = c.position;
            if (p.x > 15f && p.x < 70f && p.y > -30f && p.y < 20f) sb.AppendLine(c.name + " " + p.ToString("F2"));
        }
        sb.AppendLine("palette root pos " + pal.transform.position + " childCount " + pal.transform.childCount);

        var sg = GameObject.Find("SlabRoom_Gate");
        if (sg) { var bc = sg.GetComponent<BoxCollider2D>(); sb.AppendLine("SlabRoom_Gate pos=" + sg.transform.position.ToString("F2") + " size=" + bc.size + " off=" + bc.offset + " en=" + bc.enabled + " trig=" + bc.isTrigger + " layer=" + LayerMask.LayerToName(sg.layer)); }
        var gr = GameObject.Find("Gate_Right");
        sb.AppendLine("Gate_Right pos=" + gr.transform.position);

        var cr = Object.FindAnyObjectByType<CollapseRoom>();
        var so = new UnityEditor.SerializedObject(cr);
        var it = so.GetIterator(); it.NextVisible(true);
        while (it.NextVisible(false))
        {
            if (it.propertyType == UnityEditor.SerializedPropertyType.ObjectReference) sb.AppendLine("CollapseRoom." + it.name + " = " + (it.objectReferenceValue ? it.objectReferenceValue.name : "null"));
            else if (it.isArray) sb.AppendLine("CollapseRoom." + it.name + " len=" + it.arraySize);
            else sb.AppendLine("CollapseRoom." + it.name + " = " + (it.propertyType == UnityEditor.SerializedPropertyType.Float ? it.floatValue.ToString() : "?"));
        }

        var rb = Object.FindAnyObjectByType<RadamesBoss>();
        sb.AppendLine("RadamesBoss IsDead=" + rb.IsDead);
        sb.AppendLine("Ground layer idx=" + LayerMask.NameToLayer("Ground"));
        var ez = Object.FindAnyObjectByType<EviternoZone>();
        sb.AppendLine("EviternoZone found=" + (ez != null));
        sb.AppendLine("ArenaExitGates in scene=" + (Object.FindAnyObjectByType<ArenaExitGates>() != null));
        var player = GameObject.Find("Player");
        sb.AppendLine("Player layer=" + LayerMask.LayerToName(player.layer));
        return sb.ToString();
    }
}
