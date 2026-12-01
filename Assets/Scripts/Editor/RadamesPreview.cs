#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Developer helper: lays the frames of some Radamés clips out in the scene view so they can be looked at.
public static class RadamesPreview
{
    public static string Show(string[] clips, int perRow, float rowHeight, float colWidth, float ortho)
    {
        Clear();
        var root = new GameObject("__RadamesPreview");
        var mat = new Material(Shader.Find("Sprites/Default"));
        var sb = new System.Text.StringBuilder();
        for (int r = 0; r < clips.Length; r++)
        {
            var fr = RadamesSlicer.Get(clips[r], null);
            sb.AppendLine(clips[r] + " n=" + fr.Length + " size0=" + fr[0].bounds.size);
            for (int c = 0; c < perRow; c++)
            {
                int idx = fr.Length <= perRow ? c : Mathf.RoundToInt(c * (fr.Length - 1) / (float)(perRow - 1));
                if (idx >= fr.Length) break;
                var g = new GameObject(clips[r] + "_" + idx);
                g.transform.SetParent(root.transform);
                g.transform.position = new Vector3(c * colWidth, -r * rowHeight, 0);
                var s = g.AddComponent<SpriteRenderer>();
                s.sprite = fr[idx];
                s.sharedMaterial = mat;
            }
        }
        root.transform.position = new Vector3(2000, 2000, 0);
        var sv = SceneView.lastActiveSceneView;
        sv.in2DMode = true;
        sv.orthographic = true;
        sv.LookAt(new Vector3(2000 + (perRow - 1) * colWidth / 2f, 2000 - (clips.Length - 1) * rowHeight / 2f + rowHeight * 0.3f, 0), Quaternion.identity, ortho, true);
        sv.Repaint();
        return sb.ToString();
    }

    public static void Clear()
    {
        GameObject g;
        while ((g = GameObject.Find("__RadamesPreview")) != null) Object.DestroyImmediate(g);
    }
}
#endif
