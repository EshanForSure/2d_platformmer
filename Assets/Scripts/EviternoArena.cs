using System.Collections;
using UnityEngine;

// Drives the two looks of Eviterno's arena: the dim crypt of "First of the Penitents" and the blue-purple
// vortex of "Last Desecrator". EviternoBoss calls SwitchToVortex() during the phase change.
public class EviternoArena : MonoBehaviour
{
    [Header("Layers that belong to the crypt (fade out in phase 2)")]
    public SpriteRenderer[] cryptLayers;
    [Header("Layers that belong to the vortex (fade in in phase 2)")]
    public SpriteRenderer[] vortexLayers;
    [Header("Layers that stay but change colour")]
    public SpriteRenderer[] floorLayers;
    public SpriteRenderer[] propLayers;

    public Color floorCrypt = new Color(0.62f, 0.56f, 0.40f, 1f);
    public Color floorVortex = new Color(0.50f, 0.62f, 0.86f, 1f);
    public Color propCrypt = new Color(0.55f, 0.50f, 0.42f, 1f);
    public Color propVortex = new Color(0.36f, 0.40f, 0.66f, 1f);
    public Color cameraCrypt = new Color(0.012f, 0.012f, 0.016f, 1f);
    public Color cameraVortex = new Color(0.05f, 0.05f, 0.13f, 1f);

    [Header("The giant vortex")]
    public Transform vortexSwirl;
    public float swirlSpeed = 3.5f;
    public float swirlPulse = 0.02f;

    [Tooltip("Let the arena recolour the main camera background (off until the player enters when the arena sits inside the main scene).")]
    public bool controlCamera = true;

    public bool IsVortex { get; private set; }

    private float[] cryptA, vortexA;
    private Vector3 swirlScale;
    private float mix;     // 0 = crypt, 1 = vortex

    private void Awake()
    {
        cryptA = Remember(cryptLayers);
        vortexA = Remember(vortexLayers);
        if (vortexSwirl != null) swirlScale = vortexSwirl.localScale;
        Apply(0f);
    }

    private static float[] Remember(SpriteRenderer[] a)
    {
        var r = new float[a != null ? a.Length : 0];
        for (int i = 0; i < r.Length; i++) r[i] = a[i] != null ? a[i].color.a : 1f;
        return r;
    }

    public void SwitchToVortex(float duration)
    {
        if (IsVortex) return;
        IsVortex = true;
        StopAllCoroutines();
        StartCoroutine(Fade(1f, duration));
    }

    public void SwitchToCrypt(float duration)
    {
        IsVortex = false;
        StopAllCoroutines();
        StartCoroutine(Fade(0f, duration));
    }

    private IEnumerator Fade(float target, float duration)
    {
        float start = mix, t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            Apply(Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, t / duration)));
            yield return null;
        }
        Apply(target);
    }

    private void Apply(float m)
    {
        mix = m;
        for (int i = 0; i < cryptLayers.Length; i++) SetAlpha(cryptLayers[i], cryptA[i] * (1f - m));
        for (int i = 0; i < vortexLayers.Length; i++) SetAlpha(vortexLayers[i], vortexA[i] * m);
        Tint(floorLayers, Color.Lerp(floorCrypt, floorVortex, m));
        Tint(propLayers, Color.Lerp(propCrypt, propVortex, m));
        var cam = Camera.main;
        if (cam != null && controlCamera) cam.backgroundColor = Color.Lerp(cameraCrypt, cameraVortex, m);
    }

    private static void SetAlpha(SpriteRenderer sr, float a)
    {
        if (sr == null) return;
        var c = sr.color; c.a = a; sr.color = c;
    }

    private static void Tint(SpriteRenderer[] a, Color c)
    {
        if (a == null) return;
        foreach (var sr in a) { if (sr != null) { c.a = sr.color.a; sr.color = c; } }
    }

    private void Update()
    {
        if (vortexSwirl != null)
        {
            vortexSwirl.Rotate(0f, 0f, swirlSpeed * Time.deltaTime);
            float p = 1f + Mathf.Sin(Time.time * 0.6f) * swirlPulse;
            vortexSwirl.localScale = swirlScale * p;
        }
    }
}
