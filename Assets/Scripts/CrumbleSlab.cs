using System.Collections;
using UnityEngine;

/// <summary>
/// A floor slab that gives way. Standing on it adds to a timer (the timer never resets), so lingering or coming
/// back to the same slab eventually breaks it. While it cracks it trembles, trickles dust and steps through
/// crackFrames; then it falls apart playing breakFrames with a dust cloud. Slabs do nothing until armed (the
/// CollapseRoom arms them).
///
/// With breakFrames set (and breakInPlace on) the frames themselves show the pieces dropping away, so the slab does not
/// also fall and spin as a whole. Without them it falls as one piece and fades, like before.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class CrumbleSlab : MonoBehaviour
{
    [Tooltip("Seconds the player can stand on this slab in total before it starts to break.")]
    public float standTime = 0.9f;
    [Tooltip("Seconds it trembles before it falls.")]
    public float shakeTime = 0.55f;
    public float shakeAmount = 0.05f;
    public bool armed;

    [Header("Animation (optional)")]
    public Sprite[] crackFrames;
    public Sprite[] breakFrames;
    public float breakFps = 14f;
    [Tooltip("The break frames already show the slab falling apart: do not also drop and spin the whole slab.")]
    public bool breakInPlace = true;

    [Header("Dust (optional)")]
    public Sprite[] dustSmallFrames;
    public Sprite[] dustBigFrames;
    public float dustFps = 16f;

    public bool Broken => state != 0;

    private int state; // 0 solid, 1 shaking, 2 fallen
    private float stood;
    private Transform art;
    private SpriteRenderer artRenderer;
    private Vector3 artHome;
    private BoxCollider2D box;
    private Vector3 topCenter;
    private float width;
    private static readonly Collider2D[] hits = new Collider2D[8];

    private void Awake()
    {
        box = GetComponent<BoxCollider2D>();
        art = transform.childCount > 0 ? transform.GetChild(0) : transform;
        artRenderer = art.GetComponent<SpriteRenderer>();
        artHome = art.localPosition;
        Bounds b = box.bounds;
        topCenter = new Vector3(b.center.x, b.max.y, 0f);
        width = b.size.x;
    }

    // Is the player standing on top? Checks a thin strip just above the slab's top surface, so it works even
    // when the player's body is resting and no collision callbacks fire.
    private bool PlayerOnTop()
    {
        Bounds b = box.bounds;
        Vector2 center = new Vector2(b.center.x, b.max.y + 0.08f);
        Vector2 size = new Vector2(b.size.x * 0.95f, 0.16f);
        int n = Physics2D.OverlapBoxNonAlloc(center, size, 0f, hits);
        for (int i = 0; i < n; i++)
            if (hits[i] != null && !hits[i].isTrigger && hits[i].GetComponentInParent<PlayerController>() != null) return true;
        return false;
    }

    private void FixedUpdate()
    {
        if (armed && state == 0 && PlayerOnTop())
        {
            stood += Time.fixedDeltaTime;
            // Show the cracks growing while the player stands here.
            if (artRenderer != null && crackFrames != null && crackFrames.Length > 1)
            {
                int f = Mathf.Clamp(Mathf.FloorToInt(stood / standTime * (crackFrames.Length - 1)), 0, crackFrames.Length - 1);
                artRenderer.sprite = crackFrames[f];
            }
            if (stood >= standTime) Break();
        }
    }

    /// <summary>Start the tremble-and-fall, whether or not anyone is standing on it.</summary>
    public void Break()
    {
        if (state != 0) return;
        state = 1;
        StartCoroutine(BreakRoutine());
    }

    // A dust cloud that plays its own frames and removes itself. It lives outside the slab so it survives the slab being switched off.
    private void Puff(Sprite[] frames, float xOffset, float scale)
    {
        if (frames == null || frames.Length == 0) return;
        var go = new GameObject("CrumbleDust");
        go.transform.position = new Vector3(topCenter.x + xOffset, topCenter.y - 0.05f, 0f);
        go.transform.localScale = new Vector3(Random.value < 0.5f ? -scale : scale, scale, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = frames[0];
        sr.sortingOrder = (artRenderer != null ? artRenderer.sortingOrder : 0) + 1;
        go.AddComponent<CrumbleDustPuff>().Init(sr, frames, dustFps);
    }

    private IEnumerator BreakRoutine()
    {
        if (artRenderer != null && crackFrames != null && crackFrames.Length > 0) artRenderer.sprite = crackFrames[crackFrames.Length - 1];
        float t = 0f, nextPuff = 0f;
        while (t < shakeTime)
        {
            t += Time.deltaTime;
            float k = t / shakeTime;
            art.localPosition = artHome + (Vector3)(Random.insideUnitCircle * shakeAmount * (0.5f + k));
            if (t >= nextPuff)
            {
                nextPuff = t + 0.17f;
                Puff(dustSmallFrames, Random.Range(-0.4f, 0.4f) * width, 0.8f);
            }
            yield return null;
        }
        art.localPosition = artHome;
        CameraFollow.Shake(0.08f, 0.15f);

        state = 2;
        box.enabled = false;

        Puff(dustBigFrames, 0f, 1f);
        Puff(dustSmallFrames, -0.3f * width, 1f);
        Puff(dustSmallFrames, 0.3f * width, 1f);

        var srs = GetComponentsInChildren<SpriteRenderer>();

        if (breakInPlace && breakFrames != null && breakFrames.Length > 0 && artRenderer != null)
        {
            // the frames show the slab splitting up and the pieces dropping away
            float ft = 0f;
            while (true)
            {
                ft += Time.deltaTime * breakFps;
                int f = Mathf.FloorToInt(ft);
                if (f >= breakFrames.Length) break;
                artRenderer.sprite = breakFrames[f];
                yield return null;
            }
            artRenderer.sprite = breakFrames[breakFrames.Length - 1];
            for (float fade = 0f; fade < 0.3f; fade += Time.deltaTime)
            {
                foreach (var sr in srs)
                {
                    var c = sr.color; c.a = Mathf.Clamp01(1f - fade / 0.3f); sr.color = c;
                }
                yield return null;
            }
            gameObject.SetActive(false);
            yield break;
        }

        var rb = gameObject.GetComponent<Rigidbody2D>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 2.5f;
        rb.angularVelocity = Random.Range(-40f, 40f);

        float fadeT = 0f, frameT = 0f;
        int frame = 0;
        while (fadeT < 1.6f)
        {
            fadeT += Time.deltaTime;
            if (artRenderer != null && breakFrames != null && breakFrames.Length > 0)
            {
                frameT += Time.deltaTime * breakFps;
                frame = Mathf.Min(breakFrames.Length - 1, Mathf.FloorToInt(frameT));
                artRenderer.sprite = breakFrames[frame];
            }
            foreach (var sr in srs)
            {
                var c = sr.color; c.a = Mathf.Clamp01(1f - Mathf.Max(0f, fadeT - 0.5f) / 1.1f); sr.color = c;
            }
            yield return null;
        }
        gameObject.SetActive(false);
    }
}

/// <summary>One dust cloud: steps through its frames once, then removes itself.</summary>
public class CrumbleDustPuff : MonoBehaviour
{
    private SpriteRenderer sr;
    private Sprite[] frames;
    private float fps, t;

    public void Init(SpriteRenderer renderer, Sprite[] f, float framesPerSecond)
    {
        sr = renderer;
        frames = f;
        fps = Mathf.Max(1f, framesPerSecond);
    }

    private void Update()
    {
        t += Time.deltaTime * fps;
        int i = Mathf.FloorToInt(t);
        if (frames == null || i >= frames.Length) { Destroy(gameObject); return; }
        sr.sprite = frames[i];
    }
}
