using System;
using UnityEngine;

// Small runtime helpers for Eviterno's attacks: afterimages, lobbed bombs, and the penance pillars / falling cages.

// A fading copy of a sprite (dash afterimages and projectile trails).
public class EviternoGhost : MonoBehaviour
{
    private SpriteRenderer sr;
    private float life, t, a0;
    public Color toColor;
    public bool shift, shrink;
    private Color c0;
    private Vector3 s0;

    public static EviternoGhost Spawn(SpriteRenderer src, Color tint, float life)
    {
        var go = new GameObject("EviternoGhost");
        go.transform.position = src.transform.position;
        go.transform.rotation = src.transform.rotation;
        go.transform.localScale = src.transform.lossyScale;
        var g = go.AddComponent<EviternoGhost>();
        g.sr = go.AddComponent<SpriteRenderer>();
        g.sr.sprite = src.sprite;
        g.sr.flipX = src.flipX;
        g.sr.sortingOrder = src.sortingOrder - 1;
        g.sr.color = tint;
        g.a0 = tint.a;
        g.c0 = tint;
        g.life = Mathf.Max(0.05f, life);
        return g;
    }

    private void Update()
    {
        t += Time.deltaTime;
        if (sr != null)
        {
            var c = sr.color;
            if (shift) { float k = Mathf.Clamp01(t / life); c.r = Mathf.Lerp(c0.r, toColor.r, k); c.g = Mathf.Lerp(c0.g, toColor.g, k); c.b = Mathf.Lerp(c0.b, toColor.b, k); }
            if (shrink) { if (s0 == Vector3.zero) s0 = transform.localScale; transform.localScale = s0 * (1f - 0.4f * Mathf.Clamp01(t / life)); }
            c.a = a0 * Mathf.Clamp01(1f - t / life);
            sr.color = c;
        }
        if (t >= life) Destroy(gameObject);
    }
}

// A ballistic projectile (small and big bombs). Hurts the player on contact, explodes on the ground.
public class EviternoProjectile : MonoBehaviour
{
    public Sprite[] frames;
    public float fps = 20f;
    public Vector2 velocity;
    public float gravity;
    public int damage = 140;
    public float radius = 0.7f;
    public float groundY;
    public Color trailColor = new Color(1f, 0.35f, 0.45f, 0.5f);
    public float trailEvery = 0.04f;
    public float spin;
    [Tooltip("Projectiles are removed when they leave this horizontal range (set by the boss from his arena).")]
    public float minX = -60f, maxX = 60f;
    public Action<EviternoProjectile> onExplode;

    [Header("Hit-able (green) orbs can be struck back at the boss")]
    public bool hittable;
    public EviternoBoss owner;
    private bool reflected;

    private SpriteRenderer sr;
    private float t, trailT;
    private bool done;
    private PlayerController player;
    private Collider2D playerCol;

    public static EviternoProjectile Spawn(Sprite[] frames, Vector3 pos, float scale, int order)
    {
        var go = new GameObject("EviternoProjectile");
        go.transform.position = pos;
        go.transform.localScale = new Vector3(scale, scale, 1f);
        var p = go.AddComponent<EviternoProjectile>();
        p.sr = go.AddComponent<SpriteRenderer>();
        p.sr.sortingOrder = order;
        p.frames = frames;
        if (frames != null && frames.Length > 0) p.sr.sprite = frames[0];
        return p;
    }

    private void Start()
    {
        if (!hittable) return;
        var c = gameObject.AddComponent<CircleCollider2D>();
        c.isTrigger = true;
        c.radius = 0.7f;
    }

    // The Penitent strikes the orb: it turns around, flies back at Eviterno and hurts him instead.
    public void Deflect()
    {
        if (!hittable || reflected || done || owner == null) return;
        reflected = true;
        gravity = 0f;
        damage = 0;
        var target = owner.transform.position + new Vector3(0f, 1.2f, 0f);
        velocity = ((Vector2)(target - transform.position)).normalized * 17f;
        trailColor = new Color(0.6f, 1f, 0.65f, 0.8f);
    }

    private void Update()
    {
        if (done) return;
        float dt = Time.deltaTime;
        t += dt;
        velocity.y -= gravity * dt;
        transform.position += (Vector3)(velocity * dt);
        if (frames != null && frames.Length > 0) sr.sprite = frames[Mathf.FloorToInt(t * fps) % frames.Length];
        if (spin != 0f) transform.Rotate(0f, 0f, spin * dt);

        trailT += dt;
        if (trailT >= trailEvery && trailColor.a > 0f)
        {
            trailT = 0f;
            var g = EviternoGhost.Spawn(sr, new Color(1f, 0.55f, 0.62f, 0.9f), 0.42f);
            g.transform.localScale = transform.localScale * 0.9f;
            g.shift = true; g.toColor = new Color(0.5f, 0.08f, 0.5f); g.shrink = true;
        }

        if (reflected && owner != null)
        {
            var oc = owner.transform.position + new Vector3(0f, 1.1f, 0f);
            if (Vector2.Distance(transform.position, oc) < 1.3f)
            {
                owner.TakeDamage(6, Mathf.Sign(oc.x - transform.position.x));
                Explode();
                return;
            }
        }

        if (player == null)
        {
            player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (player != null) playerCol = player.GetComponent<Collider2D>();
        }
        if (!reflected && player != null && playerCol != null && !player.IsDead)
        {
            Vector2 pos = transform.position;
            Vector2 cp = playerCol.bounds.ClosestPoint(pos);
            if ((cp - pos).sqrMagnitude <= radius * radius)
            {
                player.TakeDamage(damage, Mathf.Sign(player.transform.position.x - transform.position.x));
                Explode();
                return;
            }
        }

        if (!reflected && transform.position.y <= groundY + 0.25f && velocity.y <= 0f) { Explode(); return; }
        if (transform.position.x < minX || transform.position.x > maxX || transform.position.y < groundY - 6f) Destroy(gameObject);
    }

