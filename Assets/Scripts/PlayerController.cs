using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

// Controls: A/D or arrows = move, Space = jump, Left click = sword slash, Right click = overhead power swing,
// Shift = dash, E = teleport, R = heal, Q = ignite mode (teal flame), F = parry.
// Gamepad: left stick / D-pad = move, South (A) = jump, West (X) = slash, North (Y) = overhead power swing,
// East (B) = dash (in the air: teleport), Right shoulder = teleport, Left shoulder = heal, Right trigger = ignite, Left trigger = parry.
//
// Animations are designed to merge into each other:
//  - you stop dead to swing on the ground, but can still move through a swing in the air (see the move multipliers)
//  - every change of animation is a short cross-dissolve, never a snap
//  - from the "cancel frame" of an attack / dash / teleport you can flow into running, jumping or the next action,
//    and presses made a little early are remembered (input buffer)
//  - speed changes smoothly (acceleration), so dash -> run and attack -> run hand over without a jolt
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(BoxCollider2D))]
public partial class PlayerController : MonoBehaviour
{
    private enum State { Normal, Slash, Overhead, Dash, Teleport, Damage, Heal, Parry, Ignite, Dead }
    private enum Buffered { None, Slash, Overhead, Dash, Teleport, Parry }

    // One animated action: which frames of which clip, how long it lasts, and the frames that matter.
    [System.Serializable]
    public class ActionClip
    {
        public string clip;
        [Tooltip("First frame (0-based) shown. Skipping the first frames removes wind-up so the action reacts instantly.")]
        public int startFrame;
        public int endFrame = 15;
        [Tooltip("Seconds the whole action lasts. The frames are stretched to fit.")]
        public float duration = 0.5f;
        [Tooltip("The frame where the blow lands / the teleport happens.")]
        public int keyFrame;
        [Tooltip("From this frame you can cancel into running or the next action.")]
        public int cancelFrame = 12;
        [Tooltip("Seconds of cross-dissolve from whatever was showing before.")]
        public float blendIn = 0.06f;

        public ActionClip() { }

        public ActionClip(string clip, int startFrame, int endFrame, float duration, int keyFrame, int cancelFrame, float blendIn)
        {
            this.clip = clip;
            this.startFrame = startFrame;
            this.endFrame = endFrame;
            this.duration = duration;
            this.keyFrame = keyFrame;
            this.cancelFrame = cancelFrame;
            this.blendIn = blendIn;
        }

        // Set at runtime by Attack Speed (1 = as configured above, 2 = twice as long). Not saved.
        [System.NonSerialized] public float lengthScale = 1f;
        public float Duration => duration * lengthScale;
        public float FrameTime => Duration / Mathf.Max(1, endFrame - startFrame + 1);
        public float TimeOfFrame(int frame) => Mathf.Max(0, frame - startFrame) * FrameTime;
    }

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 6f;
    [Tooltip("How quickly you reach full speed (units/second per second). Higher = snappier.")]
    [SerializeField] private float acceleration = 60f;
    [Tooltip("How quickly you slow to a stop when you let go.")]
    [SerializeField] private float deceleration = 80f;

    [Header("Jump")]
    [SerializeField] private float jumpForce = 15f;
    [Tooltip("Press jump once more in the air for a second jump (leaves a puff of dust and smoke).")]
    [SerializeField] private bool doubleJumpEnabled = true;
    [SerializeField] private float doubleJumpForce = 13.5f;

    [Header("Ground Check")]
    [SerializeField] private float groundCheckDistance = 0.1f;
    [SerializeField] private LayerMask groundLayer = ~0;

    [Header("Controller")]
    [SerializeField] private float stickDeadzone = 0.2f;

    [Header("Blending")]
    [Tooltip("Fraction of run speed you keep while swinging ON THE GROUND: 0 = you stop dead to attack, 1 = full speed.")]
    [SerializeField, Range(0f, 1f)] private float slashMoveMultiplier = 0f;
    [SerializeField, Range(0f, 1f)] private float overheadMoveMultiplier = 0f;
    [Tooltip("Fraction of run speed you keep while swinging IN THE AIR: 1 = move freely, 0 = frozen sideways.")]
    [SerializeField, Range(0f, 1f)] private float airAttackMoveMultiplier = 1f;
    [Tooltip("An attack / dash / teleport / jump pressed up to this long before it can start is remembered and fired as soon as possible.")]
    [SerializeField] private float inputBufferTime = 0.35f;
    [Tooltip("Cross-dissolve when switching between idle, run and the air poses.")]
    [SerializeField] private float locomotionBlend = 0.1f;
    [SerializeField] private float airBlend = 0.07f;
    [Tooltip("Landing animation length, and the fall speed needed to trigger it.")]
    [SerializeField] private float landDuration = 0.22f;
    [SerializeField] private float landMinSpeed = 4f;
    [Tooltip("Moving cuts the landing animation short after this many seconds.")]
    [SerializeField] private float landCancelAfter = 0.06f;

    [Header("Attack Speed")]
    [Tooltip("How fast every attack plays (slash, overhead and air attack): 1 = as set in the clips below, 0.75 = a third slower, 0.5 = twice as long. The swing, the moment the blow lands and when you can cancel all slow down together.")]
    [SerializeField, Range(0.3f, 1.5f)] private float attackSpeed = 0.75f;

    [Header("Sword Slash (left click)")]
    [SerializeField] private ActionClip slash = new ActionClip("sword_slash", 2, 15, 0.42f, 8, 12, 0.05f);
    [SerializeField] private float attackRange = 1.2f;
    [SerializeField] private float attackHeight = 0.75f; // roughly chest height above the player's feet

    [Header("Overhead Attack (right click)")]
    [SerializeField] private ActionClip overhead = new ActionClip("overhead_attack", 4, 15, 0.56f, 8, 12, 0.05f);
    [SerializeField] private float overheadRange = 1.6f;

    [Header("Heavy Air Attack (any attack while airborne)")]
    [Tooltip("Played instead of the slash / overhead clips when the attack starts in the air. Ignored if the clip doesn't exist.")]
    [SerializeField] private ActionClip airSlash = new ActionClip("heavy_air", 0, 16, 0.48f, 8, 13, 0.05f);

    [Header("Heavy Weapon Impact Effects")]
    [SerializeField] private bool impactEffects = true;
    [Tooltip("Off = the normal sword slash (left click) has no sparks, dust, screen shake or hit-stop. The overhead and air attacks keep theirs.")]
    [SerializeField] private bool slashEffects = false;
    [Tooltip("Off = a left click in the air plays the plain slash, with no flame, smoke or sparks. On = it plays the heavy flaming air attack.")]
    [SerializeField] private bool heavyEffectsOnAirSlash = false;

    [Tooltip("Screen shake on the key frame of every swing, even one that hits nothing (strength, seconds).")]
    [SerializeField] private float swingShake = 0.06f;
    [SerializeField] private float swingShakeTime = 0.12f;
    [Tooltip("Extra screen shake when the blow connects with the boss (strength, seconds).")]
    [SerializeField] private float hitShake = 0.18f;
    [SerializeField] private float hitShakeTime = 0.22f;
    [Tooltip("Real-time seconds the game freezes when a blow connects with the boss.")]
    [SerializeField] private float hitStopTime = 0.07f;
    [Tooltip("The overhead attack's shake, hit-stop and sparks are this much stronger.")]
    [SerializeField] private float overheadImpactBoost = 1.5f;

