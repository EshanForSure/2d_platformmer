using UnityEngine;

public static class ShotCam
{
    public static string Make()
    {
        var old = GameObject.Find("ArenaShotCam");
        if (old != null) Object.DestroyImmediate(old);
        var go = new GameObject("ArenaShotCam");
        var cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 12.5f;
        cam.transform.position = new Vector3(39.5f, -12.5f, -10f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask = ~0;
        cam.enabled = false;
        return "cam ok";
    }

    public static string Move(float x, float y, float size)
    {
        var go = GameObject.Find("ArenaShotCam");
        if (go == null) return "none";
        go.transform.position = new Vector3(x, y, -10f);
        go.GetComponent<Camera>().orthographicSize = size;
        return "moved";
    }

    public static string Kill()
    {
        var go = GameObject.Find("ArenaShotCam");
        if (go != null) Object.DestroyImmediate(go);
        return "killed";
    }
}
