using System;
using UnityEngine;

namespace PenitentCharacter
{
    public enum WeaponType
    {
        MeaCulpa, // Classic Sword
        Veredicto // Heavy War Censer
    }

    public enum PenitentState
    {
        Idle,
        Run,
        Jump,
        Fall,
        Dodge,
        Attack1,
        Attack2,
        Attack3,
        HeavyAttack,
        HeavyJumpAttack,
        HeavyIgnition,
        Parry,
        ParrySuccess
    }

    [RequireComponent(typeof(PenitentMotor))]
    public class PenitentStateMachine : MonoBehaviour
    {
        private PenitentMotor motor;
        private PenitentAnimationPlayer animPlayer;
        private PenitentPowerBar powerBar;
        private PenitentFireOverlay fireOverlay;

        public PenitentState CurrentState { get; private set; } = PenitentState.Idle;
        public WeaponType CurrentWeapon { get; private set; } = WeaponType.Veredicto;

        [Header("Hitbox References")]
        public PenitentHitbox meleeHitbox;
        public PenitentHitbox heavyHitbox;

        [Header("Combat Settings")]
        public float comboWindow = 0.55f;
        public float parryDuration = 0.40f;

        // Events for Audio, VFX & Telemetry
        public event Action<PenitentState, WeaponType> OnAttackStarted;
        public event Action<bool> OnParryStarted;
        public event Action<WeaponType> OnWeaponSwitched;
        public event Action<PenitentHitbox, Collider2D> OnHitLanded;

        private float stateTimer = 0f;
        private bool attackQueued = false;
        private bool isAttacking = false;
        private bool isParrying = false;
        private bool isIgniting = false;

        private void Awake()
        {
            motor = GetComponent<PenitentMotor>();
            animPlayer = GetComponentInChildren<PenitentAnimationPlayer>();
            powerBar = GetComponent<PenitentPowerBar>();
            if (powerBar == null) powerBar = gameObject.AddComponent<PenitentPowerBar>();
            fireOverlay = GetComponentInChildren<PenitentFireOverlay>();

            SetupHitboxes();

            if (animPlayer != null)
            {
                animPlayer.OnAnimationCompleted += OnAnimationCompleted;
                animPlayer.OnFrameChanged += OnAnimationFrameChanged;
            }
        }

        private void SetupHitboxes()
        {
            if (meleeHitbox == null)
            {
                var meleeObj = transform.Find("MeleeHitbox");
                if (meleeObj != null) meleeHitbox = meleeObj.GetComponent<PenitentHitbox>();
            }

            if (heavyHitbox == null)
            {
                var heavyObj = transform.Find("HeavyHitbox");
                if (heavyObj != null) heavyHitbox = heavyObj.GetComponent<PenitentHitbox>();
            }

            if (heavyHitbox == null)
            {
                var hObj = new GameObject("HeavyHitbox");
                hObj.transform.SetParent(transform);
                hObj.transform.localPosition = Vector3.zero;
                var col = hObj.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(2.5f, 2.3f);
                col.offset = new Vector2(1.25f, 1.15f);
                heavyHitbox = hObj.AddComponent<PenitentHitbox>();
                heavyHitbox.damage = 50;
                heavyHitbox.knockback = 9.0f;
            }

            if (meleeHitbox == null)
            {
                var mObj = new GameObject("MeleeHitbox");
                mObj.transform.SetParent(transform);
                mObj.transform.localPosition = Vector3.zero;
                var col = mObj.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.8f, 1.6f);
                col.offset = new Vector2(0.9f, 1.0f);
                meleeHitbox = mObj.AddComponent<PenitentHitbox>();
                meleeHitbox.damage = 25;
                meleeHitbox.knockback = 4f;
            }

            if (heavyHitbox != null)
            {
                heavyHitbox.HitTarget -= ForwardHitTarget;
                heavyHitbox.HitTarget += ForwardHitTarget;
            }
            if (meleeHitbox != null)
            {
                meleeHitbox.HitTarget -= ForwardHitTarget;
                meleeHitbox.HitTarget += ForwardHitTarget;
            }
        }