    [Header("Sword damage (testing)")]
    [Tooltip("The normal damage of a slash (left click). Kept here so it can be switched back.")]
    [SerializeField] private int slashDamage = 1;
    [Tooltip("The normal damage of the overhead swing (right click) and the air attack.")]
    [SerializeField] private int overheadDamage = 2;
    [Tooltip("TESTING: on = every hit does One Shot Damage, so everything dies in one blow. Untick it to go back to Slash Damage / Overhead Damage above.")]
    [SerializeField] private bool oneShotMode = true;
    [SerializeField] private int oneShotDamage = 999999;
    [Tooltip("Eviterno only: each hit takes this fraction of HIS max health (0.75 = three quarters). Set to 0 to use the normal / one-shot damage above.")]
    [SerializeField, Range(0f, 1f)] private float eviternoDamageFraction = 0.75f;

    [Header("Power and Healing (shown on the HUD)")]
    [SerializeField] private float maxPower = 100f;
    [Tooltip("Power you start with.")]
    [SerializeField] private float power = 34f;
    [Tooltip("Power spent on one heal. Max Power / Heal Cost = the heals you can hold.")]
    [SerializeField] private float healCost = 33f;
    [SerializeField] private int healAmount = 400;
    [Tooltip("Power gained when a swing hits the boss.")]
    [SerializeField] private float powerPerHit = 10f;
    [SerializeField] private float powerPerOverheadHit = 18f;
    [SerializeField] private float healCooldown = 0.6f;

    [Header("Heal Animation (R / left shoulder)")]
    [Tooltip("The heal plays this clip. Its Key Frame is the instant he crushes the flask: the health arrives, the power is spent and the red effect bursts out then. Build the clip with Tools > Penitent > Attach Heal Animation.")]
    [SerializeField] private ActionClip healAnim = new ActionClip("heal", 0, 29, 1.1f, 9, 24, 0.06f);
    [Tooltip("Screen shake (strength, seconds) at the crush.")]
    [SerializeField] private float healShake = 0.14f;
    [SerializeField] private float healShakeTime = 0.22f;
    [Tooltip("Real-time seconds the game freezes for at the crush.")]
    [SerializeField] private float healHitStop = 0.05f;

    [Header("Audio - Heal")]
    [Tooltip("Played at the moment of the crush. One is picked at random if there are several.")]
    [SerializeField] private AudioClip[] healSounds;
    [SerializeField, Range(0f, 1f)] private float healSoundVolume = 0.9f;
    [Tooltip("Played from the first frame of the heal animation until the crush (the charge-up). Cut off if the heal is interrupted.")]
    [SerializeField] private AudioClip[] healChargeSounds;
    [SerializeField, Range(0f, 1f)] private float healChargeVolume = 0.8f;
    [Tooltip("Seconds the charge-up fades out over when the crush lands.")]
    [SerializeField] private float healChargeFade = 0.08f;

    [Header("Dash (Shift)")]
    [SerializeField] private ActionClip dash = new ActionClip("dash", 3, 15, 0.40f, 4, 12, 0.05f);
    [SerializeField] private float dashSpeed = 18f;
    [Tooltip("Frame at which the burst of speed is over and the dash slides to a stop.")]
    [SerializeField] private int dashMoveEndFrame = 11;
    [SerializeField] private float dashCooldown = 0.6f;
    [Tooltip("How fast the dash (slide) plays: 1 = the original speed, 0.8 = slightly slower and a touch longer. The distance covered stays about the same.")]
    [SerializeField, Range(0.4f, 1.2f)] private float dashTempo = 0.8f;
    [Tooltip("The dash only starts on the ground, and is cancelled if the ground disappears for longer than this (seconds). Prevents sliding through the air.")]
    [SerializeField] private float dashGroundGrace = 0.06f;

    [Header("Teleport (E)")]
    [Tooltip("The frame at which you actually move is this clip's Key Frame (the vortex has swallowed you by then).")]
    [SerializeField] private ActionClip teleport = new ActionClip("teleport", 0, 15, 0.62f, 8, 12, 0.08f);
    [Tooltip("How far the teleport carries you in the direction you face. It stops short of walls.")]
    [SerializeField] private float teleportDistance = 6f;
    [SerializeField] private float teleportCooldown = 1f;

    [Header("Health, damage and death")]
    [SerializeField] private int maxHealth = 1000;
    [SerializeField] private ActionClip damage = new ActionClip("damage", 0, 15, 0.5f, 0, 10, 0.05f);
    [SerializeField] private float invulnerableTime = 1f;
    [SerializeField] private Vector2 knockback = new Vector2(4f, 3f);
    [SerializeField] private ActionClip death = new ActionClip("death", 0, 15, 1.3f, 0, 15, 0.1f);
    [Tooltip("Seconds after dying before the level restarts.")]
    [SerializeField] private float respawnDelay = 2.2f;
    [Tooltip("Testing only: H = take 1 damage, K = die, C = swap character. Switch off once real hazards exist.")]
    [SerializeField] private bool enableDebugKeys = true;

    [Header("Audio - Sword Swing")]
    // Clips are played in order and alternate when attacks are chained (A, B, A, B...).
    [SerializeField] private AudioClip[] swordSwingSounds;
    [SerializeField, Range(0f, 1f)] private float swordSwingVolume = 0.8f;
    // If the next attack starts later than this (seconds) after the previous one, the sequence restarts from the first clip.
    [SerializeField] private float swordComboWindow = 1f;

    [Header("Audio - Destroying Decorations")]
    [SerializeField, Range(0f, 1f)] private float foliageDestroyVolume = 0.8f;
    // Bush / flower / sunflower use the plant sounds. Names are matched case-insensitively ("Flower" also matches "Sunflower").
    [SerializeField] private AudioClip[] plantDestroySounds;
    [SerializeField] private string[] plantNameKeywords = { "Bush", "Flower" };
    // Trees keep their own tree-hit sounds (this field was previously called foliageDestroySounds).
    [FormerlySerializedAs("foliageDestroySounds")]
    [SerializeField] private AudioClip[] treeDestroySounds;
    [SerializeField] private string[] treeNameKeywords = { "Tree" };

    [Header("Extra systems (added automatically if missing)")]
    [Tooltip("Adds PlayerSfx: sounds for walk, jump, land, dash, attacks, teleport, damage, death and hits.")]
    [SerializeField] private bool autoAddSfx = true;
    [Tooltip("Adds PlayerTelemetry: records the last 30s of behaviour into a live file (F9 = show on screen, F10 = open folder).")]
    [SerializeField] private bool autoAddTelemetry = true;

    [Header("Wall Contact")]
    [Tooltip("While airborne, don't push into a wall: stops the player sticking to it when a direction key is held.")]
    [SerializeField] private float wallCheckDistance = 0.05f;

    private Rigidbody2D rb;
    private BoxCollider2D boxCollider;
    private SpriteRenderer spriteRenderer;
    private SpriteAnimator spriteAnimator;
    private AudioSource audioSource;      // one-shot effects (destroying decorations)
    private AudioSource healSource;       // the heal charge-up, so it can be cut when the crush lands or the heal is interrupted
    private float healFadeStart = -1f;
    private AudioSource swordSource;      // sword swings, so a new swing can cut off the previous tail
    private float[] swordStartOffsets;    // seconds of leading silence to skip in each sword clip
    private int nextSwordSoundIndex;
    private float lastSwordSoundTime = -999f;

    private float clock;                 // our own game clock (advanced in StepFrame), used for cooldowns and input buffers
    private State state = State.Normal;
    private float moveInput;
    private bool jumpRequested;
    private bool airJumpRequested, airJumpUsed;
    private float lastGroundedTime;
    private bool isGrounded;
    private bool wasGrounded = true;
    private bool facingRight = true;

