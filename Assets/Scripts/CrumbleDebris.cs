using UnityEngine;

/// <summary>
/// One short-lived piece of crumble effect (a fragment of the slab, a stone chunk or a dust puff). It waits for its
/// delay, then flies, spins, optionally grows, fades out and removes itself. Spawned by CrumbleSlab and kept outside
/// the slab so it survives the slab being switched off.
/// </summary>
public class CrumbleDebris : MonoBehaviour
{
    private SpriteRenderer sr;
    private Vector2 velocity;
    private float gravity;
    private float spin;
    private float life;
    private float growth;
    private float baseScale;
    private float age;
    private float delay;
    private float fadeStart;
    private float startAlpha;

    public SpriteRenderer Renderer => sr;

    /// <param name="delay">Seconds it hangs in place (like a slab fragment still wedged in) before it starts to move.</param>
    /// <param name="fadeStart">0..1 fraction of its life before it begins to fade, so pieces stay solid while they fall.</param>
    /// <param name="startRotation">Start rotation in degrees. Null picks a random angle for loose chunks.</param>
    public static CrumbleDebris Spawn(Sprite sprite, Vector3 position, Vector2 velocity, float gravity, float spin,
                                      float life, float scale, float growth, Color tint, int sortingOrder,
                                      float delay = 0f, float fadeStart = 0f, float? startRotation = null)
    {
        if (sprite == null) return null;
        var go = new GameObject("CrumbleDebris");
        go.transform.position = position;
        go.transform.localScale = Vector3.one * scale;
        float rot = startRotation ?? (spin != 0f ? Random.Range(0f, 360f) : 0f);
        go.transform.rotation = Quaternion.Euler(0f, 0f, rot);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = tint;
        sr.sortingOrder = sortingOrder;
        var d = go.AddComponent<CrumbleDebris>();
        d.sr = sr;
        d.velocity = velocity;
        d.gravity = gravity;
        d.spin = spin;
        d.life = Mathf.Max(0.05f, life);
        d.growth = growth;
        d.baseScale = scale;
        d.startAlpha = tint.a;
        d.delay = delay;
        d.fadeStart = Mathf.Clamp01(fadeStart);
        return d;
    }

    private void Update()
    {
        if (delay > 0f) { delay -= Time.deltaTime; return; }

        age += Time.deltaTime;
        if (age >= life) { Destroy(gameObject); return; }

        velocity.y -= gravity * Time.deltaTime;
        transform.position += (Vector3)(velocity * Time.deltaTime);
        if (spin != 0f) transform.Rotate(0f, 0f, spin * Time.deltaTime);

        float k = age / life;
        if (growth != 0f) transform.localScale = Vector3.one * (baseScale * (1f + growth * k));

        float f = fadeStart >= 1f ? 0f : Mathf.Clamp01((k - fadeStart) / (1f - fadeStart));
        var c = sr.color;
        c.a = startAlpha * (1f - f * f);
        sr.color = c;
    }
}