        private void ForwardHitTarget(PenitentHitbox hb, Collider2D other)
        {
            OnHitLanded?.Invoke(hb, other);
            if (powerBar != null)
            {
                powerBar.AddPower(powerBar.attackRechargeAmount);
            }
        }

        private void OnDestroy()
        {
            if (animPlayer != null)
            {
                animPlayer.OnAnimationCompleted -= OnAnimationCompleted;
                animPlayer.OnFrameChanged -= OnAnimationFrameChanged;
            }
            if (heavyHitbox != null) heavyHitbox.HitTarget -= ForwardHitTarget;
            if (meleeHitbox != null) meleeHitbox.HitTarget -= ForwardHitTarget;
        }

        public void TriggerIgnition()
        {
            if (isAttacking || isParrying || isIgniting || motor.IsDashing) return;

            // Ignition is specific to the heavy weapon Veredicto
            if (CurrentWeapon != WeaponType.Veredicto)
            {
                CurrentWeapon = WeaponType.Veredicto;
                OnWeaponSwitched?.Invoke(CurrentWeapon);
            }

            if (powerBar.isIgnited)
            {
                // Extinguish immediately
                powerBar.SetIgnited(false);
                if (fireOverlay != null) fireOverlay.StopOverlay();
                Debug.Log("[Penitent] Veredicto extinguished.");
            }
            else
            {
                if (powerBar.CanIgnite())
                {
                    isIgniting = true;
                    stateTimer = 0f;
                    SetState(PenitentState.HeavyIgnition);
                    UpdateHitboxFacing();

                    string animName = motor.IsGrounded ? "Heavy_Ignition" : "Heavy_AirIgnition";
                    animPlayer.PlayAnimation(animName, true);
                    Debug.Log("[Penitent] Igniting Veredicto with fire!");
                }
                else
                {
                    Debug.Log("[Penitent] Insufficient Fervour/Power to ignite!");
                }
            }
        }

        public void SwitchWeapon()
        {
            if (isAttacking || isParrying || isIgniting || motor.IsDashing) return;

            CurrentWeapon = (CurrentWeapon == WeaponType.MeaCulpa) ? WeaponType.Veredicto : WeaponType.MeaCulpa;
            if (CurrentWeapon == WeaponType.MeaCulpa && powerBar != null)
            {
                powerBar.SetIgnited(false);
                if (fireOverlay != null) fireOverlay.StopOverlay();
            }
            OnWeaponSwitched?.Invoke(CurrentWeapon);
            Debug.Log($"[Penitent] Switched active weapon to: {CurrentWeapon}");
        }