    private void Explode()
    {
        if (done) return;
        done = true;
        var cb = onExplode;
        onExplode = null;
        cb?.Invoke(this);
        Destroy(gameObject);
    }
}

// Penance pillars (rise from the floor after a warning ring) and iron cages (drop from above).
public class EviternoStrike : MonoBehaviour
{
    public enum Mode { Rise, Drop }

    public Mode mode = Mode.Rise;
    public Sprite sprite, warnSprite;
    public float warn = 0.8f, rise = 0.14f, hold = 0.35f, fade = 0.35f;
    public int damage = 200;
    public Vector2 hitSize = new Vector2(1.4f, 7f);
    public Vector2 hitOffset = new Vector2(0f, 3.5f);
    public float groundY;
    public float dropFromY = 12f;
    public float fullScale = 1f;
    public float fullScaleX = -1f;
    public float warnScale = 1.4f;
    public Sprite[] frames;
    public float fps = 12f;
    public Color tint = Color.white;
    public int order = 13;
    public Action onImpact;

    private SpriteRenderer sr, warnSr;
    private float t, vy, k = 1f;
    private bool hit, impacted, started, landed;
    private float landedAt;
    private PlayerController player;
    private Collider2D playerCol;

    private void Start()
    {
        started = true;
        sr = gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = order;
        sr.color = tint;
        sr.enabled = false;
        if (warnSprite != null)
        {
            var w = new GameObject("Warn");
            w.transform.SetParent(transform, false);
            w.transform.localPosition = Vector3.zero;
            w.transform.localScale = new Vector3(warnScale, warnScale, 1f);
            warnSr = w.AddComponent<SpriteRenderer>();
            warnSr.sprite = warnSprite;
            warnSr.sortingOrder = order - 1;
        }
        if (mode == Mode.Drop) transform.position = new Vector3(transform.position.x, dropFromY, 0f);
    }

    private void Update()
    {
        if (!started) return;
        t += Time.deltaTime;
        bool active = false;

        if (t < warn)
        {
            if (warnSr != null)
            {
                float a = 0.35f + 0.45f * Mathf.Abs(Mathf.Sin(t * 14f));
                warnSr.color = new Color(1f, 0.25f, 0.3f, a);
                if (mode == Mode.Drop) warnSr.transform.position = new Vector3(transform.position.x, groundY + 0.05f, 0f);
            }
        }
        else
        {
            float u = t - warn;
            if (warnSr != null) warnSr.color = new Color(1f, 0.3f, 0.3f, Mathf.Clamp01(1f - u * 6f) * 0.6f);
            sr.enabled = true;
            if (frames != null && frames.Length > 0) sr.sprite = frames[Mathf.Min(frames.Length - 1, Mathf.FloorToInt(u * fps))];

            if (mode == Mode.Rise)
            {
                if (!impacted) { impacted = true; onImpact?.Invoke(); }
                float r = Mathf.Clamp01(u / rise);
                k = 1f - (1f - r) * (1f - r);
                transform.localScale = new Vector3(fullScaleX > 0f ? fullScaleX : fullScale, fullScale * Mathf.Max(0.05f, k), 1f);
                active = u < rise + hold;
                float fa = u > rise + hold ? Mathf.Clamp01(1f - (u - rise - hold) / fade) : 1f;
                sr.color = new Color(tint.r, tint.g, tint.b, tint.a * fa);
                if (u >= rise + hold + fade) { Destroy(gameObject); return; }
            }
            else
            {
                if (!landed)
                {
                    vy += 46f * Time.deltaTime;
                    var p = transform.position;
                    p.y -= vy * Time.deltaTime;
                    if (p.y <= groundY)
                    {
                        p.y = groundY;
                        landed = true;
                        landedAt = t;
                        if (!impacted) { impacted = true; onImpact?.Invoke(); }
                    }
                    transform.position = p;
                    active = true;
                }
                else
                {
                    float lu = t - landedAt;
                    active = lu < hold;
                    float fa = lu > hold ? Mathf.Clamp01(1f - (lu - hold) / fade) : 1f;
                    sr.color = new Color(tint.r, tint.g, tint.b, tint.a * fa);
                    if (lu >= hold + fade) { Destroy(gameObject); return; }
                }
            }
        }

        if (!active || hit || damage <= 0) return;
        if (player == null)
        {
            player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (player != null) playerCol = player.GetComponent<Collider2D>();
        }
        if (player == null || playerCol == null || player.IsDead) return;

        Vector2 size = hitSize;
        Vector2 off = hitOffset;
        if (mode == Mode.Rise) { size.y *= Mathf.Max(0.05f, k); off.y *= Mathf.Max(0.05f, k); }
        var b = new Bounds(transform.position + (Vector3)off, new Vector3(size.x, size.y, 50f));
        if (b.Intersects(playerCol.bounds))
        {
            hit = true;
            player.TakeDamage(damage, Mathf.Sign(player.transform.position.x - transform.position.x));
        }
    }
}
