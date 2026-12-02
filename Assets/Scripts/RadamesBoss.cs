using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Great Preceptor Radamés (Blasphemous 2 boss BS01) built from the game's own sprite sheets.
// Phase 1: staff form. At half health he rises into the spiked crystal form (phase 2) with claws, guilt orbs and faster charges.
// RadamesBrain (added automatically) learns the player's habits and chooses / aims his attacks.
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(BoxCollider2D))]
[RequireComponent(typeof(SpriteRenderer))]
public class RadamesBoss : MonoBehaviour
{
    [Serializable]
    public class Clip
    {
        public string name;
        public Sprite[] frames;
    }

    public enum State { Dormant, Intro, Fighting, PhaseChange, Dead }

    [Header("Identity")]
    public string bossName = "Great Preceptor Radamés";

    [Header("Stats")]
    public int maxHealth = 150;
    public int health = 150;
    [Range(0.1f, 0.9f)] public float phaseTwoAt = 0.5f;

    [Header("Arena")]
    public float groundY = -2.25f;
    public float arenaMinX = -11.5f;
    public float arenaMaxX = 11.5f;
    public float ceilingY = 11f;
    public float wakeDistance = 13f;
    public float wakeDelay = 2.5f;
    [Tooltip("When on, the boss stays asleep until something calls Activate() (the arena drop does this when the player lands).")]
    public bool waitForActivation = false;
    private bool activated;
    public void Activate() { activated = true; }

    [Header("Pacing")]
    [Tooltip("1 = original speed. Lower = slower, more readable attacks.")]
    [Range(0.3f, 1f)] public float tempo = 0.45f;
    [Tooltip("Multiplier for the pause between attacks. 1 = normal gap, 2 = twice as long.")]
    [Range(0.3f, 3f)] public float attackGap = 1f;

    [Header("Damage (player has 1000 hp)")]
    public int dmgSlam = 180;
    public int dmgSweep = 140;
    public int dmgWave = 110;
    public int dmgPillar = 200;
    public int dmgRock = 150;
    public int dmgCharge = 250;
    public int dmgClaw = 170;
    public int dmgOrb = 140;

    [Header("Animation clips (filled by the arena builder)")]
    public Clip[] clips;

    public State CurrentState => state;
    public bool IsDead => state == State.Dead;
    public int Phase => phase;
    public int CurrentHealth => health;
    public bool FacingRight => facingRight;

    private Rigidbody2D rb;
    private BoxCollider2D box;
    private SpriteRenderer sr;
    private RadamesAudio sfx;
    private RadamesBrain brain;
    private PlayerController player;
    private Collider2D playerCol;
    private readonly Dictionary<string, Sprite[]> lib = new Dictionary<string, Sprite[]>();

    private State state = State.Dormant;
    private int phase = 1;
    private bool facingRight = true;
    private bool invulnerable = true;
    private Coroutine mainRoutine;
    private RadamesAtk lastAtk = RadamesAtk.None;

