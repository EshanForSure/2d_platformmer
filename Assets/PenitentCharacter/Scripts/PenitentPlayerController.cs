using UnityEngine;

namespace PenitentCharacter
{
    [RequireComponent(typeof(PenitentMotor), typeof(PenitentStateMachine))]
    public class PenitentPlayerController : MonoBehaviour
    {
        private PenitentStateMachine stateMachine;

        [Header("Controls")]
        public KeyCode leftKey = KeyCode.A;
        public KeyCode rightKey = KeyCode.D;
        public KeyCode jumpKey = KeyCode.Space;
        public KeyCode dodgeKey = KeyCode.LeftShift;
        public KeyCode attackKey = KeyCode.J;
        public KeyCode parryKey = KeyCode.K;
        public KeyCode igniteKey = KeyCode.Q;
        public KeyCode switchWeaponKey = KeyCode.X;

        private void Awake()
        {
            stateMachine = GetComponent<PenitentStateMachine>();
        }

        private void Update()
        {
            float moveInput = 0f;
            if (Input.GetKey(rightKey) || Input.GetKey(KeyCode.RightArrow)) moveInput += 1f;
            if (Input.GetKey(leftKey) || Input.GetKey(KeyCode.LeftArrow)) moveInput -= 1f;

            bool jumpPressed = Input.GetKeyDown(jumpKey);
            bool jumpReleased = Input.GetKeyUp(jumpKey);
            bool dodgePressed = Input.GetKeyDown(dodgeKey);
            bool attackPressed = Input.GetKeyDown(attackKey) || Input.GetMouseButtonDown(0);
            bool parryPressed = Input.GetKeyDown(parryKey) || Input.GetMouseButtonDown(1);

            // "Q" key to ignite weapon with fire & toggle continuous burn
            if (Input.GetKeyDown(igniteKey))
            {
                stateMachine.TriggerIgnition();
            }

            // "X" key to switch weapon (Mea Culpa <-> Veredicto)
            if (Input.GetKeyDown(switchWeaponKey))
            {
                stateMachine.SwitchWeapon();
            }

            stateMachine.UpdateStateMachine(moveInput, jumpPressed, jumpReleased, dodgePressed, attackPressed, parryPressed, Time.deltaTime);
        }
    }
}
