using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Flagellant (EN14 from Blasphemous), using the game's own animation frames.
///
/// Behaviour:
///   Patrol  - walks back and forth around where it was placed, pausing now and then, never off a ledge.
///   Chase   - when the Penitent comes close (and is roughly level with it) it runs at him.
///   Attack  - in reach it lashes with its whip: a double lash (two hits), and every few attacks
///             (or when the player keeps a little distance) the heavy lunging slam that hits harder and further.
///   Hurt    - each hit staggers it, except during the heavy slam (it pushes through).
///   Death   - plays the death animation, stays on the floor for a while, then fades away.
///
/// The player's sword finds it through PlayerController.PerformAttackHit (FlagellantEnemy.TakeDamage).
/// Build / rebuild the frames and the prefab with Tools > Enemies > Build Flagellant.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(BoxCollider2D))]
[RequireComponent(typeof(SpriteRenderer))]
public class FlagellantEnemy : MonoBehaviour
{
    private enum State { Patrol, Chase, Attack, Hurt, Dead }

    [System.Serializable]
    public class Anim
    {
        public Sprite[] frames;
        public float frameTime = 0.08f;
    }

    [Header("Stats")]
    [SerializeField] private int maxHealth = 4;
    [SerializeField] private int lightDamage = 100;
    [SerializeField] private int heavyDamage = 100;

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 1.1f;
    [SerializeField] private float runSpeed = 3.4f;
    [Tooltip("How far it wanders either side of its start point while it hasn't seen you.")]
    [SerializeField] private float patrolDistance = 3f;
    [SerializeField] private Vector2 patrolPause = new Vector2(0.8f, 2f);
    [SerializeField] private LayerMask groundLayer = 256; // "Ground"

    [Header("Senses")]
    [SerializeField] private float aggroRange = 8f;
    [Tooltip("Gives up the chase when you get this far away.")]
    [SerializeField] private float loseRange = 14f;
    [Tooltip("Only notices you when you are within this height difference.")]
    [SerializeField] private float verticalTolerance = 2.5f;

    [Header("Attacks")]
    [Tooltip("Starts the double whip lash when you are this close (horizontally).")]
    [SerializeField] private float lightRange = 2.0f;
    [Tooltip("Starts the heavy slam when you are this close.")]
    [SerializeField] private float heavyRange = 2.9f;
    [Tooltip("Every Nth attack is the heavy slam.")]
    [SerializeField] private int heavyEvery = 3;
    [SerializeField] private float attackCooldown = 0.7f;
    [Tooltip("Frames of the light attack where the whip lands (two lashes).")]
    [SerializeField] private int[] lightHitFrames = { 5, 14 };
    [SerializeField] private Vector2 lightHitCenter = new Vector2(1.35f, 1.0f);
    [SerializeField] private Vector2 lightHitSize = new Vector2(2.2f, 1.5f);
    [SerializeField] private int heavyHitFrame = 13;
    [SerializeField] private Vector2 heavyHitCenter = new Vector2(2.1f, 0.5f);
    [SerializeField] private Vector2 heavyHitSize = new Vector2(2.6f, 1.2f);
    [Tooltip("Forward push during the heavy slam's lunge (frames before the slam lands).")]
    [SerializeField] private float heavyLungeSpeed = 1.6f;

    [Header("Getting hit")]
    [SerializeField] private Vector2 hurtKnockback = new Vector2(2.2f, 1.2f);
    [SerializeField] private float hitFlashTime = 0.1f;
    [SerializeField] private Color hitFlashColor = new Color(1f, 0.45f, 0.45f, 1f);
    [Tooltip("Seconds the body lies on the ground after the death animation before it starts to fade. Negative = stays forever.")]
    [SerializeField] private float corpseTime = 0.4f;
    [Tooltip("Seconds the fade-out takes.")]
    [SerializeField] private float fadeTime = 1.2f;

    [Header("Animations (filled by Tools > Enemies > Build Flagellant)")]
    [SerializeField] private Anim idle = new Anim { frameTime = 0.09f };
    [SerializeField] private Anim walk = new Anim { frameTime = 0.12f };
    [SerializeField] private Anim run = new Anim { frameTime = 0.07f };
    [SerializeField] private Anim lightAttack = new Anim { frameTime = 0.06f };
    [SerializeField] private Anim heavyAttack = new Anim { frameTime = 0.07f };
    [SerializeField] private Anim hurt = new Anim { frameTime = 0.05f };
    [SerializeField] private Anim death = new Anim { frameTime = 0.07f };

