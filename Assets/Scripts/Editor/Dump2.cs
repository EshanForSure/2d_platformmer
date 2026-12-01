using UnityEngine;
using UnityEditor;

public static class Dump2
{
    public static string Frame(float cx, float cy, float size)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return "no scene view";
        sv.in2DMode = true;
        sv.LookAt(new Vector3(cx, cy, 0f), Quaternion.identity, size, true, true);
        sv.Repaint();
        return "ok";
    }
}
