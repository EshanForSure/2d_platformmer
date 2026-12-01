using UnityEngine;

// Ignite mode (Q) and the parry (F / left trigger), kept in their own file so the main controller stays readable.
//
// Q toggles ignite mode. Switching it ON plays the censer's own ignition animation (ground or air version, baked by
// Tools > Penitent > Attach Ignition Animations); at its key frame the flames burst out (see IgniteFx). While it is on:
//   - the power (fervor) bar drains smoothly, and ignite switches itself off when the power runs out
//   - the censer keeps its teal glow, and the censer burns with constant flame, and every attack (left or right click) is the flaming overhead power swing
// Switching it OFF plays the quench effect. Left / right click keep doing the slash and the overhead power swing.
//
// The parry plays the censer's ignition-strike swing round the body. A hit that lands during the first part of the swing
// is turned aside: no damage, sparks, a little power gained, and a short breather of invulnerability.
public partial class PlayerController
{
    [Header("Ignite Mode (Q)")]
    [Tooltip("Power (fervor) lost per second while ignite is on. 6 = about 6 seconds from the starting power.")]
    [SerializeField] private float igniteDrainPerSecond = 6f;
    [Tooltip("The least power needed to switch ignite on.")]
    [SerializeField] private float igniteMinPower = 5f;
    [Tooltip("Ignition animation on the ground. Key Frame = the instant the flames burst out.")]
    [SerializeField] private ActionClip igniteAnim = new ActionClip("ignite", 0, 31, 0.9f, 12, 24, 0.06f);
    [Tooltip("Ignition animation in the air.")]
    [SerializeField] private ActionClip igniteAirAnim = new ActionClip("ignite_air", 0, 15, 0.5f, 6, 11, 0.05f);

    [Header("Parry (F / left trigger)")]
    [Tooltip("The swing animation. Type any clip name from the Sprite Animator to try another one. Its Key Frame is not used; the window below decides what is parried.")]
    [SerializeField] private ActionClip parry = new ActionClip("ignition_strike", 0, 20, 0.62f, 8, 15, 0.04f);
    [Tooltip("How much slower the parry swing plays than the Duration above: 1 = as configured, 1.45 = about 45% slower. The swing, the frame you can cancel from and the recovery all stretch together. The parry window below is in seconds and is NOT changed by this.")]
    [SerializeField, Range(1f, 3f)] private float parrySlowdown = 1.45f;
    [Tooltip("Seconds from the start of the swing during which a hit is parried. After that the swing is only recovery.")]
    [SerializeField] private float parryWindow = 0.3f;
    [SerializeField] private float parryCooldown = 0.5f;
    [Tooltip("Power gained for a successful parry.")]
    [SerializeField] private float parryPowerGain = 12f;
    [Tooltip("Seconds you can't be hurt after a parry, so a flurry of hits is turned aside as one.")]
    [SerializeField] private float parryInvulnerable = 0.35f;
    [SerializeField] private float parryHitStop = 0.08f;
    [SerializeField] private float parryShake = 0.12f;
    [SerializeField] private float parryShakeTime = 0.18f;

    private bool ignited;
    private bool igniteBurstDone;
    private ActionClip igniteClipInUse;
    private float parryReadyTime;

    public bool IsIgnited => ignited;
    /// <summary>True when ignite was last switched off without the quench (the power ran out, or Q was pressed with none left).</summary>
    public bool ExtinguishSilent { get; private set; }
    public bool IsParrying => state == State.Parry;
    /// <summary>True while a swing, the parry or the ignition animation is playing (the game's own sprites draw the fire then).</summary>
    public bool IsSwinging => state == State.Slash || state == State.Overhead || state == State.Parry || state == State.Ignite;
    /// <summary>Seconds of ignite left at the current power.</summary>
    public float IgniteSecondsLeft => ignited ? power / Mathf.Max(0.01f, igniteDrainPerSecond) : 0f;

    /// <summary>Fired when ignite is switched on (true) or off (false).</summary>
    public event System.Action<bool> IgniteChanged;
    /// <summary>Fired at the key frame of the ignition animation: the moment the flames burst out.</summary>
    public event System.Action IgniteBurst;
    /// <summary>Fired when the parry swing starts.</summary>
    public event System.Action ParryStarted;
    /// <summary>Fired when a blow is parried, with the point where it was turned aside.</summary>
    public event System.Action<Vector2> ParrySucceeded;

    // --------------------------------------------------------------- ignite

    private void UpdateIgnite(float dt)
    {
        if (state == State.Dead)
        {
            SetIgnited(false);
            return;
        }

        if (pIgnite)
        {
            ToggleIgnite();
        }

        if (ignited)
        {
            // Continuous drain, so the bar on the HUD glides down. Runs out -> ignite goes out by itself.
            power = Mathf.Max(0f, power - igniteDrainPerSecond * dt);
            if (power <= 0.0001f)
            {
                power = 0f;   // out of fuel: no quench, the fire keeps burning until Q is pressed
            }
        }
    }

