using System;
using UnityEngine;

// One-shot / looping sprite effect used by Great Preceptor Radamés: pillars, crystal spikes, shockwaves, orbs, rocks.
// Can move, land on the ground and hurt the player while chosen frames are playing.
public class RadamesFx : MonoBehaviour
{
    public Sprite[] frames;
    public float fps = 24f;
    public bool loop;
    public float lifetime = -1f;
    public Vector2 velocity;

    // Damage window
    public int damage;
    public Vector2 hitSize = Vector2.one;
    public Vector2 hitOffset;
    public int hitFromFrame;
    public int hitToFrame = 999;
    public bool destroyOnHit;
    public float knockbackDir;

    // Landing
    public float landY = -9999f;
    public Action<RadamesFx> onLand;

    private SpriteRenderer sr;
    private float t;
    private bool hitDone;
    private PlayerController player;
    private Collider2D playerCol;

    public static RadamesFx Spawn(Sprite[] frames, Vector3 pos, float fps, float scale = 1f, bool flipX = false, bool loop = false, int order = 12)
    {
        var go = new GameObject("RadamesFx");
        go.transform.position = pos;
        go.transform.localScale = new Vector3(scale, scale, 1f);
        var fx = go.AddComponent<RadamesFx>();
        fx.sr = go.AddComponent<SpriteRenderer>();
        fx.sr.sortingOrder = order;
        fx.sr.flipX = flipX;
        fx.frames = frames;
        fx.fps = fps;
        fx.loop = loop;
        if (frames != null && frames.Length > 0) fx.sr.sprite = frames[0];
        return fx;
    }

    public int CurrentFrame => frames == null || frames.Length == 0 ? 0 : Mathf.Min(frames.Length - 1, Mathf.FloorToInt(t * fps));

    private void Update()
    {
        t += Time.deltaTime;
        if (sr == null) sr = GetComponent<SpriteRenderer>();

        int f = Mathf.FloorToInt(t * fps);
        if (frames != null && frames.Length > 0)
        {
            if (!loop && f >= frames.Length) { Destroy(gameObject); return; }
            sr.sprite = frames[loop ? f % frames.Length : f];
        }

        if (lifetime > 0f && t >= lifetime) { Destroy(gameObject); return; }

        transform.position += (Vector3)(velocity * Time.deltaTime);

        if (transform.position.y <= landY)
        {
            var p = transform.position; p.y = landY; transform.position = p;
            var cb = onLand; onLand = null;
            cb?.Invoke(this);
            Destroy(gameObject);
            return;
        }

        if (damage > 0 && f >= hitFromFrame && f <= hitToFrame && !hitDone)
        {
            if (player == null)
            {
                player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                if (player != null) playerCol = player.GetComponent<Collider2D>();
            }
            if (player != null && playerCol != null && !player.IsDead)
            {
                var b = new Bounds(transform.position + (Vector3)hitOffset, new Vector3(hitSize.x, hitSize.y, 50f));
                if (b.Intersects(playerCol.bounds))
                {
                    float dir = Mathf.Abs(knockbackDir) > 0.01f ? knockbackDir : Mathf.Sign(player.transform.position.x - transform.position.x);
                    player.TakeDamage(damage, dir);
                    if (destroyOnHit) { Destroy(gameObject); return; }
                    hitDone = true;
                }
            }
        }
    }
}