    [Header("Audio")]
    [SerializeField] private AudioClip[] whipSounds;
    [SerializeField] private AudioClip heavySound;
    [SerializeField] private AudioClip[] hurtSounds;
    [SerializeField] private AudioClip deathSound;
    [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

    [Header("Health bar")]
    [SerializeField] private bool showHealthBar = true;
    [SerializeField] private float healthBarTime = 2.5f;

    private static readonly List<FlagellantEnemy> All = new List<FlagellantEnemy>();

    private Rigidbody2D rb;
    private BoxCollider2D box;
    private SpriteRenderer sr;
    private AudioSource audioSource;
    private PlayerController player;
    private Collider2D[] playerColliders;

    private State state = State.Patrol;
    private int health;
    private bool facingRight = true;
    private float homeX;
    private float patrolTarget;
    private float pauseUntil;
    private float nextAttackTime;
    private int attackCount;
    private bool heavy;
    private readonly HashSet<int> firedHits = new HashSet<int>();
    private float flashUntil;
    private float barUntil;
    private float deadTime;

    // animation playback
    private Anim anim;
    private float animTime;
    private bool animLoop;
    private int frame;

    public bool IsDead => state == State.Dead;
    public int CurrentHealth => health;
    public int MaxHealth => maxHealth;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        box = GetComponent<BoxCollider2D>();
        sr = GetComponent<SpriteRenderer>();
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        health = maxHealth;
    }

    private void OnEnable() { All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    private void Start()
    {
        SnapToGround();
        homeX = transform.position.x;
        patrolTarget = homeX + patrolDistance;

        player = FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            // Walk through the Penitent instead of shoving him around (as in the game).
            playerColliders = player.GetComponentsInChildren<Collider2D>();
            foreach (Collider2D c in playerColliders) Physics2D.IgnoreCollision(box, c, true);
        }

        // Flagellants don't block each other either.
        foreach (FlagellantEnemy other in All)
        {
            if (other != this && other.box != null) Physics2D.IgnoreCollision(box, other.box, true);
        }

        Play(idle, true);
    }