    // This frame's button presses
    private bool pJump, pSlash, pOverhead, pDash, pTeleport, pHeal, pParry, pIgnite;
    private Buffered buffered = Buffered.None;
    private float bufferedUntil;
    private bool jumpBuffered;
    private float jumpBufferedUntil;

    // The action currently playing
    private float actionElapsed;
    private bool attackHitApplied;
    private float attackReach;
    private float healReadyTime;
    private bool healApplied;
    private bool healFree;               // true when this heal was started at full health: it costs nothing
    private ActionClip attackClip;       // the clip the current attack plays (slash, overhead or the air version)
    private float dashDirection = 1f;
    private float dashReadyTime;
    private float dashAirTime;           // how long the ground has been missing during the current dash
    private bool teleportMoved;
    private float teleportReadyTime;
    private float defaultGravity;
    private RigidbodyInterpolation2D defaultInterpolation;

    // Landing
    private float lastVelocityY;
    private bool landedFlag;
    private float landImpactSpeed;
    private float landTimer;

    // Health
    private int health;
    private float invulnerableUntil;
    private float deathTimer;
    private bool restarting;

    private readonly RaycastHit2D[] wallHits = new RaycastHit2D[8];
    private ContactFilter2D wallFilter;
    private DashTrail dashTrail;

    public float FacingDirection => facingRight ? 1f : -1f;

    public int CurrentHealth
    {
        get
        {
            return health;
        }
    }
    public int MaxHealth
    {
        get
        {
            return maxHealth;
        }
    }
    public bool IsDead
    {
        get
        {
            return state == State.Dead;
        }
    }

    // ---- Read-only info + events for the sound and behaviour-recording systems ----

    /// <summary>Fired whenever the player jumps, lands, dashes, attacks, teleports, is hurt, dies or lands a hit.</summary>
    public event System.Action<PlayerAction, float> ActionPerformed;
    /// <summary>Fired on every button press (even ones that do nothing): "jump", "slash", "overhead", "dash", "teleport".</summary>
    public event System.Action<string> InputPressed;

    public bool IsGrounded => isGrounded;
    public float MoveInputValue => moveInput;
    public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;
    public bool HasCustomSwingSounds
    {
        get
        {
            if (swordSwingSounds == null) return false;
            foreach (AudioClip c in swordSwingSounds)
            {
                if (c != null) return true;
            }
            return false;
        }
    }

    /// <summary>Idle, Run, Jump, Fall, Slash, Overhead, AirAttack, Dash, Teleport, Damage or Dead.</summary>
    public string StateName
    {
        get
        {
            switch (state)
            {
                case State.Normal:
                    if (!isGrounded) return rb != null && rb.linearVelocity.y > 0.1f ? "Jump" : "Fall";
                    return Mathf.Abs(moveInput) > 0.1f ? "Run" : "Idle";
                case State.Slash:
                case State.Overhead:
                    return attackClip == airSlash ? "AirAttack" : state.ToString();
                default:
                    return state.ToString();
            }
        }
    }

    private void Raise(PlayerAction action, float value = 0f)
    {
        ActionPerformed?.Invoke(action, value);
    }

    public float Power => power;
    public float MaxPower => maxPower;
    public float HealCost => healCost;
    public int HealAmount => healAmount;
    public bool IsHealing => state == State.Heal;
    // How many heals the current power pays for / the most it can ever hold.
    public int HealCharges => Mathf.FloorToInt(power / Mathf.Max(1f, healCost) + 0.001f);
    public int MaxHealCharges => Mathf.FloorToInt(maxPower / Mathf.Max(1f, healCost) + 0.001f);

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        boxCollider = GetComponent<BoxCollider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        spriteAnimator = GetComponent<SpriteAnimator>();
        defaultGravity = rb.gravityScale;
        dashTrail = GetComponent<DashTrail>();
        if (dashTrail == null)
        {
            dashTrail = gameObject.AddComponent<DashTrail>();
        }
        defaultInterpolation = rb.interpolation;
        health = maxHealth;

        wallFilter = new ContactFilter2D();
        wallFilter.useTriggers = false;
        wallFilter.SetLayerMask(groundLayer);

        AudioSource[] sources = GetComponents<AudioSource>();
        audioSource = sources.Length > 0 ? sources[0] : gameObject.AddComponent<AudioSource>();
        swordSource = sources.Length > 1 ? sources[1] : gameObject.AddComponent<AudioSource>();
        ConfigureSfxSource(audioSource);
        ConfigureSfxSource(swordSource);

        CacheSwordStartOffsets();