        public void UpdateStateMachine(float moveInput, bool jumpPressed, bool jumpReleased, bool dodgePressed, bool attackPressed, bool parryPressed, float dt)
        {
            stateTimer += dt;

            // Handle Igniting State lock
            if (isIgniting)
            {
                animPlayer.SetFacing(motor.IsFacingRight);
                if (fireOverlay != null) fireOverlay.SetFacing(motor.IsFacingRight);
                if (motor.IsGrounded)
                {
                    motor.StopHorizontalMovement();
                }
                return;
            }

            // Handle Parry request (Mea Culpa only)
            if (parryPressed && CurrentWeapon == WeaponType.MeaCulpa && motor.IsGrounded && !isAttacking && !isParrying && !motor.IsDashing)
            {
                TriggerParry();
                return;
            }

            // Handle Attack request
            if (attackPressed && !isParrying && !motor.IsDashing)
            {
                if (isAttacking)
                {
                    attackQueued = true;
                }
                else
                {
                    TriggerAttack();
                    return;
                }
            }

            // Dashing / Dodging (STRICTLY Grounded)
            if (motor.IsDashing)
            {
                SetState(PenitentState.Dodge);
                animPlayer.PlayAnimation("Dodge");
                animPlayer.SetFacing(motor.IsFacingRight);
                if (fireOverlay != null) fireOverlay.SetFacing(motor.IsFacingRight);
                return;
            }

            // Attacking State handling
            if (isAttacking)
            {
                animPlayer.SetFacing(motor.IsFacingRight);
                if (fireOverlay != null) fireOverlay.SetFacing(motor.IsFacingRight);
                if (motor.IsGrounded)
                {
                    motor.StopHorizontalMovement();
                }
                return;
            }

            // Parrying State handling
            if (isParrying)
            {
                animPlayer.SetFacing(motor.IsFacingRight);
                if (fireOverlay != null) fireOverlay.SetFacing(motor.IsFacingRight);
                motor.StopHorizontalMovement();
                if (stateTimer >= parryDuration)
                {
                    isParrying = false;
                }
                return;
            }

            // Standard Locomotion (Idle, Run, Jump, Fall)
            motor.StepMovement(moveInput, jumpPressed, jumpReleased, dodgePressed, dt);
            animPlayer.SetFacing(motor.IsFacingRight);
            if (fireOverlay != null) fireOverlay.SetFacing(motor.IsFacingRight);

            UpdateHitboxFacing();

            if (!motor.IsGrounded)
            {
                var rb = GetComponent<Rigidbody2D>();
                if (rb.linearVelocity.y > 0.1f)
                {
                    SetState(PenitentState.Jump);
                    if (CurrentWeapon == WeaponType.Veredicto)
                        animPlayer.PlayAnimation(Mathf.Abs(moveInput) > 0.1f ? "Heavy_JumpHorizontal" : "Heavy_Jump");
                    else
                        animPlayer.PlayAnimation(Mathf.Abs(moveInput) > 0.1f ? "JumpHorizontal" : "Jump");
                }
                else
                {
                    SetState(PenitentState.Fall);
                    if (CurrentWeapon == WeaponType.Veredicto)
                        animPlayer.PlayAnimation(Mathf.Abs(moveInput) > 0.1f ? "Heavy_JumpHorizontal" : "Heavy_Jump");
                    else
                        animPlayer.PlayAnimation(Mathf.Abs(moveInput) > 0.1f ? "JumpHorizontal" : "Jump");
                }
            }
            else
            {
                if (Mathf.Abs(moveInput) > 0.1f)
                {
                    SetState(PenitentState.Run);
                    animPlayer.PlayAnimation(CurrentWeapon == WeaponType.Veredicto ? "Heavy_Run" : "Run");
                }
                else
                {
                    SetState(PenitentState.Idle);
                    animPlayer.PlayAnimation(CurrentWeapon == WeaponType.Veredicto ? "Heavy_Idle" : "Idle");
                }
            }
        }

        private void UpdateHitboxFacing()
        {
            float dir = motor.IsFacingRight ? 1f : -1f;
            if (heavyHitbox != null)
            {
                heavyHitbox.transform.localScale = new Vector3(dir, 1f, 1f);
            }
            if (meleeHitbox != null)
            {
                meleeHitbox.transform.localScale = new Vector3(dir, 1f, 1f);
            }
        }

        private void TriggerAttack()
        {
            isAttacking = true;
            attackQueued = false;
            stateTimer = 0f;
            UpdateHitboxFacing();

            if (CurrentWeapon == WeaponType.Veredicto)
            {
                if (!motor.IsGrounded)
                {
                    SetState(PenitentState.HeavyJumpAttack);
                    animPlayer.PlayAnimation("Heavy_JumpAttack", true);
                }
                else
                {
                    SetState(PenitentState.HeavyAttack);
                    animPlayer.PlayAnimation("Heavy_Attack", true);
                }
            }
            else
            {
                if (CurrentState == PenitentState.Attack1)
                {
                    SetState(PenitentState.Attack2);
                    animPlayer.PlayAnimation("Attack2", true);
                }
                else if (CurrentState == PenitentState.Attack2)
                {
                    SetState(PenitentState.Attack3);
                    animPlayer.PlayAnimation("Attack3", true);
                }
                else
                {
                    SetState(PenitentState.Attack1);
                    animPlayer.PlayAnimation("Attack1", true);
                }
            }

            OnAttackStarted?.Invoke(CurrentState, CurrentWeapon);
        }

