#if UNITY_EDITOR
using UnityEngine;

public static class RadamesSheetView
{
    // Lays out 4 evenly spaced frames of each listed clip in rows under __Prev, and frames the main camera on them.
    public static string Show(string clips)
    {
        var old = GameObject.Find("__Prev"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("__Prev");
        string[] names = clips.Split(',');
        float rowH = 6.2f, colW = 8f;
        for (int r = 0; r < names.Length; r++)
        {
            var fr = RadamesSlicer.Get(names[r]);
            for (int c = 0; c < 4; c++)
            {
                int idx = fr.Length <= 1 ? 0 : Mathf.RoundToInt(c * (fr.Length - 1) / 3f);
                var go = new GameObject(names[r] + "_" + idx);
                go.transform.SetParent(root.transform);
                go.transform.position = new Vector3(c * colW, -r * rowH, 0);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = fr[idx];
                sr.sortingOrder = 5;
                var lab = new GameObject("lbl");
                lab.transform.SetParent(go.transform);
                lab.transform.localPosition = new Vector3(-3f, 5f, 0);
                var tm = lab.AddComponent<TextMesh>();
                tm.text = names[r] + " #" + idx + "/" + fr.Length;
                tm.characterSize = 0.18f; tm.fontSize = 40; tm.color = Color.yellow;
            }
        }
        var cam = Camera.main;
        cam.orthographic = true;
        cam.orthographicSize = names.Length * rowH * 0.5f;
        cam.transform.position = new Vector3(1.5f * colW, -(names.Length - 1) * rowH * 0.5f + 1.5f, -10);
        cam.backgroundColor = new Color(0.25f, 0.25f, 0.3f);
        return "ok";
    }

    public static string Clear()
    {
        var old = GameObject.Find("__Prev"); if (old) Object.DestroyImmediate(old);
        return "cleared";
    }
}
#endif