        if (autoAddSfx && GetComponent<PlayerSfx>() == null)
        {
            gameObject.AddComponent<PlayerSfx>();
        }
        if (autoAddTelemetry && GetComponent<PlayerTelemetry>() == null)
        {
            gameObject.AddComponent<PlayerTelemetry>();
        }
        if (GetComponent<IgniteFx>() == null)
        {
            gameObject.AddComponent<IgniteFx>();
        }
        if (GetComponent<IgniteFlames>() == null)
        {
            gameObject.AddComponent<IgniteFlames>();
        }
    }

    private static void ConfigureSfxSource(AudioSource source)
    {
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
    }

    // Some sword clips begin with silence. Find the first audible sample so the sound lines up with the button press.
    private void CacheSwordStartOffsets()
    {
        int count = swordSwingSounds != null ? swordSwingSounds.Length : 0;
        swordStartOffsets = new float[count];

        for (int i = 0; i < count; i++)
        {
            AudioClip clip = swordSwingSounds[i];
            if (clip == null || clip.loadType == AudioClipLoadType.Streaming)
            {
                continue;
            }

            float[] data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0))
            {
                continue;
            }

            for (int s = 0; s < data.Length; s++)
            {
                if (Mathf.Abs(data[s]) > 0.01f)
                {
                    float seconds = (s / clip.channels) / (float)clip.frequency;
                    swordStartOffsets[i] = Mathf.Max(0f, seconds - 0.02f);
                    break;
                }
            }
        }
    }

    // ------------------------------------------------------------------ update

    private void Update()
    {
        if (PauseMenu.BlocksGameplayInput) return;   // paused (or the frame the pause menu closed)

        float move = ReadInput();

        if (InputPressed != null)
        {
            if (pJump) InputPressed("jump");
            if (pSlash) InputPressed("slash");
            if (pOverhead) InputPressed("overhead");
            if (pDash) InputPressed("dash");
            if (pTeleport) InputPressed("teleport");
            if (pParry) InputPressed("parry");
            if (pIgnite) InputPressed("ignite");
        }

        StepFrame(Time.deltaTime, move);
    }

    // One frame of game logic. Kept separate from Update so it can be driven with a fake clock and scripted input.
    private void StepFrame(float dt, float move)
    {
        clock += dt;
        UpdateIgnite(dt);
        if (state != State.Normal) wallClinging = false;

        if (landedFlag)
        {
            landedFlag = false;
            Raise(PlayerAction.Land, landImpactSpeed);
            if (state == State.Normal && landImpactSpeed > landMinSpeed)
            {
                StartLanding();
            }
        }

        switch (state)
        {
            case State.Dead:
                moveInput = 0f;
                deathTimer += dt;
                if (!restarting && deathTimer >= respawnDelay)
                {
                    Restart();
                }
                break;

            case State.Damage:
                moveInput = 0f;
                actionElapsed += dt;
                ProcessAction(move, damage);
                break;

            case State.Dash:
                moveInput = 0f;
                actionElapsed += dt;
                ProcessAction(move, dash);
                break;

            case State.Heal:
                moveInput = 0f;
                actionElapsed += dt;
                if (!healApplied && actionElapsed >= healAnim.TimeOfFrame(healAnim.keyFrame))
                {
                    healApplied = true;
                    ApplyHeal();
                }
                ProcessAction(move, healAnim);
                break;

            case State.Teleport:
                moveInput = 0f;
                actionElapsed += dt;
                if (!teleportMoved && actionElapsed >= teleport.TimeOfFrame(teleport.keyFrame))
                {
                    teleportMoved = true;
                    DoTeleportMove();
                }
                ProcessAction(move, teleport);
                break;

            case State.Parry:
                UpdateParry(dt, move);
                break;

            case State.Ignite:
                UpdateIgniteAction(dt, move);
                break;

            case State.Slash:
            case State.Overhead:
                UpdateAttack(dt, move);
                break;


            default:
                UpdateNormal(move);
                break;
        }

        UpdateFacing();
        UpdateAnimation(dt);
    }

    // Reads the keyboard, mouse and gamepad. Returns the horizontal move input and sets this frame's button presses.
    private float ReadInput()
    {
        float move = 0f;
        pJump = pSlash = pOverhead = pDash = pTeleport = pHeal = pParry = pIgnite = false;

        // Keyboard: A/D and Left/Right Arrow move, Space jumps, Shift dashes, E teleports.
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
            {
                move -= 1f;
            }
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
            {
                move += 1f;
            }
            pJump |= keyboard.spaceKey.wasPressedThisFrame;
            pDash |= keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame;
            pTeleport |= keyboard.eKey.wasPressedThisFrame;
            pHeal |= keyboard.rKey.wasPressedThisFrame;
            pIgnite |= keyboard.qKey.wasPressedThisFrame;
            pParry |= keyboard.fKey.wasPressedThisFrame;

            if (enableDebugKeys)
            {
                if (keyboard.hKey.wasPressedThisFrame)
                {
                    TakeDamage(100);
                }
                if (keyboard.kKey.wasPressedThisFrame)
                {
                    Die();
                }
                if (keyboard.cKey.wasPressedThisFrame && spriteAnimator != null)
                {
                    spriteAnimator.CycleSkin(); // swap between the characters
                }
            }
        }

        // Mouse: right click = parry. Left click = the attack: while the power (ignite mode) is ON it is the overhead power swing
        // (what right click used to do), otherwise it is the normal sword slash.
        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (ignited) pOverhead = true;
                else pSlash = true;
            }
            pParry |= mouse.rightButton.wasPressedThisFrame;
        }

        // Controller: left stick moves, South jumps, West = slash, North = overhead, East = dash, Right shoulder = teleport.
        var gamepad = Gamepad.current;
        if (gamepad != null)
        {
            float stickX = gamepad.leftStick.x.value;
            if (Mathf.Abs(stickX) > stickDeadzone)
            {
                move = Mathf.Clamp(move + stickX, -1f, 1f);
            }
            if (Mathf.Abs(gamepad.dpad.x.value) > 0.5f)
            {
                move = Mathf.Clamp(move + gamepad.dpad.x.value, -1f, 1f);
            }
            pJump |= gamepad.buttonSouth.wasPressedThisFrame;
            pSlash |= gamepad.buttonWest.wasPressedThisFrame;
            pOverhead |= gamepad.buttonNorth.wasPressedThisFrame;
            pParry |= gamepad.leftTrigger.wasPressedThisFrame;
            pIgnite |= gamepad.rightTrigger.wasPressedThisFrame;
            pDash |= gamepad.buttonEast.wasPressedThisFrame;
            pTeleport |= gamepad.rightShoulder.wasPressedThisFrame;
            pHeal |= gamepad.leftShoulder.wasPressedThisFrame;
        }

        return move;
    }

    private void UpdateNormal(float move)
    {
        moveInput = Mathf.Clamp(move, -1f, 1f);

        if (HandleWallClingInput())
        {
            return;   // the jump press kicked the player off the wall
        }

        if (pHeal && TryHeal())
        {
            return;   // the heal animation has taken over
        }

        // A press made a moment ago (during the previous action) counts as pressed now.
        bool slashNow = pSlash, overheadNow = pOverhead, dashNow = pDash, teleportNow = pTeleport, parryNow = pParry;
        if (buffered != Buffered.None)
        {
            if (clock <= bufferedUntil)
            {
                slashNow |= buffered == Buffered.Slash;
                overheadNow |= buffered == Buffered.Overhead;
                dashNow |= buffered == Buffered.Dash;
                teleportNow |= buffered == Buffered.Teleport;
                parryNow |= buffered == Buffered.Parry;
            }
            buffered = Buffered.None;
        }

        // Jump is buffered too, so pressing it just before landing still jumps.
        if (pJump)
        {
            jumpBuffered = true;
            jumpBufferedUntil = clock + inputBufferTime;
        }
        if (jumpBuffered && clock > jumpBufferedUntil)
        {
            jumpBuffered = false;
        }

        if (teleportNow && clock >= teleportReadyTime)
        {
            StartTeleport();
        }
        else if (dashNow && clock >= dashReadyTime && isGrounded)
        {
            // GROUND CHECK: the dash (slide) can only start while standing on the ground
            StartDash(move);
        }
        else if (dashNow && !isGrounded && clock >= teleportReadyTime)
        {
            // Shift in the air = the same teleport as E, towards the direction held (or the way we face)
            if (Mathf.Abs(move) > 0.1f) SetFacing(move > 0f);
            StartTeleport();
        }
        else if (parryNow && clock >= parryReadyTime)
        {
            StartParry(move);
        }
        else if (overheadNow)
        {
            StartAttack(State.Overhead, move);
        }
        else if (slashNow)
        {
            StartAttack(State.Slash, move);
        }
        else if (jumpBuffered && isGrounded)
        {
            jumpRequested = true;
            jumpBuffered = false;
            landTimer = 0f;
        }
        else if (pJump && DoubleJumpAvailable && !isGrounded && !airJumpUsed && Time.time - lastGroundedTime > 0.12f)
        {
            // second jump in mid-air
            airJumpRequested = true;
            airJumpUsed = true;
            jumpBuffered = false;
        }
    }

    // ----------------------------------------------------------- action timeline

    // Shared by every timed action: remembers early presses and lets the action flow into the next one.
    private void ProcessAction(float move, ActionClip clip)
    {
        if (pSlash) Buffer(Buffered.Slash);
        if (pOverhead) Buffer(Buffered.Overhead);
        if (pDash) Buffer(Buffered.Dash);
        if (pTeleport) Buffer(Buffered.Teleport);
        if (pParry) Buffer(Buffered.Parry);
        if (pJump)
        {
            jumpBuffered = true;
            jumpBufferedUntil = clock + inputBufferTime;
        }

        if (actionElapsed >= clip.TimeOfFrame(clip.cancelFrame))
        {
            if (TryStartBuffered(move))
            {
                return;
            }

            // Past the cancel frame, holding a direction (or a pending jump) ends the action so the recovery flows into running.
            if (Mathf.Abs(move) > 0.1f || (jumpBuffered && isGrounded))
            {
                ExitAction();
                return;
            }
        }

        if (actionElapsed >= clip.Duration)
        {
            ExitAction();
        }
    }

    private void Buffer(Buffered action)
    {
        buffered = action;
        bufferedUntil = clock + inputBufferTime;
    }

    private bool TryStartBuffered(float move)
    {
        if (buffered == Buffered.None || clock > bufferedUntil)
        {
            buffered = Buffered.None;
            return false;
        }

        Buffered pending = buffered;
        switch (pending)
        {
            case Buffered.Slash:
                buffered = Buffered.None;
                ExitAction();
                StartAttack(State.Slash, move);
                return true;
            case Buffered.Overhead:
                buffered = Buffered.None;
                ExitAction();
                StartAttack(State.Overhead, move);
                return true;
            case Buffered.Dash:
                if (!isGrounded)
                {
                    buffered = Buffered.None;
                    if (clock < teleportReadyTime) return false;   // a dash pressed in the air becomes the teleport
                    if (Mathf.Abs(move) > 0.1f) SetFacing(move > 0f);
                    ExitAction();
                    StartTeleport();
                    return true;
                }
                if (clock < dashReadyTime)
                {
                    return false;
                }
                buffered = Buffered.None;
                ExitAction();
                StartDash(move);
                return true;
            case Buffered.Parry:
                if (clock < parryReadyTime)
                {
                    return false;
                }
                buffered = Buffered.None;
                ExitAction();
                StartParry(move);
                return true;
            case Buffered.Teleport:
                if (clock < teleportReadyTime)
                {
                    return false;
                }
                buffered = Buffered.None;
                ExitAction();
                StartTeleport();
                return true;
        }

        return false;
    }

    // Leaves the current action, putting gravity / interpolation back if it had changed them.
    private void ExitAction()
    {
        if (spriteAnimator != null)
        {
            spriteAnimator.HideEffects = false;
            spriteAnimator.HideFire = false;
        }
        if (state == State.Dash && dashTrail != null)
        {
            dashTrail.End();
        }
        ExitActionCore();
    }

    private void ExitActionCore()
    {
        if (state == State.Dash)
        {
            rb.gravityScale = defaultGravity;
        }
        else if (state == State.Teleport)
        {
            rb.gravityScale = defaultGravity;
            rb.interpolation = defaultInterpolation;
            rb.linearVelocity = Vector2.zero;
        }

        state = State.Normal;
    }

    // ----------------------------------------------------------------- attacks

    private void StartAttack(State kind, float move)
    {
        if (ignited && kind == State.Slash) kind = State.Overhead;   // ignited: every attack is the flaming overhead power swing
        bool isOverhead = kind == State.Overhead;
        bool inAir = !isGrounded && (isOverhead || heavyEffectsOnAirSlash) && spriteAnimator != null && spriteAnimator.FrameCount(airSlash.clip) > 0;
        ActionClip clip = inAir ? airSlash : (isOverhead ? overhead : slash);
        attackClip = clip;
        clip.lengthScale = 1f / Mathf.Max(0.1f, attackSpeed);
        if (clip == slash)
        {
            // Left click swings at exactly the right-click speed: same time per frame as the overhead swing.
            float overheadFrameTime = overhead.duration / Mathf.Max(1, overhead.endFrame - overhead.startFrame + 1) / Mathf.Max(0.1f, attackSpeed);
            clip.lengthScale = overheadFrameTime * (slash.endFrame - slash.startFrame + 1) / Mathf.Max(0.01f, slash.duration);
        }   // Attack Speed slows the swing, the hit and the cancel window together

        // Running one way and swinging: turn to face the way you're running, so the swing goes where you're headed.
        if (Mathf.Abs(move) > 0.1f)
        {
            SetFacing(move > 0f);
        }

        state = kind;
        actionElapsed = 0f;
        attackHitApplied = false;
        attackReach = isOverhead ? overheadRange : attackRange;
        // A rooted attack (move multiplier 0) stops you dead on the ground the moment the swing starts, instead of sliding on.
        if (isGrounded && (isOverhead ? overheadMoveMultiplier : slashMoveMultiplier) <= 0.001f)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
        jumpRequested = false;
        landTimer = 0f;

        if (spriteAnimator != null)
        {
            // Left click (slash) plays no flame or smoke. Overhead (right click) keeps them.
            spriteAnimator.HideEffects = kind == State.Slash && clip != airSlash && !slashEffects;
            spriteAnimator.HideFire = false;   // the orange flame always shows; ignite adds the teal miasma on top
            spriteAnimator.PlaySegment(clip.clip, clip.startFrame, clip.endFrame, clip.Duration, clip.blendIn);
        }
        PlaySwordSwingSound();
        Raise(inAir ? PlayerAction.AirAttack : (isOverhead ? PlayerAction.Overhead : PlayerAction.Slash));
    }

    private void UpdateAttack(float dt, float move)
    {
        ActionClip clip = attackClip != null ? attackClip : (state == State.Overhead ? overhead : slash);
        actionElapsed += dt;

        if (!attackHitApplied && actionElapsed >= clip.TimeOfFrame(clip.keyFrame))
        {
            PerformAttackHit(attackReach);
            attackHitApplied = true;
        }

        // How much you can still move while swinging: rooted on the ground (multiplier 0), free in the air.
        float moveMultiplier = isGrounded ? (state == State.Overhead ? overheadMoveMultiplier : slashMoveMultiplier) : airAttackMoveMultiplier;
        moveInput = Mathf.Clamp(move, -1f, 1f) * moveMultiplier;

        ProcessAction(move, clip);
    }

    // ------------------------------------------------------------------- dash

    private void StartDash(float move)
    {
        dashDirection = Mathf.Abs(move) > 0.1f ? Mathf.Sign(move) : (facingRight ? 1f : -1f);
        SetFacing(dashDirection > 0f);
        dash.lengthScale = 1f / Mathf.Max(0.1f, dashTempo);   // Dash Tempo slows the slide

        state = State.Dash;
        actionElapsed = 0f;
        dashReadyTime = clock + dashCooldown;
        dashAirTime = 0f;
        jumpRequested = false;
        landTimer = 0f;
        rb.gravityScale = 0f;

        if (spriteAnimator != null)
        {
            spriteAnimator.PlaySegment(dash.clip, dash.startFrame, dash.endFrame, dash.Duration, dash.blendIn);
        }
        if (dashTrail != null)
        {
            dashTrail.Begin(dashDirection);
        }
        Raise(PlayerAction.Dash);
    }

    // Fast at the start, easing off through the burst frames, then sliding to a stop in the recovery.
    private float DashVelocity()
    {
        float burstEnd = Mathf.Max(0.02f, dash.TimeOfFrame(dashMoveEndFrame));
        float profile;
        if (actionElapsed < burstEnd)
        {
            float u = actionElapsed / burstEnd;
            profile = 1f - 0.75f * u * u;
        }
        else
        {
            float u = Mathf.Clamp01((actionElapsed - burstEnd) / Mathf.Max(0.02f, dash.Duration - burstEnd));
            profile = 0.25f * (1f - u);
        }

        return dashDirection * dashSpeed * dashTempo * profile;
    }

    // --------------------------------------------------------------- teleport

    private void StartTeleport()
    {
        state = State.Teleport;
        actionElapsed = 0f;
        teleportMoved = false;
        teleportReadyTime = clock + teleportCooldown;
        invulnerableUntil = Mathf.Max(invulnerableUntil, clock + teleport.duration);
        jumpRequested = false;
        landTimer = 0f;

        rb.gravityScale = 0f;
        rb.linearVelocity = Vector2.zero;
        rb.interpolation = RigidbodyInterpolation2D.None; // so the jump in position isn't smoothed into a slide

        if (spriteAnimator != null)
        {
            spriteAnimator.PlaySegment(teleport.clip, teleport.startFrame, teleport.endFrame, teleport.duration, teleport.blendIn);
        }
        Raise(PlayerAction.Teleport);
    }

    // Moves the player forward, stopping just short of any wall in the way.
    private void DoTeleportMove()
    {
        float direction = facingRight ? 1f : -1f;
        float distance = teleportDistance;
        if (TryGetWallDistance(direction, teleportDistance, out float wallDistance))
        {
            distance = Mathf.Max(0f, wallDistance - 0.02f);
        }

        Vector3 trailFrom = transform.position;
        Vector2 target = rb.position + new Vector2(direction * distance, 0f);
        rb.position = target;
        transform.position = new Vector3(target.x, target.y, transform.position.z);
        Physics2D.SyncTransforms();
        if (dashTrail != null) dashTrail.Path(trailFrom, transform.position, 0.7f);   // blue trail, like the slide
    }

    // ------------------------------------------------------- damage and death

    // Call this from hazards / enemies. knockbackDirection: -1 = push left, 1 = push right, 0 = push away from the way we face.
    public void TakeDamage(int amount, float knockbackDirection = 0f)
    {
        if (state == State.Dead || clock < invulnerableUntil || amount <= 0)
        {
            return;
        }

        if (TryParryHit(amount, knockbackDirection))
        {
            return;
        }

        ExitAction();
        health = Mathf.Max(0, health - amount);
        if (health <= 0)
        {
            Die();
            return;
        }

        StopHealCharge();
        state = State.Damage;
        actionElapsed = 0f;
        invulnerableUntil = clock + invulnerableTime;
        jumpRequested = false;
        landTimer = 0f;
        buffered = Buffered.None;

        float direction = Mathf.Abs(knockbackDirection) > 0.01f ? Mathf.Sign(knockbackDirection) : (facingRight ? -1f : 1f);
        rb.linearVelocity = new Vector2(direction * knockback.x, knockback.y);

        if (spriteAnimator != null)
        {
            spriteAnimator.PlaySegment(damage.clip, damage.startFrame, damage.endFrame, damage.duration, damage.blendIn);
        }
        Raise(PlayerAction.Damage, amount);
    }

    public void Die()
    {
        if (state == State.Dead)
        {
            return;
        }

        ExitAction();
        health = 0;
        StopHealCharge();
        state = State.Dead;
        deathTimer = 0f;
        jumpRequested = false;
        landTimer = 0f;
        buffered = Buffered.None;

        if (spriteAnimator != null)
        {
            spriteAnimator.PlaySegment(death.clip, death.startFrame, death.endFrame, death.duration, death.blendIn);
        }
        Raise(PlayerAction.Death);
    }

    private void Restart()
    {
        restarting = true;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // ------------------------------------------------------------ fixed update

    private void FixedUpdate()
    {
        // Ground check via a small box cast just below the collider.
        bool nowGrounded = CheckGrounded();
        if (nowGrounded && !wasGrounded)
        {
            landedFlag = true;
            landImpactSpeed = -lastVelocityY; // speed just before touching down
        }
        wasGrounded = nowGrounded;
        isGrounded = nowGrounded;
        if (isGrounded) { airJumpUsed = false; lastGroundedTime = Time.time; }

        switch (state)
        {
            case State.Dash:
                {
                    // GROUND CHECK every physics step: if the ground disappears (ledge, gap) the dash is cancelled,
                    // gravity comes back and the sideways speed is clamped - the player never slides through the air.
                    dashAirTime = isGrounded ? 0f : dashAirTime + Time.fixedDeltaTime;
                    if (dashAirTime > dashGroundGrace)
                    {
                        dashAirTime = 0f;
                        ExitAction();
                        rb.linearVelocity = new Vector2(Mathf.Clamp(rb.linearVelocity.x, -moveSpeed, moveSpeed), rb.linearVelocity.y);
                        break;
                    }

                    float velocityX = DashVelocity();
                    if (IsPressingAgainstWall(dashDirection))
                    {
                        velocityX = 0f; // stop at a wall instead of grinding against it
                    }
                    rb.linearVelocity = new Vector2(velocityX, 0f);
                    break;
                }

            case State.Teleport:
                rb.linearVelocity = Vector2.zero;
                break;

            case State.Damage:
                break; // let the knockback play out

            case State.Dead:
                rb.linearVelocity = new Vector2(Mathf.MoveTowards(rb.linearVelocity.x, 0f, deceleration * Time.fixedDeltaTime), rb.linearVelocity.y);
                break;

            default:
                {
                    // Ease towards the wanted speed instead of snapping to it. This is also what lets a dash or knockback hand over
                    // smoothly into running.
                    float target = moveInput * moveSpeed;
                    float velocityX = rb.linearVelocity.x;
                    float rate = Mathf.Abs(target) > 0.01f ? acceleration : deceleration;
                    velocityX = Mathf.MoveTowards(velocityX, target, rate * Time.fixedDeltaTime);

                    // No sliding in the air: with no direction held, any sideways drift (from a run, dash or knockback) stops at once.
                    if (!isGrounded && Mathf.Abs(moveInput) <= 0.01f)
                    {
                        velocityX = 0f;
                    }

                    // In the air, don't drive into a wall: the wall's friction would otherwise hold the player in place while the key is held.
                    if (!isGrounded && Mathf.Abs(moveInput) > 0.01f && IsPressingAgainstWall(Mathf.Sign(moveInput)))
                    {
                        velocityX = 0f;
                    }
                    rb.linearVelocity = new Vector2(velocityX, rb.linearVelocity.y);

                    if (jumpRequested && state == State.Normal)
                    {
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
                        Raise(PlayerAction.Jump);
                    }
                    if (airJumpRequested && state == State.Normal)
                    {
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, doubleJumpForce);
                        Raise(PlayerAction.Jump);
                        DoAirJumpEffect();
                    }
                    ApplyWallCling();   // hang + slow slide on the metal lattice walls
                    break;
                }
        }

        jumpRequested = false;
        airJumpRequested = false;
        lastVelocityY = rb.linearVelocity.y;
    }

    // ------------------------------------------------------- facing / animation

    // Puff of dust where the second jump is kicked off, then a thin smoke trail left behind as the player rises.
    private void DoAirJumpEffect()
    {
        var c = GetComponent<Collider2D>();
        Vector3 feet = c != null ? new Vector3(c.bounds.center.x, c.bounds.min.y, 0f) : transform.position;
        int order = 9;
        var sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite != null) order = sprite.sortingOrder - 1;
        AirJumpSmoke.Burst(feet, order);
        var smoke = GetComponent<AirJumpSmoke>();
        if (smoke == null) smoke = gameObject.AddComponent<AirJumpSmoke>();
        smoke.Begin(0.4f);
    }

    private void UpdateFacing()
    {
        if (state != State.Normal)
        {
            return; // never flip mid-swing, mid-dash, etc.
        }

        if (moveInput > 0.01f && !facingRight)
        {
            SetFacing(true);
        }
        else if (moveInput < -0.01f && facingRight)
        {
            SetFacing(false);
        }
    }

    private void SetFacing(bool right)
    {
        facingRight = right;
        spriteRenderer.flipX = !right; // the art faces right
    }

    private void StartLanding()
    {
        // The landing uses the last four frames of a full 16-frame jump clip; a character with only a jump pose just skips it.
        if (spriteAnimator != null && spriteAnimator.FrameCount("jump") < 16)
        {
            return;
        }

        landTimer = landDuration;
        if (spriteAnimator != null)
        {
            // Last four frames of the jump clip: the knight absorbs the landing.
            spriteAnimator.PlaySegment("jump", 12, 15, landDuration, airBlend);
        }
    }

    // Normal state only: the action states start their own clip when they begin.
    private void UpdateAnimation(float dt)
    {
        if (spriteAnimator == null || state != State.Normal)
        {
            return;
        }

        if (wallClinging)
        {
            // Hanging on the wall: the wall-slide animation loops while sliding down (the old falling pose if the clip isn't built yet).
            landTimer = 0f;
            if (spriteAnimator.FrameCount("wall_slide") > 0)
            {
                spriteAnimator.PlayLoop("wall_slide", 1f, airBlend);
            }
            else
            {
                spriteAnimator.HoldFrame("jump", 10, airBlend);
            }
            return;
        }

        if (!isGrounded)
        {
            // The pose follows the real jump: rising frames, apex, then falling frames.
            landTimer = 0f;
            spriteAnimator.HoldFrame("jump", AirFrame(rb.linearVelocity.y), airBlend);
            return;
        }

        if (landTimer > 0f)
        {
            landTimer -= dt;
            bool moving = Mathf.Abs(moveInput) > 0.1f && landTimer < landDuration - landCancelAfter;
            if (landTimer > 0f && !moving)
            {
                return; // let the landing finish
            }
            landTimer = 0f;
        }

        if (Mathf.Abs(moveInput) > 0.01f)
        {
            spriteAnimator.PlayLoop("walk", Mathf.Max(0.6f, Mathf.Abs(moveInput)), locomotionBlend);
        }
        else
        {
            spriteAnimator.PlayLoop("idle", 1f, locomotionBlend);
        }
    }

    // Frames of the jump clip: 3-7 rising, 8 apex, 9-11 falling (cape streaming up).
    private int AirFrame(float verticalSpeed)
    {
        if (verticalSpeed > 1.5f)
        {
            float progress = 1f - Mathf.Clamp01(verticalSpeed / Mathf.Max(0.1f, jumpForce));
            return 3 + Mathf.RoundToInt(progress * 4f);
        }

        if (verticalSpeed > -1.5f)
        {
            return 8;
        }

        float fall = Mathf.Clamp01((-verticalSpeed - 1.5f) / 10f);
        return 9 + Mathf.RoundToInt(fall * 2f);
    }

    // ------------------------------------------------------------------ sounds

    // Plays the next sword clip. Chained attacks alternate between clips; after a pause the sequence restarts.
    private void PlaySwordSwingSound()
    {
        if (swordSource == null || swordSwingSounds == null || swordSwingSounds.Length == 0)
        {
            return;
        }

        if (clock - lastSwordSoundTime > swordComboWindow)
        {
            nextSwordSoundIndex = 0;
        }

        int index = nextSwordSoundIndex % swordSwingSounds.Length;
        nextSwordSoundIndex = (index + 1) % swordSwingSounds.Length;
        lastSwordSoundTime = clock;

        AudioClip clip = swordSwingSounds[index];
        if (clip == null)
        {
            return;
        }

        swordSource.Stop();
        swordSource.clip = clip;
        swordSource.volume = swordSwingVolume;
        swordSource.time = (swordStartOffsets != null && index < swordStartOffsets.Length)
            ? Mathf.Min(swordStartOffsets[index], clip.length * 0.9f)
            : 0f;
        swordSource.Play();
    }

    // Destroys any GameObject tagged "Decoration" within the swing's reach in front of the player.
    // Plays at most one sound per swing, however many decorations are hit.
    private void PerformAttackHit(float reach)
    {
        Vector2 direction = facingRight ? Vector2.right : Vector2.left;
        Vector2 origin = (Vector2)transform.position + Vector2.up * attackHeight + direction * (reach * 0.5f);
        bool plantDestroyed = false;
        bool treeDestroyed = false;
        bool hitBoss = false;
        bool hitDecoration = false;

        // Damage Boss / Enemies in reach
        Collider2D[] enemyHits = Physics2D.OverlapCircleAll(origin, reach);
        foreach (Collider2D hit in enemyHits)
        {
            if (hit == null || hit.gameObject == gameObject) continue;
            BossController boss = hit.GetComponentInParent<BossController>();
            if (boss != null)
            {
                int dmg = HitDamage();
                boss.TakeDamage(dmg, direction.x);
                hitBoss = true;
                AddPower(state == State.Overhead ? powerPerOverheadHit : powerPerHit);
            }

            RadamesBoss radames = hit.GetComponentInParent<RadamesBoss>();
            if (radames != null && !radames.IsDead)
            {
                radames.TakeDamage(HitDamage(), direction.x);
                hitBoss = true;
                AddPower(state == State.Overhead ? powerPerOverheadHit : powerPerHit);
            }

            EviternoProjectile evOrb = hit.GetComponentInParent<EviternoProjectile>();
            if (evOrb != null && evOrb.hittable)
            {
                evOrb.Deflect();
                hitBoss = true;
            }

            EviternoBoss eviterno = hit.GetComponentInParent<EviternoBoss>();
            if (eviterno != null && !eviterno.IsDead)
            {
                eviterno.TakeDamage(EviternoHit(eviterno), direction.x);
                hitBoss = true;
                AddPower(state == State.Overhead ? powerPerOverheadHit : powerPerHit);
            }

            FlagellantEnemy flagellant = hit.GetComponentInParent<FlagellantEnemy>();
            if (flagellant != null && !flagellant.IsDead)
            {
                flagellant.TakeDamage(HitDamage(), direction.x);
                hitBoss = true;
                AddPower(state == State.Overhead ? powerPerOverheadHit : powerPerHit);
            }
        }

        GameObject[] decorations = GameObject.FindGameObjectsWithTag("Decoration");
        foreach (GameObject deco in decorations)
        {
            if (deco == null)
            {
                continue;
            }

            if (Vector2.Distance(origin, deco.transform.position) <= reach)
            {
                if (MatchesAnyKeyword(deco.name, plantNameKeywords))
                {
                    plantDestroyed = true;
                }
                else if (MatchesAnyKeyword(deco.name, treeNameKeywords))
                {
                    treeDestroyed = true;
                }

                Destroy(deco);
                hitDecoration = true;
            }
        }

        PlayImpactEffects(origin, direction, reach, hitBoss, hitDecoration);

        if (hitBoss)
        {
            Raise(PlayerAction.HitBoss, state == State.Overhead ? 2f : 1f);
        }
        else if (hitDecoration)
        {
            Raise(PlayerAction.HitDecoration);
        }

        // One sound per swing. Plants take priority if a bush and a tree are hit together.
        if (plantDestroyed)
        {
            PlayRandomOneShot(plantDestroySounds);
        }
        else if (treeDestroyed)
        {
            PlayRandomOneShot(treeDestroySounds);
        }
    }

    // Heavy-weapon impact feel. Every swing shakes the screen a little and throws sparks / dust where the flame lands;
    // connecting with the boss adds a hit-stop, a bigger shake and a second burst of sparks. The overhead hits harder.
    private void PlayImpactEffects(Vector2 origin, Vector2 direction, float reach, bool hitBoss, bool hitDecoration)
    {
        if (!impactEffects || (state == State.Slash && attackClip != airSlash && !slashEffects))
        {
            return;
        }

        float boost = (state == State.Overhead) ? overheadImpactBoost : 1f;
        // On the ground the censer crashes into the floor just in front of the feet; in the air it meets the target at chest height.
        Vector2 contact = isGrounded
            ? (Vector2)transform.position + Vector2.up * 0.3f + direction * (reach * 0.65f)
            : (Vector2)transform.position + Vector2.up * attackHeight + direction * (reach * 0.85f);

        CameraFollow.Shake(swingShake * boost, swingShakeTime);
        HeavyAttackFx.Embers(contact, direction, boost);

        if (isGrounded)
        {
            HeavyAttackFx.Dust((Vector2)transform.position + direction * (reach * 0.5f) + Vector2.up * 0.05f, direction, boost);
        }

        if (hitBoss)
        {
            CameraFollow.Shake(hitShake * boost, hitShakeTime);
            HeavyAttackFx.Embers(contact, -direction, 1.3f * boost);   // sparks fly back off the boss
            HeavyAttackFx.HitStop(hitStopTime * boost);
        }
        else if (hitDecoration)
        {
            HeavyAttackFx.Embers(contact, direction, 0.6f);
        }
    }

    private int EviternoHit(EviternoBoss e)
    {
        if (eviternoDamageFraction <= 0f) return HitDamage();
        return Mathf.Max(1, Mathf.RoundToInt(e.maxHealth * eviternoDamageFraction));
    }

    private int HitDamage()
    {
        if (oneShotMode) return oneShotDamage;
        return state == State.Overhead ? overheadDamage : slashDamage;
    }

    public void AddPower(float amount)
    {
        power = Mathf.Clamp(power + amount, 0f, maxPower);
    }

    // Spends one heal's worth of power to restore health. Only on solid ground, only when hurt, never when dead.
    public bool TryHeal()
    {
        // At full health the heal can still be used (animation and effect play), but it needs no charge and costs nothing.
        bool atFullHealth = health >= maxHealth;
        if (state != State.Normal || !isGrounded || clock < healReadyTime || (!atFullHealth && power + 0.001f < healCost))
        {
            return false;
        }

        healFree = atFullHealth;
        healReadyTime = clock + healCooldown;

        // No heal clip built yet: heal at once, as before.
        if (spriteAnimator == null || spriteAnimator.FrameCount(healAnim.clip) == 0)
        {
            ApplyHeal();
            return true;
        }

        state = State.Heal;
        actionElapsed = 0f;
        healApplied = false;
        buffered = Buffered.None;
        jumpRequested = false;
        landTimer = 0f;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        spriteAnimator.HideEffects = false;
        spriteAnimator.PlaySegment(healAnim.clip, healAnim.startFrame, healAnim.endFrame, healAnim.Duration, healAnim.blendIn);
        StartHealCharge();
        return true;
    }

    // The moment of the crush: the health arrives, the power is spent and the red effect bursts out.
    private void ApplyHeal()
    {
        if (!healFree) power = Mathf.Max(0f, power - healCost);   // a heal used at full health costs nothing
        health = Mathf.Min(maxHealth, health + healAmount);
        healReadyTime = clock + healCooldown;

        Vector2 chest = (Vector2)transform.position + Vector2.up * 0.9f;
        HeavyAttackFx.HealBurst(chest);
        CameraFollow.Shake(healShake, healShakeTime);
        HeavyAttackFx.HitStop(healHitStop);
        StopHealCharge(true);
        PlayRandomOneShot(healSounds, healSoundVolume);
    }

    private void StartHealCharge()
    {
        if (healChargeSounds == null || healChargeSounds.Length == 0) return;
        AudioClip clip = healChargeSounds[Random.Range(0, healChargeSounds.Length)];
        if (clip == null) return;
        if (healSource == null)
        {
            healSource = gameObject.AddComponent<AudioSource>();
            ConfigureSfxSource(healSource);
        }
        healFadeStart = -1f;
        healSource.clip = clip;
        healSource.volume = healChargeVolume;
        healSource.pitch = 1f;
        healSource.loop = false;
        healSource.Play();
    }

    // fade = true: a short fade when the crush lands; false: cut at once (hit or killed mid-heal).
    private void StopHealCharge(bool fade = false)
    {
        if (healSource == null || !healSource.isPlaying) return;
        if (fade && healChargeFade > 0f) healFadeStart = Time.unscaledTime;
        else { healSource.Stop(); healFadeStart = -1f; }
    }

    private void LateUpdate()
    {
        if (healSource == null || healFadeStart < 0f) return;
        float t = (Time.unscaledTime - healFadeStart) / Mathf.Max(0.01f, healChargeFade);
        if (t >= 1f) { healSource.Stop(); healFadeStart = -1f; return; }
        healSource.volume = healChargeVolume * (1f - t);
    }

    private static bool MatchesAnyKeyword(string objectName, string[] keywords)
    {
        if (keywords == null)
        {
            return false;
        }

        foreach (string keyword in keywords)
        {
            if (!string.IsNullOrEmpty(keyword) &&
                objectName.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    // Plays on the Player's own AudioSource (not on the decoration, which is being destroyed).
    private void PlayRandomOneShot(AudioClip[] clips, float volume = -1f)
    {
        if (audioSource == null || clips == null || clips.Length == 0)
        {
            return;
        }

        // Pick one random clip, skipping any empty slots.
        int validCount = 0;
        foreach (AudioClip clip in clips)
        {
            if (clip != null)
            {
                validCount++;
            }
        }
        if (validCount == 0)
        {
            return;
        }

        int pick = UnityEngine.Random.Range(0, validCount);
        foreach (AudioClip clip in clips)
        {
            if (clip == null)
            {
                continue;
            }
            if (pick == 0)
            {
                audioSource.PlayOneShot(clip, volume >= 0f ? volume : foliageDestroyVolume);
                return;
            }
            pick--;
        }
    }

    // ----------------------------------------------------------------- physics

    // True if a solid, non-one-way collider is right beside the player in the given direction (-1 = left, 1 = right).
    private bool IsPressingAgainstWall(float direction)
    {
        return TryGetWallDistance(direction, wallCheckDistance, out _);
    }

    // Distance to the nearest solid wall within maxDistance in the given direction. Floors, ceilings and one-way platforms don't count.
    private bool TryGetWallDistance(float direction, float maxDistance, out float distance)
    {
        distance = maxDistance;
        bool found = false;

        int count = boxCollider.Cast(new Vector2(direction, 0f), wallFilter, wallHits, maxDistance);
        for (int i = 0; i < count; i++)
        {
            if (Mathf.Abs(wallHits[i].normal.x) < 0.5f)
            {
                continue; // floor or ceiling contact, not a wall
            }

            Collider2D other = wallHits[i].collider;
            if (other != null && other.usedByEffector)
            {
                PlatformEffector2D effector = other.GetComponent<PlatformEffector2D>();
                if (effector != null && effector.useOneWay)
                {
                    continue; // one-way platforms don't block sideways movement
                }
            }

            if (!found || wallHits[i].distance < distance)
            {
                distance = wallHits[i].distance;
            }
            found = true;
        }

        return found;
    }

    private bool CheckGrounded()
    {
        Bounds bounds = boxCollider.bounds;
        Vector2 origin = new Vector2(bounds.center.x, bounds.min.y);
        Vector2 size = new Vector2(bounds.size.x * 0.9f, 0.05f);

        RaycastHit2D hit = Physics2D.BoxCast(
            origin,
            size,
            0f,
            Vector2.down,
            groundCheckDistance,
            groundLayer);

        return hit.collider != null;
    }

    private void OnDrawGizmosSelected()
    {
        // Visualize the attack reaches in the editor for tuning (red = slash, orange = overhead).
        Vector2 direction = facingRight ? Vector2.right : Vector2.left;
        Vector2 basePoint = (Vector2)transform.position + Vector2.up * attackHeight;
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(basePoint + direction * (attackRange * 0.5f), attackRange);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(basePoint + direction * (overheadRange * 0.5f), overheadRange);
    }
}