        private void TriggerParry()
        {
            isParrying = true;
            stateTimer = 0f;
            SetState(PenitentState.Parry);
            animPlayer.PlayAnimation("Parry", true);
            OnParryStarted?.Invoke(false);
        }

        public void TriggerParrySuccess()
        {
            isParrying = true;
            stateTimer = 0f;
            SetState(PenitentState.ParrySuccess);
            animPlayer.PlayAnimation("ParrySuccess", true);
            OnParryStarted?.Invoke(true);
        }

        private void OnAnimationFrameChanged(string animName, int frameIndex)
        {
            // During ignition strike animation: ignite fire around frame 12 (spark strike)
            if (animName == "Heavy_Ignition" || animName == "Heavy_AirIgnition")
            {
                if (frameIndex >= 10 && !powerBar.isIgnited)
                {
                    powerBar.SetIgnited(true);
                }
                return;
            }

            bool fiery = powerBar != null && powerBar.isIgnited;
            int heavyDmg = fiery ? 75 : 50; // Boosted fire damage
            float heavyKb = fiery ? 11.5f : 9.0f;

            if (animName == "Heavy_Attack")
            {
                if (frameIndex >= 8 && frameIndex <= 15)
                {
                    heavyHitbox.Activate(heavyDmg, heavyKb);
                }
                else
                {
                    heavyHitbox.Deactivate();
                }
            }
            else if (animName == "Heavy_JumpAttack")
            {
                if (frameIndex >= 5 && frameIndex <= 11)
                {
                    heavyHitbox.Activate(heavyDmg, heavyKb);
                }
                else
                {
                    heavyHitbox.Deactivate();
                }
            }
            else if (animName == "Attack1")
            {
                if (frameIndex >= 4 && frameIndex <= 9) meleeHitbox.Activate(25, 4.0f);
                else meleeHitbox.Deactivate();
            }
            else if (animName == "Attack2")
            {
                if (frameIndex >= 3 && frameIndex <= 7) meleeHitbox.Activate(30, 4.5f);
                else meleeHitbox.Deactivate();
            }
            else if (animName == "Attack3")
            {
                if (frameIndex >= 4 && frameIndex <= 9) meleeHitbox.Activate(45, 7.0f);
                else meleeHitbox.Deactivate();
            }
        }

        private void OnAnimationCompleted(string animName)
        {
            heavyHitbox?.Deactivate();
            meleeHitbox?.Deactivate();

            if (animName == "Heavy_Ignition" || animName == "Heavy_AirIgnition")
            {
                isIgniting = false;
                SetState(motor.IsGrounded ? PenitentState.Idle : PenitentState.Fall);
            }
            else if (animName == "Heavy_Attack" || animName == "Heavy_JumpAttack")
            {
                isAttacking = false;
                attackQueued = false;
                SetState(motor.IsGrounded ? PenitentState.Idle : PenitentState.Fall);
            }
            else if (animName == "Attack1" || animName == "Attack2" || animName == "Attack3")
            {
                if (attackQueued && animName != "Attack3")
                {
                    TriggerAttack();
                }
                else
                {
                    isAttacking = false;
                    attackQueued = false;
                    SetState(motor.IsGrounded ? PenitentState.Idle : PenitentState.Fall);
                }
            }
            else if (animName == "Parry" || animName == "ParrySuccess")
            {
                isParrying = false;
                SetState(motor.IsGrounded ? PenitentState.Idle : PenitentState.Fall);
            }
            else if (animName == "Dodge")
            {
                SetState(motor.IsGrounded ? PenitentState.Idle : PenitentState.Fall);
            }
        }

        private void SetState(PenitentState newState)
        {
            CurrentState = newState;
        }
    }
}
 // trigger recompile