    // ui
    private float barAlpha;
    private float displayHealth;
    private float flashTimer;
    private float deathTimer;
    private float idleT;
    private static Texture2D texBg, texFill, texLag, texEdge;
    private static GUIStyle titleStyle, bannerStyle;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        box = GetComponent<BoxCollider2D>();
        sr = GetComponent<SpriteRenderer>();
        sfx = GetComponent<RadamesAudio>();
        if (sfx == null) sfx = gameObject.AddComponent<RadamesAudio>();
        brain = GetComponent<RadamesBrain>();
        if (brain == null) brain = gameObject.AddComponent<RadamesBrain>();
        rb.freezeRotation = true;
        rb.gravityScale = 3f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        sr.sortingOrder = 9;
        health = maxHealth;
        displayHealth = maxHealth;
        if (clips != null)
            foreach (var c in clips)
                if (c != null && !string.IsNullOrEmpty(c.name)) lib[c.name] = c.frames;
        SetBody(1);
    }

    private void Start()
    {
        FindPlayer();
        var first = Frames("intro");
        if (first != null && first.Length > 0) sr.sprite = first[0];
        StartCoroutine(Sequence());
    }

    // ------------------------------------------------------------ helpers
    private Sprite[] Frames(string n)
    {
        return lib.TryGetValue(n, out var f) ? f : null;
    }

    private string C(string baseName)
    {
        if (phase == 2 && lib.ContainsKey(baseName + "2")) return baseName + "2";
        return baseName;
    }

    private float Dir => facingRight ? 1f : -1f;

    private void FindPlayer()
    {
        if (player != null) return;
        player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        if (player != null)
        {
            playerCol = player.GetComponent<Collider2D>();
            if (playerCol != null) Physics2D.IgnoreCollision(playerCol, box, true);
        }
    }

    private float PlayerDx => player != null ? player.transform.position.x - transform.position.x : 0f;
    private bool PlayerAlive => player != null && !player.IsDead;

    // Where the player will be 'realSeconds' from now, according to the brain (falls back to where he is now).
    private float PredictedX(float realSeconds)
    {
        float px = PlayerAlive ? player.transform.position.x : transform.position.x;
        return brain != null ? brain.PredictX(realSeconds) : px;
    }

    private void SetBody(int ph)
    {
        if (ph == 1) { box.size = new Vector2(2.6f, 4.4f); box.offset = new Vector2(0f, 2.2f); }
        else { box.size = new Vector2(3.0f, 5.6f); box.offset = new Vector2(0f, 2.8f); }
    }

    private void Face(bool right)
    {
        facingRight = right;
        sr.flipX = !right;
    }

    private void StopMoving()
    {
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
    }

    private void ClampToArena()
    {
        var p = transform.position;
        float x = Mathf.Clamp(p.x, arenaMinX + 1.5f, arenaMaxX - 1.5f);
        if (!Mathf.Approximately(x, p.x))
        {
            transform.position = new Vector3(x, p.y, p.z);
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
    }

    // Plays a clip at the given frame rate. tick(frameIndex) runs every update while a frame is on screen;
    // onFrame(frameIndex) runs exactly once when each frame first appears (use it for sounds and one-shot events).
    private IEnumerator Anim(string clip, float fps, Action<int> tick = null, Action<int> onFrame = null)
    {
        var fr = Frames(clip);
        if (fr == null || fr.Length == 0) yield break;
        float t = 0f;
        int last = -1;
        while (true)
        {
            int f = Mathf.FloorToInt(t * fps);
            if (f >= fr.Length) break;
            sr.sprite = fr[f];
            if (onFrame != null)
                for (int k = last + 1; k <= f; k++) onFrame(k);
            last = f;
            tick?.Invoke(f);
            t += Time.deltaTime * (state == State.Fighting ? tempo : 1f);
            yield return null;
        }
    }

    private bool struck;

    // Rectangle in front of the boss (x0..x1 forward, y0..y1 above the feet) that hurts the player once per attack.
    private void Strike(float x0, float x1, float y0, float y1, int dmg)
    {
        if (struck || !PlayerAlive || playerCol == null) return;
        float cx = transform.position.x + Dir * (x0 + x1) * 0.5f;
        float cy = transform.position.y + (y0 + y1) * 0.5f;
        var b = new Bounds(new Vector3(cx, cy, 0f), new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 50f));
        if (b.Intersects(playerCol.bounds))
        {
            struck = true;
            player.TakeDamage(dmg, Dir);
        }
    }

    private void Shake(float i, float d)
    {
        CameraFollow.Shake(i, d);
    }

    // Sound at the boss, or at a world x for things he spawns.
    private void Snd(RadamesAudio.Id id, float vol = 1f, float pitch = 1f)
    {
        if (sfx != null) sfx.Play(id, transform.position.x, vol, pitch);
    }

    private void SndAt(RadamesAudio.Id id, float x, float vol = 1f, float pitch = 1f)
    {
        if (sfx != null) sfx.Play(id, x, vol, pitch);
    }

    private RadamesFx Fx(string clip, Vector3 pos, float fps, float scale, bool flip = false, bool loop = false, int order = 12)
    {
        var fr = Frames(clip);
        if (fr == null || fr.Length == 0) return null;
        return RadamesFx.Spawn(fr, pos, fps, scale, flip, loop, order);
    }

    // ------------------------------------------------------------ top-level flow
    private IEnumerator Sequence()
    {
        // Dormant: the boss waits inside his rubble until the player comes close or the delay runs out.
        float wait = 0f;
        while (true)
        {
            if (waitForActivation && !activated) { wait = 0f; yield return null; continue; }
            wait += Time.deltaTime;
            FindPlayer();
            bool near = PlayerAlive && Mathf.Abs(PlayerDx) < wakeDistance;
            if (waitForActivation && wait >= wakeDelay) break;
            if (wait >= wakeDelay && near) break;
            if (wait >= wakeDelay * 3f) break;
            yield return null;
        }

        state = State.Intro;
        barAlpha = 0f;
        Snd(RadamesAudio.Id.IntroRumble);
        yield return Anim("intro", 9f, f =>
        {
            if (f == 6) Shake(0.18f, 0.5f);
            if (f == 11) Shake(0.25f, 0.6f);
        }, f =>
        {
            if (f == 6) Snd(RadamesAudio.Id.SlamImpact, 0.6f);
            if (f == 11) Snd(RadamesAudio.Id.SlamImpact, 0.8f);
        });
        Shake(0.3f, 0.8f);
        yield return Idle(0.9f, false);
        invulnerable = false;
        state = State.Fighting;
        mainRoutine = StartCoroutine(MainLoop());
    }

    private IEnumerator MainLoop()
    {
        while (state == State.Fighting)
        {
            if (!PlayerAlive) { yield return Idle(0.3f, false); continue; }

            yield return TurnIfNeeded();

            float dist = Mathf.Abs(PlayerDx);
            if (dist > 6.5f && UnityEngine.Random.value < 0.55f)
            {
                yield return WalkToward(4.2f, 2.4f);
                yield return TurnIfNeeded();
                dist = Mathf.Abs(PlayerDx);
            }

            yield return PickAttack(dist);

            float rest = (phase == 1 ? UnityEngine.Random.Range(1.2f, 1.9f) : UnityEngine.Random.Range(0.8f, 1.3f)) * attackGap;
            if (brain != null) rest *= brain.RestFactor;
            yield return Idle(rest, true);
        }
    }

    private IEnumerator PickAttack(float dist)
    {
        var ids = new List<RadamesAtk>();
        var acts = new List<Func<IEnumerator>>();
        var w = new List<float>();
        void Add(RadamesAtk id, Func<IEnumerator> a, float weight) { ids.Add(id); acts.Add(a); w.Add(weight); }

        if (phase == 1)
        {
            if (dist < 5.5f)
            {
                Add(RadamesAtk.Melee, Melee, 3f); Add(RadamesAtk.Attack01, Attack01, 2.2f); Add(RadamesAtk.LowMelee, LowMelee, 1.5f);
                Add(RadamesAtk.Buried, Buried, 1.2f); Add(RadamesAtk.Charge, Charge, 0.6f);
            }
            else if (dist < 10f)
            {
                Add(RadamesAtk.LowMelee, LowMelee, 2f); Add(RadamesAtk.Buried, Buried, 2f); Add(RadamesAtk.CastRocks, CastRocks, 1.6f);
                Add(RadamesAtk.Charge, Charge, 2f); Add(RadamesAtk.Melee, Melee, 0.8f);
            }
            else
            {
                Add(RadamesAtk.Charge, Charge, 3f); Add(RadamesAtk.Buried, Buried, 2f); Add(RadamesAtk.CastRocks, CastRocks, 2f);
                Add(RadamesAtk.LowMelee, LowMelee, 0.5f);
            }
        }
        else
        {
            if (dist < 5.5f)
            {
                Add(RadamesAtk.Melee2, Melee2, 3f); Add(RadamesAtk.PillarBurst, PillarBurst, 2f); Add(RadamesAtk.CastOrbs, CastOrbs, 1f);
                Add(RadamesAtk.Charge, Charge, 1f);
            }
            else if (dist < 10f)
            {
                Add(RadamesAtk.CastOrbs, CastOrbs, 3f); Add(RadamesAtk.PillarBurst, PillarBurst, 2f); Add(RadamesAtk.Charge, Charge, 2.5f);
                Add(RadamesAtk.CastRocks, CastRocks, 1.5f);
            }
            else
            {
                Add(RadamesAtk.Charge, Charge, 3f); Add(RadamesAtk.CastOrbs, CastOrbs, 3f); Add(RadamesAtk.CastRocks, CastRocks, 2f);
                Add(RadamesAtk.PillarBurst, PillarBurst, 1f);
            }
        }

        // avoid repeating the same move twice in a row
        for (int i = 0; i < ids.Count; i++)
            if (ids[i] == lastAtk && ids.Count > 1) w[i] *= 0.15f;

        // the brain re-weights these by what it expects to hurt this particular player most
        int pick = brain != null ? brain.Choose(ids, w) : WeightedPick(w);
        lastAtk = ids[pick];

        if (brain != null) brain.BeginAttack(lastAtk);
        yield return acts[pick]();
        if (brain != null) brain.EndAttack();
    }

    private static int WeightedPick(List<float> w)
    {
        float total = 0f;
        foreach (float x in w) total += x;
        float r = UnityEngine.Random.value * total;
        for (int i = 0; i < w.Count; i++) { r -= w[i]; if (r <= 0f) return i; }
        return w.Count - 1;
    }

    // ------------------------------------------------------------ locomotion
    private IEnumerator Idle(float seconds, bool watchBehind)
    {
        float t = 0f;
        var idle = Frames(C("idle"));
        while (t < seconds)
        {
            StopMoving();
            if (idle != null && idle.Length > 0)
            {
                idleT += Time.deltaTime;
                sr.sprite = idle[Mathf.FloorToInt(idleT * 10f) % idle.Length];
            }
            if (watchBehind && PlayerAlive && Mathf.Abs(PlayerDx) > 1.8f && (PlayerDx > 0f) != facingRight) yield break;
            // the player is standing still healing: no more waiting
            if (watchBehind && brain != null && brain.PunishNow) yield break;
            t += Time.deltaTime;
            yield return null;
        }
    }

    private IEnumerator TurnIfNeeded()
    {
        if (!PlayerAlive) yield break;
        float dx = PlayerDx;
        if (Mathf.Abs(dx) < 1.2f || (dx > 0f) == facingRight) yield break;
        StopMoving();
        Snd(RadamesAudio.Id.Turn);
        yield return Anim(C("turn"), 34f);
        Face(!facingRight);
    }

    private IEnumerator WalkToward(float stopDist, float maxTime)
    {
        var walk = Frames(C("walk"));
        float speed = (phase == 1 ? 3.4f : 4.8f) * Mathf.Max(tempo, 0.6f);
        float fps = (phase == 1 ? 12f : 15f) * Mathf.Max(tempo, 0.6f);
        float t = 0f, anim = 0f;
        int lastStepFrame = -1;
        while (t < maxTime && PlayerAlive)
        {
            float dx = PlayerDx;
            if (Mathf.Abs(dx) <= stopDist) break;
            if ((dx > 0f) != facingRight) break; // player slipped behind: let the main loop turn
            rb.linearVelocity = new Vector2(Dir * speed, rb.linearVelocity.y);
            if (walk != null && walk.Length > 0)
            {
                anim += Time.deltaTime;
                int idx = Mathf.FloorToInt(anim * fps) % walk.Length;
                sr.sprite = walk[idx];
                // a footfall twice per walk cycle
                if (idx != lastStepFrame && (idx == 0 || idx == walk.Length / 2))
                    Snd(RadamesAudio.Id.Step, phase == 1 ? 0.8f : 1f);
                lastStepFrame = idx;
            }
            ClampToArena();
            t += Time.deltaTime;
            yield return null;
        }
        StopMoving();
    }

    // ------------------------------------------------------------ phase 1 attacks
    // Staff overhead: wind-up, big arc, crushing slam that sends a crystal wave along the floor.
    private IEnumerator Melee()
    {
        struck = false;
        bool wave = false;
        yield return Anim("melee", 21f, f =>
        {
            StopMoving();
            if (f >= 12 && f <= 17) Strike(0.4f, 5.6f, 0f, 3.8f, dmgSlam);
            if (f == 12) Shake(0.08f, 0.15f);
            if (f >= 17 && !wave)
            {
                wave = true;
                Shake(0.28f, 0.35f);
                SndAt(RadamesAudio.Id.CrystalWave, transform.position.x + Dir * 2.2f);
                StartCoroutine(SpikeMarch(Dir, 22, 2.0f, 0.5f, 0.03f));
            }
        }, f =>
        {
            if (f == 9) Snd(RadamesAudio.Id.SwingHeavy);
            if (f == 12) Snd(RadamesAudio.Id.SlamImpact, 0.5f);
            if (f == 17) Snd(RadamesAudio.Id.SlamImpact, 1f);
        });
    }

    // Slower, wider swing that finishes by calling a light pillar up under where the player is going to be.
    private IEnumerator Attack01()
    {
        struck = false;
        bool pillar = false;
        yield return Anim("attack01", 20f, f =>
        {
            StopMoving();
            if (f >= 13 && f <= 18) Strike(0.3f, 4.6f, 0f, 3.6f, dmgSweep);
            if (f == 18) Shake(0.22f, 0.3f);
            if (f >= 19 && !pillar)
            {
                pillar = true;
                float target = PlayerAlive ? PredictedX(0.85f / tempo) : transform.position.x + Dir * 4f;
                StartCoroutine(PillarRoutine(target, 0.85f));
            }
        }, f =>
        {
            if (f == 11) Snd(RadamesAudio.Id.SwingHeavy, 1f, 0.9f);
            if (f == 18) Snd(RadamesAudio.Id.SlamImpact, 0.7f);
        });
    }

    // Low staff sweep along the ground: jump it.
    private IEnumerator LowMelee()
    {
        struck = false;
        yield return Anim("lowmelee", 20f, f =>
        {
            StopMoving();
            if (f >= 4 && f <= 8) Strike(0.4f, 7.2f, 0f, 1.1f, dmgSweep);
            if (f == 5) Shake(0.1f, 0.2f);
        }, f =>
        {
            if (f == 3) Snd(RadamesAudio.Id.SwingFast, 1f, 0.8f);
        });
    }

    // Hands into the ground: a line of crystals erupts toward the player.
    private IEnumerator Buried()
    {
        bool done = false;
        yield return Anim("buried", 14f, f =>
        {
            StopMoving();
            if (f >= 6 && !done)
            {
                done = true;
                StartCoroutine(SpikeMarch(Dir, 26, 2.0f, 0.5f, 0.035f));
            }
        }, f =>
        {
            if (f == 4) Snd(RadamesAudio.Id.GroundPound);
        });
    }

    private IEnumerator CastRocks()
    {
        bool done = false;
        yield return Anim(phase == 1 ? "cast1" : "cast2", 12f, f =>
        {
            StopMoving();
            if (f >= 6 && !done)
            {
                done = true;
                Shake(0.12f, 0.9f);
                StartCoroutine(RockStorm(phase == 1 ? 5 : 8));
            }
        }, f =>
        {
            if (f == 3) Snd(RadamesAudio.Id.RockCast);
        });
    }

    // Spiked dash across the arena after a flash of anticipation.
    private IEnumerator Charge()
    {
        struck = false;
        float speed = (phase == 1 ? 17f : 23f) * tempo;
        bool flash = false;
        yield return Anim(C("charge"), phase == 1 ? 30f : 36f, f =>
        {
            bool dashing = f >= 15 && f <= 33;
            if (f >= 8 && f <= 13 && !flash)
            {
                flash = true;
                Fx("anticipation", transform.position + new Vector3(Dir * 0.8f, phase == 1 ? 3.4f : 4.4f, 0f), 16f, 1.4f, false, false, 13);
            }
            if (f >= 8 && f <= 14) sr.color = Color.Lerp(Color.white, new Color(1f, 0.75f, 0.75f), 0.8f);
            else sr.color = Color.white;

            if (dashing)
            {
                rb.linearVelocity = new Vector2(Dir * speed, rb.linearVelocity.y);
                Strike(-1.9f, 2.6f, 0f, phase == 1 ? 4.2f : 5.4f, dmgCharge);
                if (f == 15) Shake(0.3f, 0.5f);
                ClampToArena();
            }
            else StopMoving();
        }, f =>
        {
            if (f == 8) Snd(RadamesAudio.Id.ChargeWarn, 1f, phase == 1 ? 1f : 1.15f);
            if (f == 15) Snd(RadamesAudio.Id.ChargeDash, 1f, phase == 1 ? 1f : 1.1f);
        });
        sr.color = Color.white;
        StopMoving();
        // hit a wall? settle with a little shake
        if (transform.position.x <= arenaMinX + 1.6f || transform.position.x >= arenaMaxX - 1.6f)
        {
            Shake(0.3f, 0.4f);
            Snd(RadamesAudio.Id.WallCrash);
        }
    }

    // ------------------------------------------------------------ phase 2 attacks
    private IEnumerator Melee2()
    {
        struck = false;
        bool shards = false;
        yield return Anim("melee2", 20f, f =>
        {
            StopMoving();
            if (f >= 7 && f <= 11) Strike(0.4f, 5.2f, 0.2f, 5.0f, dmgClaw);
            if (f >= 10 && !shards)
            {
                shards = true;
                Shake(0.2f, 0.3f);
                StartCoroutine(SpikeMarch(Dir, 10, 3.0f, 0.5f, 0.03f));
            }
        }, f =>
        {
            if (f == 5) Snd(RadamesAudio.Id.SwingFast, 1f, 1.1f);
            if (f == 10) Snd(RadamesAudio.Id.CrystalShards);
        });
    }

    // Slams the ground: three pillars at once, one under the player's predicted spot and two flanking.
    private IEnumerator PillarBurst()
    {
        bool done = false;
        yield return Anim("attack02", 13f, f =>
        {
            StopMoving();
            if (f >= 4 && !done)
            {
                done = true;
                float px = PlayerAlive ? PredictedX(0.9f / tempo) : transform.position.x;
                StartCoroutine(PillarRoutine(px, 0.9f));
                StartCoroutine(PillarRoutine(px - 4.2f, 1.15f));
                StartCoroutine(PillarRoutine(px + 4.2f, 1.4f));
            }
        }, f =>
        {
            if (f == 3) Snd(RadamesAudio.Id.GroundPound, 0.9f);
        });
    }

    // Throws guilt orbs that roll along the floor; jump or parry them.
    private IEnumerator CastOrbs()
    {
        int volleys = UnityEngine.Random.value < 0.5f ? 2 : 3;
        for (int v = 0; v < volleys; v++)
        {
            if (!PlayerAlive) yield break;
            yield return TurnIfNeeded();
            bool done = false;
            float height = v == 1 ? 2.4f : 1.2f;
            yield return Anim("cast2", 20f, f =>
            {
                StopMoving();
                if (f >= 6 && !done)
                {
                    done = true;
                    SpawnOrb(height);
                }
            }, f =>
            {
                if (f == 4) Snd(RadamesAudio.Id.OrbCast);
            });
        }
    }

    // ------------------------------------------------------------ effects
    // The wave sheet is drawn rotated 90 degrees with its pivot on the base edge, so it is stood up here:
    // -90 when travelling right, +90 with a local flip when travelling left (the mirror image).
    private void SpawnWave(float startOffset, float speed)
    {
        var pos = new Vector3(transform.position.x + Dir * startOffset, groundY + 0.05f, 0f);
        var fx = Fx("crystalWall", pos, 20f, 2.2f, !facingRight, true, 11);
        if (fx == null) return;
        fx.transform.rotation = Quaternion.Euler(0f, 0f, facingRight ? -90f : 90f);
        fx.velocity = new Vector2(Dir * speed * tempo, 0f);
        fx.lifetime = 2.2f;
        fx.damage = dmgWave;
        fx.hitSize = new Vector2(2.4f, 1.7f);
        fx.hitOffset = new Vector2(-Dir * 0.2f, 0.9f);
        fx.destroyOnHit = true;
        SndAt(RadamesAudio.Id.CrystalWave, pos.x);
    }

    private IEnumerator SpikeMarch(float dir, int count, float firstOffset, float spacing, float delay)
    {
        for (int i = 0; i < count; i++)
        {
            float x = transform.position.x + dir * (firstOffset + i * spacing);
            if (x < arenaMinX + 0.5f || x > arenaMaxX - 0.5f) break;
            float sc = UnityEngine.Random.Range(1.7f, 2.5f);
            var fx = Fx("crystalProj", new Vector3(x + UnityEngine.Random.Range(-0.1f, 0.1f), groundY, 0f), 24f * tempo, sc, UnityEngine.Random.value < 0.5f, false, 11 + (i % 2));
            if (fx != null)
            {
                fx.damage = dmgWave;
                fx.hitSize = new Vector2(Mathf.Max(0.9f, spacing * 1.5f), 2.6f);
                fx.hitOffset = new Vector2(0f, 1.3f);
                fx.hitFromFrame = 4;
                fx.hitToFrame = 12;
            }
            if (i % 3 == 0) SndAt(RadamesAudio.Id.CrystalPop, x, 0.8f, UnityEngine.Random.Range(0.85f, 1.2f));
            if (i == 0) Shake(0.1f, 0.2f);
            yield return new WaitForSeconds(delay / tempo);
        }
    }

    private IEnumerator PillarRoutine(float x, float warn)
    {
        x = Mathf.Clamp(x, arenaMinX + 1f, arenaMaxX - 1f);
        var a = Fx("anticipation", new Vector3(x, groundY + 0.5f, 0f), 12f, 1.3f, false, true, 11);
        SndAt(RadamesAudio.Id.PillarWarn, x);
        yield return new WaitForSeconds(warn / tempo);
        if (a != null) Destroy(a.gameObject);
        var fx = Fx("pillar", new Vector3(x, groundY, 0f), 20f * tempo, 3.1f, false, false, 13);
        if (fx != null)
        {
            fx.damage = dmgPillar;
            fx.hitSize = new Vector2(1.6f, 6.5f);
            fx.hitOffset = new Vector2(0f, 3.3f);
            fx.hitFromFrame = 3;
            fx.hitToFrame = 10;
        }
        SndAt(RadamesAudio.Id.PillarRise, x);
        Shake(0.22f, 0.3f);
    }

    private void SpawnOrb(float height)
    {
        var pos = new Vector3(transform.position.x + Dir * 2.4f, groundY + height, 0f);
        var fx = Fx("guilt", pos, 20f * tempo, 1.5f, !facingRight, false, 13);
        if (fx == null) return;
        fx.velocity = new Vector2(Dir * 10f * tempo, 0f);
        fx.damage = dmgOrb;
        fx.hitSize = new Vector2(1.2f, 1.2f);
        fx.hitFromFrame = 6;
        fx.hitToFrame = 28;
        fx.destroyOnHit = true;
        SndAt(RadamesAudio.Id.OrbThrow, pos.x, 1f, height > 2f ? 1.15f : 1f);
    }

    private IEnumerator RockStorm(int count)
    {
        float px = PlayerAlive ? PredictedX(1f) : transform.position.x;
        for (int i = 0; i < count; i++)
        {
            float x = (i % 2 == 0 && PlayerAlive)
                ? px + UnityEngine.Random.Range(-2.2f, 2.2f)
                : UnityEngine.Random.Range(arenaMinX + 2f, arenaMaxX - 2f);
            x = Mathf.Clamp(x, arenaMinX + 1f, arenaMaxX - 1f);
            DropRock(x);
            yield return new WaitForSeconds(UnityEngine.Random.Range(0.25f, 0.5f) / tempo);
        }
    }

    private void DropRock(float x)
    {
        var rock = Frames("rock");
        if (rock == null || rock.Length == 0) return;
        var fall = Fx("rock", new Vector3(x, ceilingY, 0f), 0f, 1.5f, false, false, 13);
        if (fall == null) return;
        fall.frames = new[] { rock[0] };
        fall.loop = true;
        fall.velocity = new Vector2(0f, -17f * tempo);
        fall.landY = groundY + 0.9f;
        fall.damage = dmgRock;
        fall.hitSize = new Vector2(1.7f, 1.7f);
        fall.destroyOnHit = true;
        fall.onLand = f =>
        {
            Shake(0.12f, 0.2f);
            SndAt(RadamesAudio.Id.RockImpact, f.transform.position.x, 1f, UnityEngine.Random.Range(0.9f, 1.1f));
            var burst = new Sprite[rock.Length - 1];
            Array.Copy(rock, 1, burst, 0, burst.Length);
            var b = RadamesFx.Spawn(burst, new Vector3(f.transform.position.x, groundY + 0.9f, 0f), 18f, 1.5f, false, false, 13);
            b.damage = dmgRock;
            b.hitSize = new Vector2(2.4f, 1.8f);
            b.hitFromFrame = 0;
            b.hitToFrame = 1;
        };
    }

    // ------------------------------------------------------------ damage, phase change, death
    /// <summary>Kills him outright from any fighting state (the K key), ignoring his invulnerable windows.</summary>
    public void Kill()
    {
        if (state == State.Dead) return;
        health = 0;
        flashTimer = 0.1f;
        Die();
    }

    public void TakeDamage(int amount, float knockbackDir = 0f)
    {
        if (state == State.Dead || invulnerable || amount <= 0) return;
        health = Mathf.Max(0, health - amount);
        flashTimer = 0.1f;
        Snd(RadamesAudio.Id.Hit, 1f, UnityEngine.Random.Range(0.92f, 1.08f));

        if (health <= 0)
        {
            Die();
            return;
        }

        if (phase == 1 && state == State.Fighting && health <= Mathf.RoundToInt(maxHealth * phaseTwoAt))
        {
            if (mainRoutine != null) StopCoroutine(mainRoutine);
            StartCoroutine(PhaseChange());
        }
    }

    private IEnumerator PhaseChange()
    {
        state = State.PhaseChange;
        invulnerable = true;
        if (brain != null) brain.CancelAttack();
        StopMoving();
        sr.color = Color.white;
        ClearHazards();
        Snd(RadamesAudio.Id.PhaseChange);

        yield return Anim("phaseChange", 16f, f => { if (f == 8) Shake(0.2f, 0.4f); }, f =>
        {
            if (f == 8) Snd(RadamesAudio.Id.SlamImpact, 0.7f);
        });
        yield return Anim("phaseChange2", 24f, f =>
        {
            if (f == 14 || f == 30 || f == 44) Shake(0.3f, 0.5f);
            if (f == 18) Fx("anticipation", transform.position + new Vector3(0f, 3.5f, 0f), 12f, 3.2f, false, false, 13);
        }, f =>
        {
            if (f == 14 || f == 30 || f == 44) Snd(RadamesAudio.Id.SlamImpact, 0.8f);
            if (f == 18) Snd(RadamesAudio.Id.CrystalShards, 1f, 0.8f);
        });

        phase = 2;
        SetBody(2);
        Shake(0.4f, 0.8f);
        yield return Idle(0.5f, false);
        invulnerable = false;
        state = State.Fighting;
        mainRoutine = StartCoroutine(MainLoop());
    }

    private void ClearHazards()
    {
        foreach (var fx in UnityEngine.Object.FindObjectsByType<RadamesFx>(FindObjectsSortMode.None))
            Destroy(fx.gameObject);
    }

    private void Die()
    {
        state = State.Dead;
        invulnerable = true;
        if (brain != null) { brain.CancelAttack(); brain.SaveModel(); }
        StopAllCoroutines();
        ClearHazards();
        StartCoroutine(DeathRoutine());
    }

    private IEnumerator DeathRoutine()
    {
        StopMoving();
        sr.color = Color.white;
        deathTimer = 0f;
        Shake(0.35f, 1.2f);
        Snd(RadamesAudio.Id.Death);
        var death = Frames("death");
        yield return Anim("death", 14f, f => { if (f == 10 || f == 30) Shake(0.25f, 0.5f); }, f =>
        {
            if (f == 10 || f == 30) Snd(RadamesAudio.Id.SlamImpact, 0.9f);
        });
        if (death != null && death.Length > 0) sr.sprite = death[death.Length - 1];
        yield return new WaitForSeconds(0.8f);
        float t = 0f;
        while (t < 3f)
        {
            t += Time.deltaTime;
            sr.color = new Color(1f, 1f, 1f, 1f - t / 3f);
            yield return null;
        }
        sr.enabled = false;
    }

    // ------------------------------------------------------------ update
    private void Update()
    {
        if (displayHealth > health) displayHealth = Mathf.MoveTowards(displayHealth, health, Time.deltaTime * 40f);
        else displayHealth = health;

        if (state == State.Fighting || state == State.PhaseChange || state == State.Dead)
            barAlpha = Mathf.MoveTowards(barAlpha, 1f, Time.deltaTime * 1.5f);

        if (state == State.Dead) deathTimer += Time.deltaTime;

        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
            if (state != State.Dead) sr.color = flashTimer > 0f ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;
        }
    }

    private void LateUpdate()
    {
        if (state == State.Dormant || state == State.Intro) StopMoving();
    }

    // ------------------------------------------------------------ defeat banner
    // Fades in after the death blow in the Blasphemous title font, and is dropped for good as soon as his cutscene comes on.
    private bool bannerHidden;

    private void OnGUI()
    {
        if (state != State.Dead) return;
        if (CutsceneDirector.IsPlaying) bannerHidden = true;
        if (bannerHidden || deathTimer <= 2.5f || deathTimer >= 8f) return;
        if (bannerStyle == null)
            bannerStyle = new GUIStyle { font = MenuUi.TitleFont, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter };
        float a = Mathf.Clamp01(Mathf.Min((deathTimer - 2.5f) / 1f, (8f - deathTimer) / 1.5f));
        string text = bossName.ToUpperInvariant() + " VANQUISHED";
        bannerStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.06f);
        var r = new Rect(0f, Screen.height * 0.33f, Screen.width, Screen.height * 0.1f);
        var prev = GUI.color;
        GUI.color = Color.white;
        bannerStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f * a);
        GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), text, bannerStyle);
        bannerStyle.normal.textColor = new Color(0.9f, 0.78f, 0.45f, a);
        GUI.Label(r, text, bannerStyle);
        GUI.color = prev;
    }
}