    // The level is built at runtime: put the feet on whatever ground is below (or above) the placed position.
    private void SnapToGround()
    {
        Vector2 from = (Vector2)transform.position + Vector2.up * 6f;
        RaycastHit2D hit = Physics2D.Raycast(from, Vector2.down, 40f, groundLayer);
        if (hit.collider != null)
        {
            transform.position = new Vector3(transform.position.x, hit.point.y, transform.position.z);
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (state != State.Dead) Think();
        TickAnimation(dt);
        UpdateFlash();

        if (state == State.Dead && corpseTime >= 0f)
        {
            // Wait for the death animation to finish, rest a moment, then fade out smoothly and remove the body.
            float deathLength = death.frames != null ? death.frames.Length * death.frameTime : 0f;
            float t = (Time.time - deadTime - deathLength - corpseTime) / Mathf.Max(0.01f, fadeTime);
            if (t > 0f)
            {
                float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                sr.color = new Color(1f, 1f, 1f, a);
                if (t >= 1f) Destroy(gameObject);
            }
        }
    }

    // ------------------------------------------------------------------ AI

    private void Think()
    {
        bool playerAlive = player != null && !player.IsDead;
        Vector2 toPlayer = playerAlive ? (Vector2)(player.transform.position - transform.position) : Vector2.zero;
        float dx = Mathf.Abs(toPlayer.x);
        bool level = Mathf.Abs(toPlayer.y) <= verticalTolerance;

        switch (state)
        {
            case State.Patrol:
                if (playerAlive && level && dx <= aggroRange)
                {
                    state = State.Chase;
                    break;
                }
                Patrol();
                break;

            case State.Chase:
                if (!playerAlive || dx > loseRange || !level && dx > lightRange)
                {
                    state = State.Patrol;
                    homeX = transform.position.x;
                    patrolTarget = homeX;
                    pauseUntil = Time.time + Random.Range(patrolPause.x, patrolPause.y);
                    break;
                }

                Face(toPlayer.x);
                bool heavyTurn = heavyEvery > 0 && attackCount % heavyEvery == heavyEvery - 1;
                bool canAttack = Time.time >= nextAttackTime;
                if (canAttack && dx <= lightRange && !heavyTurn)
                {
                    StartAttack(false);
                }
                else if (canAttack && dx <= heavyRange && (heavyTurn || dx > lightRange * 0.85f))
                {
                    StartAttack(true);
                }
                else if (dx > lightRange * 0.8f && !LedgeAhead())
                {
                    SetSpeed(runSpeed);
                    Play(run, true);
                }
                else
                {
                    SetSpeed(0f);
                    Play(idle, true);
                }
                break;

            case State.Attack:
                Attacking();
                break;

            case State.Hurt:
                if (AnimDone())
                {
                    state = State.Chase;
                    nextAttackTime = Mathf.Max(nextAttackTime, Time.time + 0.25f);
                }
                break;
        }
    }

    private void Patrol()
    {
        if (Time.time < pauseUntil)
        {
            SetSpeed(0f);
            Play(idle, true);
            return;
        }

        float diff = patrolTarget - transform.position.x;
        if (Mathf.Abs(diff) < 0.15f || LedgeAhead() || WallAhead())
        {
            // Reached the end of the beat (or an edge): wait, then turn round.
            patrolTarget = transform.position.x < homeX ? homeX + patrolDistance : homeX - patrolDistance;
            pauseUntil = Time.time + Random.Range(patrolPause.x, patrolPause.y);
            if (LedgeAhead() || WallAhead()) Face(-(facingRight ? 1f : -1f));
            SetSpeed(0f);
            Play(idle, true);
            return;
        }

        Face(diff);
        SetSpeed(walkSpeed);
        Play(walk, true);
    }

    private void StartAttack(bool isHeavy)
    {
        state = State.Attack;
        heavy = isHeavy;
        attackCount++;
        firedHits.Clear();
        SetSpeed(0f);
        Play(isHeavy ? heavyAttack : lightAttack, false);
        if (!isHeavy) PlayRandom(whipSounds, 0.9f, 0.95f, 1.05f);
    }

    private void Attacking()
    {
        Anim a = heavy ? heavyAttack : lightAttack;

        if (heavy)
        {
            // The lunge: lean in during the wind-up, plant on the slam.
            bool lunging = frame >= heavyHitFrame - 5 && frame < heavyHitFrame;
            SetSpeed(lunging && !LedgeAhead() ? heavyLungeSpeed : 0f);
            if (frame >= heavyHitFrame && firedHits.Add(heavyHitFrame))
            {
                if (heavySound != null) Play1(heavySound, 1f, 0.95f);
                DealDamage(heavyHitCenter, heavyHitSize, heavyDamage);
                CameraFollow.Shake(0.12f, 0.18f);
            }
        }
        else
        {
            SetSpeed(0f);
            foreach (int hf in lightHitFrames)
            {
                if (frame >= hf && firedHits.Add(hf))
                {
                    if (hf != lightHitFrames[0]) PlayRandom(whipSounds, 0.9f, 1.05f, 1.15f); // the second lash
                    DealDamage(lightHitCenter, lightHitSize, lightDamage);
                }
            }
        }

        if (AnimDone())
        {
            state = State.Chase;
            nextAttackTime = Time.time + attackCooldown * Random.Range(0.8f, 1.3f);
        }
    }

    private void DealDamage(Vector2 center, Vector2 size, int amount)
    {
        if (player == null || player.IsDead) return;
        float side = facingRight ? 1f : -1f;
        Vector2 c = (Vector2)transform.position + new Vector2(center.x * side, center.y);
        foreach (Collider2D hit in Physics2D.OverlapBoxAll(c, size, 0f))
        {
            if (hit != null && hit.GetComponentInParent<PlayerController>() == player)
            {
                player.TakeDamage(amount, side);
                return;
            }
        }
    }

    // ------------------------------------------------------------------ getting hit

    /// <summary>Called by the player's sword. knockbackDir: the direction the blow pushes (-1 left, 1 right).</summary>
    public void TakeDamage(int amount, float knockbackDir = 0f)
    {
        if (state == State.Dead || amount <= 0) return;

        health = Mathf.Max(0, health - amount);
        flashUntil = Time.time + hitFlashTime;
        barUntil = Time.time + healthBarTime;
        float dir = Mathf.Abs(knockbackDir) > 0.01f ? Mathf.Sign(knockbackDir) : (facingRight ? -1f : 1f);

        if (health <= 0)
        {
            Die(dir);
            return;
        }

        PlayRandom(hurtSounds, 1f, 0.9f, 1.1f);

        // The heavy slam can't be interrupted once it has started (it has poise); everything else staggers.
        if (state == State.Attack && heavy)
        {
            return;
        }

        state = State.Hurt;
        Face(-dir); // turn to face the attacker
        rb.linearVelocity = new Vector2(dir * hurtKnockback.x, hurtKnockback.y);
        Play(hurt, false);
    }

    private void Die(float dir)
    {
        state = State.Dead;
        deadTime = Time.time;
        Face(-dir);
        rb.linearVelocity = new Vector2(dir * hurtKnockback.x * 0.6f, 0f);
        Play(death, false);
        if (deathSound != null) Play1(deathSound, 1f, 0.85f);

        // No longer hittable or blocking: keep only a sensor-less body that stays on the ground.
        foreach (Collider2D c in GetComponents<Collider2D>())
        {
            if (c != box) c.enabled = false;
        }
        gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        Invoke(nameof(Freeze), 0.6f);
    }

    private void Freeze()
    {
        rb.linearVelocity = Vector2.zero;
        rb.bodyType = RigidbodyType2D.Kinematic;
        box.enabled = false;
    }

    // ------------------------------------------------------------------ helpers

    private void SetSpeed(float speed)
    {
        float x = speed * (facingRight ? 1f : -1f);
        rb.linearVelocity = new Vector2(x, rb.linearVelocity.y);
    }

    private void Face(float direction)
    {
        if (Mathf.Abs(direction) < 0.01f) return;
        facingRight = direction > 0f;
        sr.flipX = !facingRight; // the art faces right
    }

    private bool LedgeAhead()
    {
        float side = facingRight ? 1f : -1f;
        Vector2 from = (Vector2)transform.position + new Vector2(side * (box.size.x * 0.5f + 0.25f), 0.3f);
        return Physics2D.Raycast(from, Vector2.down, 1.0f, groundLayer).collider == null;
    }

    private bool WallAhead()
    {
        float side = facingRight ? 1f : -1f;
        Vector2 from = (Vector2)transform.position + new Vector2(0f, 0.6f);
        return Physics2D.Raycast(from, new Vector2(side, 0f), box.size.x * 0.5f + 0.3f, groundLayer).collider != null;
    }

    private void Play(Anim a, bool loop)
    {
        if (a == null || a.frames == null || a.frames.Length == 0) return;
        if (anim == a && loop && animLoop) return;
        anim = a;
        animLoop = loop;
        animTime = 0f;
        frame = 0;
        sr.sprite = a.frames[0];
    }

    private void TickAnimation(float dt)
    {
        if (anim == null || anim.frames == null || anim.frames.Length == 0) return;
        animTime += dt;
        int f = (int)(animTime / Mathf.Max(0.005f, anim.frameTime));
        frame = animLoop ? f % anim.frames.Length : Mathf.Min(f, anim.frames.Length - 1);
        Sprite s = anim.frames[frame];
        if (s != null) sr.sprite = s;
    }

    private bool AnimDone()
    {
        return anim != null && !animLoop && animTime >= anim.frames.Length * anim.frameTime;
    }

    private void UpdateFlash()
    {
        // Back to normal colour as soon as the flash is over (also after the killing blow, so no red body is left behind).
        Color baseColor = new Color(1f, 1f, 1f, sr.color.a);
        sr.color = Time.time < flashUntil ? new Color(hitFlashColor.r, hitFlashColor.g, hitFlashColor.b, sr.color.a) : baseColor;
    }

    private void PlayRandom(AudioClip[] clips, float vol, float pitchMin, float pitchMax)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip c = clips[Random.Range(0, clips.Length)];
        if (c != null) Play1(c, vol, Random.Range(pitchMin, pitchMax));
    }

    private void Play1(AudioClip clip, float vol, float pitch)
    {
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, vol * volume);
    }

    // A small health bar over its head for a moment after each hit.
    private void OnGUI()
    {
        if (!showHealthBar || Event.current.type != EventType.Repaint || Time.time > barUntil || state == State.Dead) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.1f);
        if (sp.z < 0f) return;
        float w = 60f, h = 6f;
        Rect back = new Rect(sp.x - w * 0.5f, Screen.height - sp.y, w, h);
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(new Rect(back.x - 1f, back.y - 1f, w + 2f, h + 2f), Texture2D.whiteTexture);
        GUI.color = new Color(0.75f, 0.06f, 0.08f, 1f);
        GUI.DrawTexture(new Rect(back.x, back.y, w * health / Mathf.Max(1f, maxHealth), h), Texture2D.whiteTexture);
        GUI.color = old;
    }

    private void OnDrawGizmosSelected()
    {
        float side = facingRight ? 1f : -1f;
        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(transform.position + new Vector3(lightHitCenter.x * side, lightHitCenter.y), lightHitSize);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireCube(transform.position + new Vector3(heavyHitCenter.x * side, heavyHitCenter.y), heavyHitSize);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, aggroRange);
    }
}