    /// <summary>Q: switches ignite mode on or off. Returns whether it is on afterwards.</summary>
    public bool ToggleIgnite()
    {
        if (state == State.Dead)
        {
            return false;
        }

        if (ignited)
        {
            SetIgnited(false, power <= 0.0001f);   // Q puts it out at any moment; the quench only plays if there is power left
        }
        else if (power >= igniteMinPower && (state == State.Normal || state == State.Ignite))
        {
            StartIgnite();
        }

        return ignited;
    }

    // Lighting the censer: plays the ignition animation; the burst of flames comes at its key frame.
    private void StartIgnite()
    {
        ActionClip clip = isGrounded ? igniteAnim : igniteAirAnim;
        bool hasClip = spriteAnimator != null && spriteAnimator.FrameCount(clip.clip) > 0;

        SetIgnited(true);

        if (!hasClip)
        {
            // No ignition animation baked yet: burst at once, no pose change.
            igniteBurstDone = true;
            IgniteBurst?.Invoke();
            return;
        }

        igniteClipInUse = clip;
        igniteBurstDone = false;
        state = State.Ignite;
        actionElapsed = 0f;
        jumpRequested = false;
        landTimer = 0f;
        buffered = Buffered.None;
        if (isGrounded)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }

        spriteAnimator.HideEffects = false;
        spriteAnimator.HideFire = false;   // flames show while igniting
        spriteAnimator.PlaySegment(clip.clip, clip.startFrame, clip.endFrame, clip.Duration, clip.blendIn);
    }

    private void UpdateIgniteAction(float dt, float move)
    {
        ActionClip clip = igniteClipInUse != null ? igniteClipInUse : igniteAnim;
        actionElapsed += dt;
        moveInput = Mathf.Clamp(move, -1f, 1f) * (isGrounded ? 0f : airAttackMoveMultiplier);

        if (!igniteBurstDone && actionElapsed >= clip.TimeOfFrame(clip.keyFrame))
        {
            igniteBurstDone = true;
            IgniteBurst?.Invoke();
        }

        ProcessAction(move, clip);
    }

    private void SetIgnited(bool on, bool silent = false)
    {
        if (ignited == on)
        {
            return;
        }

        ignited = on;
        ExtinguishSilent = !on && silent;
        if (spriteAnimator != null && !on && state != State.Slash && state != State.Overhead)
        {
            spriteAnimator.HideFire = false;
        }

        IgniteChanged?.Invoke(on);
        if (on || !silent) Raise(on ? PlayerAction.Ignite : PlayerAction.Extinguish);
    }

    // ---------------------------------------------------------------- parry

    // The swing clip; falls back to the overhead clip if the configured one doesn't exist for this character.
    private ActionClip ParryClip()
    {
        if (spriteAnimator != null && spriteAnimator.FrameCount(parry.clip) == 0)
        {
            return overhead;
        }

        parry.lengthScale = Mathf.Max(0.1f, parrySlowdown);   // the parry ignores Attack Speed; Parry Slowdown stretches it instead
        return parry;
    }

    private void StartParry(float move)
    {
        ActionClip clip = ParryClip();

        // Holding a direction as you parry turns you that way, like an attack does.
        if (Mathf.Abs(move) > 0.1f)
        {
            SetFacing(move > 0f);
        }

        state = State.Parry;
        actionElapsed = 0f;
        parryReadyTime = clock + parryCooldown;
        jumpRequested = false;
        landTimer = 0f;
        // Rooted on the ground, like the other swings.
        if (isGrounded)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }

        if (spriteAnimator != null)
        {
            spriteAnimator.HideEffects = false;
            spriteAnimator.HideFire = true;   // the parry is the teal swing, never the orange flame
            spriteAnimator.PlaySegment(clip.clip, clip.startFrame, clip.endFrame, clip.Duration, clip.blendIn);
        }

        PlaySwordSwingSound();
        ParryStarted?.Invoke();
        Raise(PlayerAction.Parry);
    }

    private void UpdateParry(float dt, float move)
    {
        actionElapsed += dt;
        moveInput = Mathf.Clamp(move, -1f, 1f) * (isGrounded ? 0f : airAttackMoveMultiplier);
        ProcessAction(move, ParryClip());
    }

    // Called by TakeDamage before any damage is taken. True = the blow was parried (or swallowed) and does nothing.
    private bool TryParryHit(int amount, float knockbackDirection)
    {
        if (state != State.Parry || actionElapsed > parryWindow)
        {
            // Not parrying. In the intro and the tutorial nothing can hurt the Penitent, so the blow is swallowed here.
            // It is done AFTER the parry check on purpose: a real parry above still counts (the tutorial's parry lesson needs it).
            return IsUnhurtable;
        }

        invulnerableUntil = Mathf.Max(invulnerableUntil, clock + parryInvulnerable);
        AddPower(parryPowerGain);

        // knockbackDirection is where the blow would push us, so the attacker is on the other side.
        float side = Mathf.Abs(knockbackDirection) > 0.01f ? -Mathf.Sign(knockbackDirection) : FacingDirection;
        Vector2 spot = (Vector2)transform.position + Vector2.up * attackHeight + Vector2.right * (side * 0.7f);

        CameraFollow.Shake(parryShake, parryShakeTime);
        HeavyAttackFx.HitStop(parryHitStop);
        ParrySucceeded?.Invoke(spot);
        Raise(PlayerAction.ParryHit, amount);
        return true;
    }
}
